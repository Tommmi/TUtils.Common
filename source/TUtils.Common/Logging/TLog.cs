using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using TUtils.Common.Extensions;
using TUtils.Common.Logging.Common;

// ReSharper disable MemberCanBePrivate.Global

namespace TUtils.Common.Logging
{
	/// <summary>
	/// TLog is the recommended implementation of ITLog, but is independent of the 
	/// underlying logging technology. With TLog you may use log4Net as well as any other technology to
	/// write the concrete logging statements.
	/// TLog needs to be initialized with a concrete log writer implementing the interface ILogWriter.
	/// There are two suggested implementations of ILogWriter shipped with this library: Log4NetWriter and 
	/// LogMoc. Usage:
	/// <example>
	/// <code><![CDATA[
	/// ITLog logger = new TLog(new Log4NetWriter(),isLoggingOfMethodNameActivated:false);
	/// logger.LogInfo(this,"myComplexObject={0} !",()=>myComplexObject.ToString());
	/// ]]></code></example>
	/// </summary>
	/// <remarks>
	/// TLog enhance the logger with the feature of thread-attached logging values.
	/// Call SetThreadAttachedLogValue() to attach a value to the thread.
	/// The value will be written to each log entry automatically (if the writer doesn't prevent this).
	/// You may also register a value provider:
	/// (see RegisterLogValueProvider())
	/// </remarks>
	// ReSharper disable once InconsistentNaming
	// ReSharper disable once UnusedMember.Global
	public class TLog : ITLog
	{
		#region private

		private sealed record StackTraceFrame(string FileName, string MethodName, int? LineNumber);
		private readonly record struct LogSource(object Instance, string ExplicitNamespace, LogSeverityEnum Severity);
		private readonly record struct LogMessage(
			string Format,
			Func<object>[] ArgumentFuncs,
			Exception Exception,
			bool IncludeStackTrace);

		private readonly object _providerLock = new object();
		private readonly List<ILogValueProvider> _logValueProviders = new List<ILogValueProvider>();
		private const string ThreadValuesKey = "TLog.THREADLOCAL_STORAGE_DATA";

		private List<ILogValueProvider> GetProviderSnapshot()
		{
			lock (_providerLock)
			{
				return _logValueProviders.ToList();
			}
		}

		private Dictionary<Guid, ILogValue> CollectFilterableValues(
			LogSource source,
			IEnumerable<ILogValue> additionalValues)
		{
			return CollectLogValues(source, CreateFilterableValues(source), additionalValues, filterableOnly: true);
		}

		private Dictionary<Guid, ILogValue> CollectLogValues(
			LogSource source,
			IEnumerable<ILogValue> defaultValues,
			IEnumerable<ILogValue> additionalValues,
			bool filterableOnly)
		{
			var valuesById = new Dictionary<Guid, ILogValue>();
			MergeLogValues(valuesById, defaultValues, filterableOnly: false);

			foreach (ILogValueProvider provider in GetProviderSnapshot())
			{
				var providedValues = provider.GetLogValues(
					loggingInstance: source.Instance,
					strNamespace: source.ExplicitNamespace);
				MergeLogValues(valuesById, providedValues, filterableOnly);
			}

			MergeLogValues(valuesById, GetThreadValues().Values, filterableOnly);
			if (additionalValues is not null)
			{
				MergeLogValues(valuesById, additionalValues, filterableOnly);
			}

			return valuesById;
		}

		private static void MergeLogValues(
			Dictionary<Guid, ILogValue> valuesById,
			IEnumerable<ILogValue> values,
			bool filterableOnly)
		{
			foreach (ILogValue value in values)
			{
				if (!filterableOnly || value.Key.IsFilterable)
				{
					valuesById[value.Key.Guid] = value;
				}
			}
		}

		private static Dictionary<Guid, ILogValue> GetThreadValues()
		{
			return TThreadStorage<Dictionary<Guid, ILogValue>>.GetData(ThreadValuesKey);
		}

		private static StackTraceFrame ParseStackTraceLine(string stackTraceLine)
		{
			const string framePrefix = "   at ";
			const string fileMarker = " in ";
			if (!stackTraceLine.StartsWith(framePrefix))
			{
				return null;
			}

			int fileMarkerIndex = stackTraceLine.IndexOf(fileMarker, StringComparison.Ordinal);
			string qualifiedMethod = fileMarkerIndex > 0
				? stackTraceLine.Substring(framePrefix.Length, fileMarkerIndex - framePrefix.Length)
				: stackTraceLine.Substring(framePrefix.Length);
			string fileName = null;
			int? lineNumber = null;
			if (fileMarkerIndex > 0)
			{
				string location = stackTraceLine.Substring(fileMarkerIndex + fileMarker.Length);
				(fileName, lineNumber) = ParseStackFrameLocation(location);
			}

			int lastDot = qualifiedMethod.LastIndexOf('.');
			if (lastDot <= 0)
			{
				return null;
			}

			string methodName = qualifiedMethod.Substring(lastDot + 1);
			int parametersStart = methodName.IndexOf('(');
			if (parametersStart > 0)
			{
				methodName = methodName.Left(parametersStart);
			}

			return new StackTraceFrame(fileName, methodName, lineNumber);
		}

		private static (string FileName, int? LineNumber) ParseStackFrameLocation(string location)
		{
			const string lineMarker = ":line ";
			int lineMarkerIndex = location.IndexOf(lineMarker, StringComparison.Ordinal);
			if (lineMarkerIndex <= 0)
			{
				return (Path.GetFileName(location), null);
			}

			string fileName = Path.GetFileName(location.Left(lineMarkerIndex));
			string lineText = location.Substring(lineMarkerIndex + lineMarker.Length);
			int? lineNumber = int.TryParse(lineText, out int parsedLineNumber) ? parsedLineNumber : null;
			return (fileName, lineNumber);
		}

		private static StackTraceFrame FindCallerFrame()
		{
			foreach (string stackTraceLine in Environment.StackTrace.Split('\n'))
			{
				StackTraceFrame frame = ParseStackTraceLine(stackTraceLine);
				string fileName = frame?.FileName;
				if (fileName is not null && !fileName.Contains("Log"))
				{
					return frame;
				}
			}

			return null;
		}

		private static List<ILogValue> CreateFilterableValues(LogSource source)
		{
			var logValues = new List<ILogValue>
			{
				new LogValue(PredefinedLoggingValueIDs.Severity, source.Severity.ToString())
			};

			if (source.Instance is not null)
			{
				logValues.Add(new LogValue(PredefinedLoggingValueIDs.Namespace, () => GetTypeCategory(source.Instance)));
			}
			else if (source.ExplicitNamespace is not null)
			{
				logValues.Add(new LogValue(PredefinedLoggingValueIDs.Namespace, source.ExplicitNamespace));
			}

			return logValues;
		}

		private static string GetTypeCategory(object instance)
		{
			string category = instance.GetType().FullName.Replace('+', '.');
			int arityStart = category.IndexOf('`');
			while (arityStart > 0)
			{
				int argumentsEnd = category.IndexOf("]]", StringComparison.Ordinal);
				if (argumentsEnd > 0)
				{
					category = category.Remove(arityStart, argumentsEnd - arityStart + 2);
				}

				arityStart = category.IndexOf('`');
			}

			return category;
		}

		private List<ILogValue> CreateDefaultValues(LogSource source, LogMessage message)
		{
			var logValues = CreateFilterableValues(source);
			logValues.Add(new LogValue(PredefinedLoggingValueIDs.Timestamp, $"{DateTime.Now:yyyyMMddHHmmssfff}"));
			AddMessageValues(logValues, message);
			AddThreadValues(logValues);

			if (IsLoggingOfMethodNameActivated)
			{
				AddCallerLocation(logValues, FindCallerFrame());
			}

			return logValues;
		}

		private static void AddMessageValues(List<ILogValue> logValues, LogMessage message)
		{
			Exception exception = message.Exception;
			if (exception is not null)
			{
				logValues.Add(new LogValue(PredefinedLoggingValueIDs.ExceptionObject, exception.DumpException()));
			}

			if (message.Format is not null)
			{
				logValues.Add(new LogValue(PredefinedLoggingValueIDs.LoggingText, () => FormatMessage(message)));
			}
			else if (exception is not null)
			{
				logValues.Add(new LogValue(PredefinedLoggingValueIDs.LoggingText, exception.DumpException()));
			}

			if (message.IncludeStackTrace)
			{
				logValues.Add(new LogValue(PredefinedLoggingValueIDs.StackTrace, () => Environment.StackTrace));
			}
		}

		private static string FormatMessage(LogMessage message)
		{
			var argumentFuncs = message.ArgumentFuncs;
			if (argumentFuncs is null || argumentFuncs.Length == 0)
			{
				return message.Format;
			}

			object[] arguments = argumentFuncs.Select(getArgument => getArgument()).ToArray();
			return string.Format(message.Format, arguments);
		}

		private static void AddThreadValues(List<ILogValue> logValues)
		{
			logValues.Add(new LogValue(
				PredefinedLoggingValueIDs.ThreadId,
				Thread.CurrentThread.ManagedThreadId.ToString(CultureInfo.InvariantCulture)));
			logValues.Add(new LogValue(
				PredefinedLoggingValueIDs.ThreadName,
				() => Thread.CurrentThread.Name ?? "NOT SPECIFIED"));
		}

		private static void AddCallerLocation(List<ILogValue> logValues, StackTraceFrame frame)
		{
			if (frame is null)
			{
				return;
			}

			logValues.Add(new LogValue(PredefinedLoggingValueIDs.MethodName, frame.MethodName));
			if (frame.FileName is not null)
			{
				logValues.Add(new LogValue(PredefinedLoggingValueIDs.Filename, frame.FileName));
			}

			if (frame.LineNumber.HasValue)
			{
				logValues.Add(new LogValue(PredefinedLoggingValueIDs.Line, frame.LineNumber.Value.ToString()));
			}
		}

		#endregion

		#region public

		/// <summary>
		/// true, if method name, filename and line number should be logged
		/// </summary>
		public bool IsLoggingOfMethodNameActivated { get; }

		public ILogWriter LoggWriter { get; }

		// ReSharper disable once UnusedMember.Global
		public void RegisterLogValueProvider(ILogValueProvider provider)
		{
			lock (_providerLock)
			{
				if (!_logValueProviders.Contains(provider))
					_logValueProviders.Add(provider);
			}
		}

		public TLog(
			ILogWriter logWriter,
			bool isLoggingOfMethodNameActivated)
		{
			LoggWriter = logWriter;
			IsLoggingOfMethodNameActivated = isLoggingOfMethodNameActivated;
		}

		public void LogInfo(
			object loggingInstance,
			string formattedText,
			params Func<object>[] parameters)
		{
			Log(errorLevel: LogSeverityEnum.INFO,
				loggingInstance: loggingInstance,
				formattedText: formattedText,
				parameters: parameters);
		}

		public void Log(
			LogSeverityEnum errorLevel,
			object loggingInstance,
			string formattedText,
			params Func<object>[] parameters)
		{
			Write(
				loggingInstance: loggingInstance,
				strNamespace: null,
				errorLevel: errorLevel,
				e: null,
				withStackTrace: false,
				additionalLogValues: null,
				formattedText: formattedText,
				formattedTextParams: parameters);
		}

		public void LogWithStackTrace(
			LogSeverityEnum errorLevel,
			object loggingInstance,
			string formattedText,
			params Func<object>[] parameters)
		{
			Write(
				errorLevel: errorLevel,
				loggingInstance: loggingInstance,
				withStackTrace: true,
				formattedText: formattedText,
				strNamespace: null,
				e: null,
				additionalLogValues: null,
				formattedTextParams: parameters);
		}

		public void LogInfo(
			string strNamespace,
			string formattedText,
			params Func<object>[] parameters)
		{
			Log(errorLevel: LogSeverityEnum.INFO,
				strNamespace: strNamespace,
				formattedText: formattedText,
				parameters: parameters);
		}

		public void Log(
			LogSeverityEnum errorLevel,
			string strNamespace,
			string formattedText,
			params Func<object>[] parameters)
		{
			Write(
				errorLevel: errorLevel,
				strNamespace: strNamespace,
				withStackTrace: false,
				formattedText: formattedText,
				loggingInstance: null,
				e: null,
				additionalLogValues: null,
				formattedTextParams: parameters);
		}

		public void LogWithStackTrace(
			LogSeverityEnum errorLevel,
			string strNamespace,
			string formattedText,
			params Func<object>[] parameters)
		{
			Write(
				loggingInstance: null,
				strNamespace: strNamespace,
				errorLevel: errorLevel,
				e: null,
				withStackTrace: true,
				additionalLogValues: null,
				formattedText: formattedText,
				formattedTextParams: parameters);
		}

		public void LogException(Exception exception, params ILogValue[] additionalLogValues)
		{
			LogException(
				loggingInstance: null,
				exception: exception,
				additionalLogValues: additionalLogValues);
		}

		public void LogException(
			object loggingInstance,
			Exception exception,
			params ILogValue[] additionalLogValues)
		{
			if (exception == null)
				throw new ArgumentNullException(nameof(exception));
			var strNamespace = loggingInstance == null
				? exception.GetType().FullName
				: null;
			if (!IsActive(
					loggingInstance: loggingInstance,
					strNamespace: strNamespace,
					errorLevel: LogSeverityEnum.ERROR,
					additionalLogValues: additionalLogValues))
			{
				return;
			}
			Write(
				loggingInstance: loggingInstance,
				strNamespace: strNamespace,
				errorLevel: LogSeverityEnum.ERROR,
				e: exception,
				withStackTrace: true,
				additionalLogValues: additionalLogValues,
				formattedText: exception.Message);
		}

		public bool IsActive(
			LogSeverityEnum errorLevel,
			string strNamespace,
			params ILogValue[] additionalLogValues)
		{
			return IsActive(
				loggingInstance: null,
				strNamespace: strNamespace,
				errorLevel: errorLevel,
				additionalLogValues: additionalLogValues);
		}

		public bool IsActive(
			LogSeverityEnum errorLevel,
			object loggingInstance,
			params ILogValue[] additionalLogValues)
		{
			return IsActive(
				loggingInstance: loggingInstance,
				strNamespace: null,
				errorLevel: errorLevel,
				additionalLogValues: additionalLogValues);
		}

		public bool IsActive(
			object loggingInstance,
			string strNamespace,
			LogSeverityEnum errorLevel,
			IEnumerable<ILogValue> additionalLogValues)
		{
			var source = new LogSource(loggingInstance, strNamespace, errorLevel);
			return LoggWriter.IsActive(CollectFilterableValues(source, additionalLogValues));
		}
		
		// ReSharper disable once UnusedMember.Global
		public ILogValue GetThreadAttachedLogValue(Guid logValueKey)
		{
			return GetThreadValues().GetValueOrDefault(logValueKey);
		}

		// ReSharper disable once UnusedMember.Global
		public void SetThreadAttachedLogValue(ILogValue logValue)
		{
			GetThreadValues()[logValue.Key.Guid] = logValue;
		}

		public void LogWithAdditionalValues(
			LogSeverityEnum errorLevel,
			object loggingInstance,
			bool withStackTrace,
			string formattedText,
			Func<object>[] parameters,
			params ILogValue[] additionalLogValues)
		{
			Write(
				loggingInstance: loggingInstance,
				strNamespace: null,
				errorLevel: errorLevel,
				e: null,
				withStackTrace: withStackTrace,
				additionalLogValues: additionalLogValues,
				formattedText: formattedText,
				formattedTextParams: parameters);
		}


		public void LogWithAdditionalValues(
			LogSeverityEnum errorLevel,
			string strNamespace,
			bool withStackTrace,
			string formattedText,
			Func<object>[] parameters,
			params ILogValue[] additionalLogValues)
		{
			Write(
				loggingInstance: null,
				errorLevel: errorLevel,
				strNamespace: strNamespace,
				e: null,
				withStackTrace: withStackTrace,
				additionalLogValues: additionalLogValues,
				formattedText: formattedText,
				formattedTextParams: parameters);
		}

		#endregion

		#region protected

		protected virtual void Write(
			object loggingInstance,
			string strNamespace,
			LogSeverityEnum errorLevel,
			Exception e,
			bool withStackTrace,
			IEnumerable<ILogValue> additionalLogValues,
			string formattedText,
			params Func<object>[] formattedTextParams
			)
		{
			var source = new LogSource(loggingInstance, strNamespace, errorLevel);
			var filterableValues = CollectFilterableValues(source, additionalLogValues);
			if (!LoggWriter.IsActive(filterableValues))
			{
				return;
			}

			var message = new LogMessage(formattedText, formattedTextParams, e, withStackTrace);
			var defaultValues = CreateDefaultValues(source, message);
			var logValues = CollectLogValues(source, defaultValues, additionalLogValues, filterableOnly: false);
			LoggWriter.Write2LogFile(logValues);
		}
		
		#endregion
	}
}

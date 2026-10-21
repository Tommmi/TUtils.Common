using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using TUtils.Common.Logging.Common;

namespace TUtils.Common.Logging
{
	public class Logger : ILogger
	{
		private readonly ITLog _log;
		private readonly ICallerContext _callerContext;
		private readonly object _loggingInstance;
		private static readonly ConcurrentDictionary<string, Guid> _knownLogGuids = new();

		public Logger(
			ITLog log,
			ICallerContext callerContext,
			object loggingInstance)
		{
			_log = log;
			_callerContext = callerContext;
			_loggingInstance = loggingInstance;
		}

		public void LogInfo(
			Func<object> map = null,
			[CallerMemberName] string memberName = "",
			[CallerLineNumber] int lineNumber = 0)
		{
			Log(LogSeverityEnum.INFO, map, exception: null, memberName: memberName, lineNumber: lineNumber);
		}

		public void LogWarn(
			Func<object> map = null,
			[CallerMemberName] string memberName = "",
			[CallerLineNumber] int lineNumber = 0)
		{
			Log(LogSeverityEnum.WARNING, map, exception: null, memberName: memberName, lineNumber: lineNumber);
		}

		public void LogError(
			Func<object> map = null,
			Exception e = null,
			[CallerMemberName] string memberName = "",
			[CallerLineNumber] int lineNumber = 0)
		{
			Log(LogSeverityEnum.ERROR, map, exception: e, memberName: memberName, lineNumber: lineNumber);
		}

		private void Log(LogSeverityEnum severity, Func<object> map, Exception exception, string memberName, int lineNumber)
		{
			var logValues = GetLogValues(map, memberName: memberName, lineNumber: lineNumber);
			if (exception == null)
			{
				_log.LogWithAdditionalValues(
					errorLevel: severity,
					loggingInstance: _loggingInstance,
					withStackTrace: false,
					formattedText: string.Empty,
					parameters: null,
					additionalLogValues: logValues);
				return;
			}

			_log.LogException(
				loggingInstance: _loggingInstance,
				exception: exception,
				additionalLogValues: logValues);
		}

		private ILogValue[] GetLogValues(Func<object> map, string memberName, int lineNumber)
		{
			var logValues = new List<ILogValue>();
			AddCallerContextLogValues(logValues);
			AddMappedLogValues(logValues, map);
			AddCallerInfoLogValues(logValues, memberName: memberName, lineNumber: lineNumber);
			return logValues.ToArray();
		}

		private void AddCallerContextLogValues(List<ILogValue> logValues)
		{
			if (_callerContext == null)
			{
				return;
			}

			foreach (var keyValuePair in _callerContext)
			{
				logValues.Add(CreateAdditionalLogValue(keyValuePair.Key, keyValuePair.Value));
			}
		}

		private void AddMappedLogValues(List<ILogValue> logValues, Func<object> map)
		{
			if (map == null)
			{
				return;
			}

			var valueMap = map();
			var type = valueMap.GetType();
			var properties = type.GetProperties();
			foreach (var property in properties)
			{
				var name = property.Name;
				var value = property.GetValue(valueMap)?.ToString();
				logValues.Add(CreateAdditionalLogValue(name, value));
			}
		}

		private void AddCallerInfoLogValues(List<ILogValue> logValues, string memberName, int lineNumber)
		{
			var st = new StackTrace(skipFrames: 0, fNeedFileInfo: false);
			var frames = st.GetFrames() ?? [];

			var externalType =
				frames.Select(f => f.GetMethod()?.DeclaringType)
					.FirstOrDefault(t =>
						t != null
						&& t != GetType());

			var className = externalType?.FullName ?? "<unknown>";

			logValues.Add(new LogValue(PredefinedLoggingValueIDs.Class, className));
			logValues.Add(new LogValue(PredefinedLoggingValueIDs.Action, memberName));
			logValues.Add(new LogValue(PredefinedLoggingValueIDs.Line, lineNumber.ToString()));
		}

		private static ILogValue CreateAdditionalLogValue(string name, string value)
		{
			var guid = _knownLogGuids.GetOrAdd(name, _ => Guid.NewGuid());
			return new LogValue(
				loggingValueId: new LoggingValueKey(
					guid: guid,
					elementName: name,
					isFilterable: false),
				logValue: value);
		}
	}
}

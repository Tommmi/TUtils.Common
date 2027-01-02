using System;
using System.Collections.Generic;
using log4net;
using TUtils.Common.Extensions;
using TUtils.Common.Logging.Common;

// ReSharper disable UnusedMember.Global
// ReSharper disable InconsistentNaming

namespace TUtils.Common.Logging.Log4Net
{

	
	public class Log4NetWriter : LogWriterBase, ILogWriter
	{
		#region fields

		private readonly Dictionary<string, ILog> _loggersByCategory = new Dictionary<string, ILog>();

		#endregion

		public Log4NetWriter()
		{
			try
			{
				log4net.Config.XmlConfigurator.Configure();
			}
			catch (Exception e)
			{
				if (e.Message.Contains("The file is not currently locked"))
					throw new ApplicationException("usah38rh may be log output file is opened", e);

				throw;
			}
		}


		#region private

		private ILog GetLogger(string category)
		{
			lock (_syncObj)
			{
				if (_loggersByCategory.TryGetValue(category, out ILog cachedLogger))
				{
					return cachedLogger;
				}

				ILog logger = LogManager.GetLogger(category);
				if (category.IsNullOrEmpty())
				{
					throw new NullReferenceException("skfdjv83w487flwhef");
				}

				if (logger is null)
				{
					throw new NullReferenceException("js83tahdueks7eg");
				}

				_loggersByCategory[category] = logger;
				return logger;
			}
		}

		private bool TryGetLogTarget(
			Dictionary<Guid, ILogValue> logValues,
			out ILog logger,
			out LogSeverityEnum severity)
		{
			logger = null;
			severity = LogSeverityEnum.INFO;
			if (!TryGetValue(logValues, PredefinedLoggingValueIDs.Namespace, out string category))
			{
				return false;
			}

			if (!TryGetValue(logValues, PredefinedLoggingValueIDs.Severity, out string severityText))
			{
				return false;
			}

			if (!Enum.TryParse(severityText, ignoreCase: true, out severity))
			{
				return false;
			}

			logger = GetLogger(category);
			return logger is not null;
		}

		private static bool IsSeverityEnabled(ILog logger, LogSeverityEnum severity)
		{
			return severity switch
			{
				LogSeverityEnum.ERROR => logger.IsErrorEnabled,
				LogSeverityEnum.WARNING => logger.IsWarnEnabled,
				LogSeverityEnum.INFO => logger.IsInfoEnabled,
				_ => throw new ArgumentOutOfRangeException("jhsdf74873rn " + severity)
			};
		}

		#endregion

		#region ILogWriter

		bool ILogWriter.IsActive(Dictionary<Guid, ILogValue> logValues)
		{
			return TryGetLogTarget(logValues, out ILog logger, out LogSeverityEnum severity)
				&& IsSeverityEnabled(logger, severity);
		}

		void ILogWriter.Write2LogFile(Dictionary<Guid, ILogValue> logValues)
		{
			if (!TryGetLogTarget(logValues, out ILog logger, out LogSeverityEnum severity))
			{
				return;
			}

			if (!IsSeverityEnabled(logger, severity))
			{
				return;
			}

			string text = GetLogTextInExcelStyle(logValues);
			switch (severity)
			{
				case LogSeverityEnum.ERROR:
					logger.Error(text);
					break;
				case LogSeverityEnum.WARNING:
					logger.Warn(text);
					break;
				case LogSeverityEnum.INFO:
					logger.Info(text);
					break;
				default:
					throw new ArgumentOutOfRangeException("hz756ezhjgr44 " + severity);
			}
		}

		#endregion
	}
}

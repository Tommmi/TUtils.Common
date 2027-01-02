using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using TUtils.Common.Logging.Common;

namespace TUtils.Common.Logging.LogMocs
{
	public class LogConsoleWriter : LogWriterBase, ILogWriter
	{
		private readonly record struct NamespaceRule(string Prefix, bool IsAllowed);

		private readonly LogSeverityEnum _minSeverity;
		private readonly bool _writeToDebug;
		private readonly List<NamespaceRule> _namespaceRules;

		public LogConsoleWriter(
			LogSeverityEnum minSeverity,
			List<string> namespacesWhiteList,
			List<string> namespacesBlackList,
			bool writeToDebug)
		{
			_minSeverity = minSeverity;
			_writeToDebug = writeToDebug;
			_namespaceRules = namespacesWhiteList
				.Select(prefix => CreateNamespaceRule(prefix, isAllowed: true))
				.Concat(namespacesBlackList.Select(prefix => CreateNamespaceRule(prefix, isAllowed: false)))
				.OrderByDescending(rule => rule.Prefix.Length)
				.ToList();
		}

		private static NamespaceRule CreateNamespaceRule(string prefix, bool isAllowed)
		{
			return new NamespaceRule(prefix == "*" ? string.Empty : prefix, isAllowed);
		}


		bool ILogWriter.IsActive(Dictionary<Guid, ILogValue> logValues)
		{
			if (!TryGetValue(logValues, PredefinedLoggingValueIDs.Severity, out string severityText))
			{
				return false;
			}

			if (!Enum.TryParse(severityText, ignoreCase: true, out LogSeverityEnum severity))
			{
				return false;
			}

			bool meetsMinSeverity = severity <= _minSeverity;
			if (!meetsMinSeverity)
			{
				return false;
			}

			if (!TryGetValue(logValues, PredefinedLoggingValueIDs.Namespace, out string category))
			{
				return false;
			}

			NamespaceRule matchingRule = _namespaceRules.FirstOrDefault(
				rule => category.StartsWith(rule.Prefix, StringComparison.InvariantCultureIgnoreCase));
			return matchingRule.IsAllowed;
		}

		void ILogWriter.Write2LogFile(Dictionary<Guid, ILogValue> logValues)
		{
			if (!((ILogWriter)this).IsActive(logValues))
			{
				return;
			}

			string text = GetLogTextInExcelStyle(logValues);
			if (_writeToDebug)
			{
				Debug.WriteLine(text);
				return;
			}

			Console.WriteLine(text);
		}
	}
}

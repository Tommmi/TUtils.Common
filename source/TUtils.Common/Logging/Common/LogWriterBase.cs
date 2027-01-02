using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TUtils.Common.Extensions;

namespace TUtils.Common.Logging.Common;

public abstract class LogWriterBase
{
	private const string EmptyColumn = " ";

	#region static

	protected static readonly object _syncObj;

	/// <summary>
	/// list of known log value keys
	/// </summary>
	protected static readonly List<Guid> _columns;

	static LogWriterBase()
	{
		_syncObj = new object();
		_columns = new List<Guid>
		{
			PredefinedLoggingValueIDs.Timestamp.Guid,
			PredefinedLoggingValueIDs.ThreadName.Guid,
			PredefinedLoggingValueIDs.LoggingText.Guid,
			PredefinedLoggingValueIDs.Filename.Guid,
			PredefinedLoggingValueIDs.Line.Guid,
			PredefinedLoggingValueIDs.MethodName.Guid,
			PredefinedLoggingValueIDs.Namespace.Guid,
			PredefinedLoggingValueIDs.Severity.Guid,
			PredefinedLoggingValueIDs.ExceptionObject.Guid
		};
	}

	#endregion

	protected bool TryGetValue(Dictionary<Guid, ILogValue> logValues, ILoggingValueKey key, out string value)
	{
		if (logValues.TryGetValue(key.Guid, out ILogValue logValue))
		{
			value = logValue.Value;
			return true;
		}
		value = string.Empty;
		return false;
	}

	protected string GetLogTextInExcelStyle(Dictionary<Guid, ILogValue> logValues)
	{
		lock (_syncObj)
		{
			var newColumnIds = logValues.Keys.Where(columnId => !_columns.Contains(columnId));
			_columns.AddRange(newColumnIds);

			var text = new StringBuilder();
			bool needsSeparator = false;
			foreach (Guid columnId in _columns)
			{
				if (needsSeparator)
				{
					text.Append(';');
				}
				text.Append(FormatColumn(logValues, columnId));
				needsSeparator = true;
			}

			return text.ToString();
		}
	}

	private static string FormatColumn(Dictionary<Guid, ILogValue> logValues, Guid columnId)
	{
		if (!logValues.TryGetValue(columnId, out ILogValue logValue))
		{
			return EmptyColumn;
		}

		ILoggingValueKey key = logValue.Key;
		bool usesRawValue = columnId == PredefinedLoggingValueIDs.Severity.Guid
			|| columnId == PredefinedLoggingValueIDs.Filename.Guid;
		if (usesRawValue)
		{
			return logValue.Value;
		}

		string field = columnId == PredefinedLoggingValueIDs.Timestamp.Guid
			? $"\"'{logValue.Value}\""
			: $"\"{key.ElementName}={logValue.Value}\"";
		return field.EnsureStringAsExcelField();
	}
}
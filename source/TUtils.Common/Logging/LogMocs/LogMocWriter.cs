using System;
using System.Collections.Generic;
using TUtils.Common.Logging.Common;

namespace TUtils.Common.Logging.LogMocs
{
	/// <summary>
	/// Discards all log entries.
	/// </summary>
	// ReSharper disable once UnusedMember.Global
	public class LogMocWriter : ILogWriter
	{
		public bool IsActive(Dictionary<Guid, ILogValue> logValues)
		{
			return false;
		}

		public void Write2LogFile(Dictionary<Guid, ILogValue> logValues)
		{
		}
	}
}

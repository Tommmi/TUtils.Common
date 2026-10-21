using FluentAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using TUtils.Common.Logging;
using TUtils.Common.Logging.Common;
using TUtils.Common.Tasks;

namespace TUtils.Common.Test
{
	[TestClass]
	public class NextLoggingTest
	{
		[TestInitialize]
		public void Initialize()
		{
			ResetLoggerExtension();
			new TaskStorage<ICallerContext>(id: "TUtils-Logger").Clear();
		}

		[TestMethod]
		public async Task TestNextLogging()
		{
			this.InitializeConsoleLogging(minLogSeverityEnum: LogSeverityEnum.INFO);
			this.Log().SetLoggingValue(valueName: "a", value: "123");

			await Task.Run(RunSubTask);
		}

		[TestMethod]
		public void LogError_WithException_UsesUnderlyingExceptionLogging()
		{
			var logWriter = new CollectingLogWriter();
			this.InitializeLog4IndividualLogging(individualLogWriter: logWriter);
			this.Log().SetLoggingValue(valueName: "contextValue", value: "fromContext");

			var exception = new InvalidOperationException("boom");

			this.Log().LogError(
				map: () => new { requestId = "42" },
				e: exception);

			logWriter.WrittenEntries.Should().ContainSingle();
			var logValues = logWriter.WrittenEntries.Single()
				.ToDictionary(x => x.Key.ElementName, x => x.Value);

			logValues["Severity"].Should().Be(nameof(LogSeverityEnum.ERROR));
			logValues["LoggingText"].Should().Be("boom");
			logValues["ExceptionObject"].Should().Contain("InvalidOperationException");
			logValues["StackTrace"].Should().NotBeNullOrEmpty();
			logValues["contextValue"].Should().Be("fromContext");
			logValues["requestId"].Should().Be("42");
			logValues["Action"].Should().Be(nameof(LogError_WithException_UsesUnderlyingExceptionLogging));
		}

		[TestMethod]
		public void LogInfo_IncludesCallerContextValuesInAdditionalLogValues()
		{
			var logWriter = new CollectingLogWriter();
			this.InitializeLog4IndividualLogging(individualLogWriter: logWriter);
			this.Log().SetLoggingValue(valueName: "tenant", value: "alpha");

			this.Log().LogInfo(map: () => new { descr = "hello" });

			logWriter.WrittenEntries.Should().ContainSingle();
			var logValues = logWriter.WrittenEntries.Single()
				.ToDictionary(x => x.Key.ElementName, x => x.Value);

			logValues["tenant"].Should().Be("alpha");
			logValues["descr"].Should().Be("hello");
			logValues["CorrelationId"].Should().NotBeNullOrEmpty();
		}

		private async Task RunSubTask()
		{
			await Task.Delay(1000);

			this.Log().LogInfo(map: () => new { descr = "hello world" });

			var callContext = new TaskStorage<ICallerContext>(id: "TUtils-Logger").Value;
			callContext.Should().NotBeNull("Caller context should be available in the task");
			callContext["a"].Should().Be("123", "Context value 'a' should be preserved across task boundaries");
		}

		private static void ResetLoggerExtension()
		{
			var field = typeof(LoggerExtension).GetField("_createCallerContext", BindingFlags.NonPublic | BindingFlags.Static);
			field.Should().NotBeNull();
			field!.SetValue(null, null);
		}

		private sealed class CollectingLogWriter : ILogWriter
		{
			public List<IReadOnlyCollection<ILogValue>> WrittenEntries { get; } = [];

			public bool IsActive(Dictionary<Guid, ILogValue> logValues)
			{
				return true;
			}

			public void Write2LogFile(Dictionary<Guid, ILogValue> logValues)
			{
				WrittenEntries.Add(logValues.Values.ToArray());
			}
		}
	}
}

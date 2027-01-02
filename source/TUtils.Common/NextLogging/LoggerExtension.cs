using System;
using TUtils.Common.Logging.Common;
using TUtils.Common.Logging.Log4Net;
using TUtils.Common.Logging.LogMocs;
using TUtils.Common.Tasks;

#pragma warning disable IDE0130
namespace TUtils.Common.Logging
#pragma warning restore IDE0130
{
	public static class LoggerExtension
	{
        private static readonly object SetupLock = new();
        private static readonly TaskStorage<ICallerContext> CallerContextStorage = new(id: "TUtils-Logger");
        private static Func<ICallerContext> _createCallerContext;

        public static ILogger Log(this object loggingInstance, ICallerContext callContext)
        {
            return callContext.LoggerFactory.Create(loggingInstance, callContext);
        }
        public static ILogger Log(this object loggingInstance)
        {
            var storage = GetInitializedContextStorage();
            return storage.Value.LoggerFactory.Create(loggingInstance, storage.Value);
        }

        private static TaskStorage<ICallerContext> GetInitializedContextStorage()
        {
            if (CallerContextStorage.Value is null)
            {
                var createContextFunc = _createCallerContext ?? throw new NullReferenceException("callContext");
                CallerContextStorage.Value = createContextFunc();
            }

            return CallerContextStorage;
        }

        public static void InitializeConsoleLogging(
            this object loggingInstance,
            LogSeverityEnum minLogSeverityEnum,
            CallerContextDto callerContextDto = null,
            bool writeToDebug = false)
        {
            SetContextFactoryOnce(() =>
            {
                var logWriter = new LogConsoleWriter(
                    minSeverity: minLogSeverityEnum,
                    namespacesWhiteList: ["*"],
                    namespacesBlackList: [],
                    writeToDebug: writeToDebug);
                return CreateCallerContext(callerContextDto, logWriter);
            });
        }

        public static void InitializeLog4NetLogging(this object loggingInstance, CallerContextDto callerContextDto = null)
        {
            SetContextFactoryOnce(() => CreateCallerContext(callerContextDto, new Log4NetWriter()));
        }

        public static void InitializeLog4IndividualLogging(
            this object loggingInstance,
            ILogWriter individualLogWriter,
            CallerContextDto callerContextDto = null)
        {
            SetContextFactoryOnce(() => CreateCallerContext(callerContextDto, individualLogWriter));
        }

        private static void SetContextFactoryOnce(Func<ICallerContext> createContextFunc)
        {
            lock (SetupLock)
            {
                _createCallerContext ??= createContextFunc;
            }
        }

        private static ICallerContext CreateCallerContext(CallerContextDto callerContextDto, ILogWriter logWriter)
        {
            var log = new TLog(logWriter, isLoggingOfMethodNameActivated: false);
            var loggerFactory = new LoggerFactory(log);
            return new CallerContext(loggerFactory, callerContextDto);
        }

        public static void SetLoggingValue(this ILogger loggingInstance, string valueName, string value)
        {
            GetInitializedContextStorage().Value[valueName] = value;
        }
    }
}
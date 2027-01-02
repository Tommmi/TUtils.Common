using System;
using System.Threading;
using System.Threading.Tasks;

namespace TUtils.Common.Async
{
	/// <summary>
	/// Creates Threads, for which you can wait asynchronously and which you can 
	/// cancel via cancellation token
	/// </summary>
	/// <remarks>
	/// <code><![CDATA[
	/// [TestMethod]
	/// public async Task TestThread1()
	/// {
	///		var cancellationSource = new CancellationTokenSource();
	/// 	var cancellationToken = cancellationSource.Token;
	/// 	var thread = AsyncThreadStarter.Start(
	/// 		threadName: "test thread",
	/// 		cancellationToken: cancellationToken,
	///			threadPriority:ThreadPriority.Normal,
	/// 		logger: null,
	/// 		threadMethod: cancelToken =>
	/// 		{
	/// 			Thread.Sleep(1000);
	/// 			return 123;
	/// 		});
	/// 
	/// 	await thread.WaitForStart();
	/// 	var res = await thread.WaitForTermination();
	/// 	Assert.IsTrue(!res.Canceled);
	/// 	Assert.IsTrue(res.Exception == null);
	/// 	Assert.IsTrue(res.Result == 123);
	/// }
	/// ]]></code>
	/// </remarks>
	public static class AsyncThreadStarter
	{
		#region types

		public class Thread<TReturn> 
		{
			#region types

			public class ResultValue
			{
				public TReturn Result { get; }

				public bool Canceled => Exception is OperationCanceledException or ThreadAbortException;
				public bool Crashed => Exception is not null && !Canceled;

				public Exception Exception { get; }

				public ResultValue(TReturn result, Exception exception)
				{
					Result = result;
					Exception = exception;
				}
			}

			#endregion

			#region fields

			private readonly Func<CancellationToken, TReturn> _runOnThreadFunc;
			private readonly CancellationToken _cancellationToken;
			private readonly AsyncEvent _started = new AsyncEvent(null);
			private readonly AsyncEvent _terminated = new AsyncEvent(null);
			private readonly Task _startedTask;
			private readonly Task _terminatedTask;
			private ResultValue _result;

			#endregion

			#region private

			internal Thread(
				string threadName,
				CancellationToken cancellationToken,
				ThreadPriority threadPriority,
				Func<CancellationToken, TReturn> runOnThreadFunc)
			{
				ThreadName = threadName;
				_runOnThreadFunc = runOnThreadFunc;
				_cancellationToken = cancellationToken;
				// Waiting for the thread's result is independent of cancellation of its work.
				_startedTask = _started.WaitAsync();
				_terminatedTask = _terminated.WaitAsync();
				var thread = new Thread(RunOnThread)
				{
					Name = threadName,
					Priority = threadPriority
				};
				thread.Start();
			}

			private void RunOnThread()
			{
				_started.Rise();

				try
				{
					TReturn result = _runOnThreadFunc(_cancellationToken);
					_cancellationToken.ThrowIfCancellationRequested();
					_result = new ResultValue(result, exception: null);
				}
				catch (Exception exception)
				{
					_result = new ResultValue(default, exception);
#					if DEBUG_EXCEPTIONS
					if (_result.Crashed)
						throw;
#					endif
				}
				finally
				{
					_terminated.Rise();
				}
			}

			#endregion

			public string ThreadName { get; }

			public async Task<ResultValue> WaitForTermination()
			{
				await _terminatedTask;
				return _result;
			}

			public async Task WaitForStart()
			{
				await _startedTask;
			}
		}

		#endregion

		public static Thread<TReturn> Start<TReturn>(
			string threadName,
			CancellationToken cancellationToken,
			ThreadPriority threadPriority,
			Func<CancellationToken, TReturn> synchronousThreadMethod)
		{
			return new Thread<TReturn>(threadName, cancellationToken, threadPriority, synchronousThreadMethod);
		}
	}
}

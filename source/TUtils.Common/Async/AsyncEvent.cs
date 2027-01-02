using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

// ReSharper disable InconsistentNaming

namespace TUtils.Common.Async
{
	/// <summary>
	/// An awaitable broadcast signal. Signals are not stored for future waits.
	/// </summary>
	public class AsyncEvent : AsyncEventBase<bool>
	{
		/// <summary>Creates a signal with an optional lifetime cancellation token.</summary>
		/// <param name="cancellationToken">The token that cancels waits, or null to omit token cancellation.</param>
		public AsyncEvent(CancellationToken? cancellationToken) : base(cancellationToken)
		{
		}

		/// <summary>
		/// Registers a wait for the next Rise. The constructor token or Dispose can cancel the wait.
		/// </summary>
		/// <exception cref="OperationCanceledException">The constructor token has already been canceled.</exception>
		/// <exception cref="ObjectDisposedException">The event has been disposed.</exception>
		public Task WaitAsync()
		{
			return RegisterWaiter();
		}

		/// <summary>Completes all currently registered waits.</summary>
		public void Rise()
		{
			DoForAllTasks(static waiter => waiter.TrySetResult(true));
		}
	}

	/// <summary>
	/// An awaitable broadcast signal that delivers the same result to all current waiters, without buffering it.
	/// </summary>
	public class AsyncEvent<TResult> : AsyncEventBase<TResult>
	{
		/// <summary>Creates a signal with a lifetime cancellation token.</summary>
		/// <param name="cancellationToken">The token that cancels waits, or CancellationToken.None.</param>
		public AsyncEvent(CancellationToken cancellationToken) : base(cancellationToken)
		{
		}

		/// <summary>
		/// Registers a wait for the result of the next Rise. The constructor token or Dispose can cancel the wait.
		/// </summary>
		/// <exception cref="OperationCanceledException">The constructor token has already been canceled.</exception>
		/// <exception cref="ObjectDisposedException">The event has been disposed.</exception>
		public Task<TResult> WaitAsync()
		{
			return RegisterWaiter();
		}

		/// <summary>Completes all currently registered waits with the same result.</summary>
		/// <param name="arg">The result to deliver to each waiter.</param>
		// ReSharper disable once UnusedMember.Global
		public void Rise(TResult arg)
		{
			DoForAllTasks(waiter => waiter.TrySetResult(arg));
		}
	}

	public class AsyncEventBase<TResult> : IDisposable
	{
		protected readonly CancellationToken? _cancellationToken;
		protected readonly List<TaskCompletionSource<TResult>> _waitingTasks;
		protected readonly object _sync = new object();
		private readonly CancellationTokenRegistration _cancelRegistration;
		private bool _isDisposed;

		protected AsyncEventBase(CancellationToken? cancellationToken)
		{
			_cancellationToken = cancellationToken;
			_waitingTasks = new List<TaskCompletionSource<TResult>>();
			_cancelRegistration = cancellationToken.HasValue
				? cancellationToken.Value.Register(OnCanceled)
				: default;
		}

		private void OnCanceled()
		{
			CancellationToken token = _cancellationToken.GetValueOrDefault();
			DoForAllTasks(waiter => waiter.TrySetCanceled(token));
		}

		internal Task<TResult> RegisterWaiter()
		{
			lock (_sync)
			{
				ObjectDisposedException.ThrowIf(_isDisposed, this);
				// Cancellation drains the waiter list under this same lock.
				_cancellationToken.GetValueOrDefault().ThrowIfCancellationRequested();
				var waiter = new TaskCompletionSource<TResult>();
				_waitingTasks.Add(waiter);
				return waiter.Task;
			}
		}

		protected void DoForAllTasks(Action<TaskCompletionSource<TResult>> action)
		{
			TaskCompletionSource<TResult>[] waiters;
			lock (_sync)
			{
				waiters = TakeWaitersUnderLock();
			}

			CompleteWaiters(waiters, action);
		}

		private static void CompleteWaiters(
			TaskCompletionSource<TResult>[] waiters,
			Action<TaskCompletionSource<TResult>> completeWaiterAction)
		{
			// Completing a waiter can run its continuation inline, so notify outside the lock.
			foreach (TaskCompletionSource<TResult> waiter in waiters)
			{
				if (!waiter.Task.IsCompleted)
				{
					completeWaiterAction(waiter);
				}
			}
		}

		private TaskCompletionSource<TResult>[] TakeWaitersUnderLock()
		{
			var waiters = _waitingTasks.ToArray();
			_waitingTasks.Clear();
			return waiters;
		}

		/// <summary>Cancels all still-registered waits and prevents new ones.</summary>
		public void Dispose()
		{
			TaskCompletionSource<TResult>[] waiters;
			lock (_sync)
			{
				if (_isDisposed)
				{
					return;
				}

				_isDisposed = true;
				waiters = TakeWaitersUnderLock();
			}

			// An in-flight cancellation callback may be running a waiter's continuation.
			_cancelRegistration.Unregister();
			CompleteWaiters(waiters, static waiter => waiter.TrySetCanceled());
		}
	}
}

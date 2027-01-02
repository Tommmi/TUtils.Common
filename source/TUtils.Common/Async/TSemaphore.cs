using System;
using System.Threading;
using System.Threading.Tasks;
// ReSharper disable InconsistentNaming

namespace TUtils.Common.Async
{
	/// <summary>
	/// Runs asynchronous operations one at a time, with optional reentrancy.
	/// </summary>
	/// <remarks>
	/// In reentrant mode, operations that inherit a live permit share it and are not serialized against each other.
	/// Other callers cannot acquire the permit until the last operation sharing it finishes.
	/// The constructor token and timeouts only apply to acquiring a new permit, not to executing callbacks.
	/// </remarks>
	public class TSemaphore : IDisposable
	{
		private readonly object _stateLock = new();
		private readonly SemaphoreSlim _semaphore = new(initialCount: 1, maxCount: 1);
		private readonly AsyncLocal<Permission> _taskLocalPermission;
		private readonly CancellationToken _acquisitionCancellationToken;
		private readonly CancellationTokenSource _waitCancellationSource;

		// Stored separately because CancellationTokenSource.Token throws after the source is disposed.
		private readonly CancellationToken _waitCancellationToken;
		private bool _disposalStarted;

		/// <summary>Creates a semaphore whose pending acquisitions can be canceled.</summary>
		/// <param name="cancellationToken">The token that cancels attempts to acquire a new permit.</param>
		/// <param name="reentranceable">Whether operations may share an inherited permit.</param>
		public TSemaphore(CancellationToken cancellationToken, bool reentranceable)
		{
			_acquisitionCancellationToken = cancellationToken;
			_waitCancellationSource = cancellationToken.CanBeCanceled
				? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
				: new CancellationTokenSource();
			_waitCancellationToken = _waitCancellationSource.Token;

			if (reentranceable)
			{
				_taskLocalPermission = new AsyncLocal<Permission>();
			}
		}

		/// <summary>Creates a semaphore without an external cancellation token.</summary>
		/// <param name="reentranceable">Whether operations may share an inherited permit.</param>
		public TSemaphore(bool reentranceable) : this(CancellationToken.None, reentranceable)
		{
		}

		/// <summary>
		/// Cancels pending acquisitions and rejects new operations with ObjectDisposedException.
		/// Operations that already hold a permit can finish.
		/// </summary>
		public void Dispose()
		{
			if (!TryBeginDisposal())
			{
				return;
			}

			// _semaphore is not disposed because running operations still have to release it.
			// SemaphoreSlim only needs disposal when AvailableWaitHandle is used.
			_waitCancellationSource.Cancel();
			_waitCancellationSource.Dispose();
		}

		public async Task DoSynchronized(Func<Task> action)
		{
			await RunWithLock(async () =>
			{
				await action();
				return ValueTuple.Create();
			}, timeout: null);
		}

		public async Task<TResult> DoSynchronized<TResult>(Func<Task<TResult>> action)
		{
			(_, TResult result) = await RunWithLock(action, timeout: null);
			return result;
		}

		public async Task<bool> TryDoSynchronizedWithTimeout(TimeSpan timeout, Func<Task> action)
		{
			(bool succeeded, _) = await RunWithLock(async () =>
			{
				await action();
				return ValueTuple.Create();
			}, timeout);

			return succeeded;
		}

		public async Task<(bool succeeded, TResult result)> TryDoSynchronizedWithTimeout<TResult>(
			TimeSpan timeout,
			Func<Task<TResult>> action)
		{
			return await RunWithLock(action, timeout);
		}

		private async Task<(bool succeeded, TResult result)> RunWithLock<TResult>(
			Func<Task<TResult>> actionFunc,
			TimeSpan? timeout)
		{
			Permission permission = TryGetTaskLocalPermissionAndEnter();

			// if semaphore isn't belonging to this task
			if (permission is null)
			{
				bool acquiredPermit = await TryEnterSlimSemaphore(timeout);
				if (!acquiredPermit)
				{
					return (succeeded: false, result: default);
				}
			}

			try
			{
				// A lease set inside the async wait helper would not flow back to the callback.
				permission ??= CreatePermissionAndAssignToTaskLocalStorage();
				TResult result = await actionFunc();
				return (succeeded: true, result);
			}
			finally
			{
				LeavePermission(permission);
			}
		}

		private Permission TryGetTaskLocalPermissionAndEnter()
		{
			lock (_stateLock)
			{
				ObjectDisposedException.ThrowIf(_disposalStarted, this);

				Permission taskLocalPermission = _taskLocalPermission?.Value;
				if (taskLocalPermission is null
					|| taskLocalPermission.ActiveOperationCount == 0)
				{
					return null;
				}

				taskLocalPermission.ActiveOperationCount++;
				return taskLocalPermission;
			}
		}

		private async Task<bool> TryEnterSlimSemaphore(TimeSpan? timeout)
		{
			_acquisitionCancellationToken.ThrowIfCancellationRequested();
			try
			{
				if (timeout.HasValue)
				{
					return await _semaphore.WaitAsync(timeout.Value, _waitCancellationToken);
				}

				await _semaphore.WaitAsync(_waitCancellationToken);
				return true;
			}
			catch (OperationCanceledException)
			{
				_acquisitionCancellationToken.ThrowIfCancellationRequested();
				throw;
			}
		}

		private Permission CreatePermissionAndAssignToTaskLocalStorage()
		{
			lock (_stateLock)
			{
				if (_disposalStarted)
				{
					throw new OperationCanceledException("The semaphore was disposed while acquiring a permit.");
				}
			}

			if (_taskLocalPermission is null)
			{
				return null;
			}

			var sharedPermit = new Permission();
			_taskLocalPermission.Value = sharedPermit;
			return sharedPermit;
		}

		private void LeavePermission(Permission permission)
		{
			int remainingOperations = 0;
			if (permission is not null)
			{
				lock (_stateLock)
				{
					permission.ActiveOperationCount--;
					remainingOperations = permission.ActiveOperationCount;
				}
			}

			if (remainingOperations == 0)
			{
				_semaphore.Release();
			}
		}

		private bool TryBeginDisposal()
		{
			lock (_stateLock)
			{
				if (_disposalStarted)
				{
					return false;
				}

				_disposalStarted = true;
				return true;
			}
		}

		private sealed class Permission
		{
			public int ActiveOperationCount { get; set; } = 1;
		}
	}
}

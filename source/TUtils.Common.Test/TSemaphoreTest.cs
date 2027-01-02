using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TUtils.Common.Async;

namespace TUtils.Common.Test
{
	[TestClass]
	public class TSemaphoreTest
	{
		private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);

		[TestMethod]
		[DataRow(false)]
		[DataRow(true)]
		public async Task IndependentOperationsAreSerialized(bool reentrant)
		{
			using var semaphore = new TSemaphore(reentranceable: reentrant);
			var releaseOwner = CreateGate();
			Task owner = semaphore.DoSynchronized(() => releaseOwner.Task);
			Task<int> contender = semaphore.DoSynchronized(() => Task.FromResult(42));

			try
			{
				Assert.IsFalse(contender.IsCompleted);
			}
			finally
			{
				releaseOwner.TrySetResult();
			}

			await owner.WaitAsync(TestTimeout);
			Assert.AreEqual(42, await contender.WaitAsync(TestTimeout));
		}

		[TestMethod]
		public async Task ReentrancySurvivesAwait()
		{
			using var semaphore = new TSemaphore(reentranceable: true);
			int result = await semaphore.DoSynchronized(async () =>
			{
				await Task.Yield();
				return await semaphore.DoSynchronized(() => Task.FromResult(42));
			}).WaitAsync(TestTimeout);

			Assert.AreEqual(42, result);
		}

		[TestMethod]
		public async Task QueuedOperationDoesNotGrantReentrancyToItsCaller()
		{
			using var semaphore = new TSemaphore(reentranceable: true);
			using var callerScope = new TSemaphore(reentranceable: true);
			var releaseOwner = CreateGate();
			Task owner = semaphore.DoSynchronized(() => releaseOwner.Task);

			try
			{
				await callerScope.DoSynchronized(async () =>
				{
					Task queued = semaphore.DoSynchronized(() => Task.CompletedTask);
					try
					{
						Assert.IsFalse(queued.IsCompleted);
						var attempt = await semaphore.TryDoSynchronizedWithTimeout(
							TimeSpan.Zero,
							() => Task.FromResult(42));
						Assert.IsFalse(attempt.succeeded);
					}
					finally
					{
						releaseOwner.TrySetResult();
						await queued.WaitAsync(TestTimeout);
					}
				}).WaitAsync(TestTimeout);
			}
			finally
			{
				releaseOwner.TrySetResult();
				await owner.WaitAsync(TestTimeout);
			}
		}

		[TestMethod]
		public async Task ReentrantChildKeepsPermitUntilItFinishes()
		{
			using var semaphore = new TSemaphore(reentranceable: true);
			var childEntered = CreateGate();
			var releaseChild = CreateGate();
			Task child = null;
			try
			{
				await semaphore.DoSynchronized(async () =>
				{
					child = semaphore.DoSynchronized(() =>
					{
						childEntered.SetResult();
						return releaseChild.Task;
					});
					await childEntered.Task.WaitAsync(TestTimeout);
				}).WaitAsync(TestTimeout);

				Assert.IsFalse(child.IsCompleted);
				Assert.IsFalse(await TryEnterImmediatelyAsync(semaphore));
			}
			finally
			{
				releaseChild.TrySetResult();
				if (child is not null)
				{
					await child.WaitAsync(TestTimeout);
				}
			}

			Assert.IsTrue(await TryEnterImmediatelyAsync(semaphore));
		}

		[TestMethod]
		public async Task InheritedContextCannotReenterAfterThePermitIsReleased()
		{
			using var semaphore = new TSemaphore(reentranceable: true);
			var startChild = CreateGate();
			Task<bool> child = null;
			await semaphore.DoSynchronized(() =>
			{
				child = Task.Run(async () =>
				{
					await startChild.Task;
					return await TryEnterImmediatelyAsync(semaphore);
				});
				return Task.CompletedTask;
			}).WaitAsync(TestTimeout);

			var releaseOwner = CreateGate();
			Task owner = semaphore.DoSynchronized(() => releaseOwner.Task);
			startChild.SetResult();
			try
			{
				Assert.IsFalse(await child.WaitAsync(TestTimeout));
			}
			finally
			{
				releaseOwner.TrySetResult();
				await owner.WaitAsync(TestTimeout);
			}
		}

		[TestMethod]
		public async Task TimedOutOperationDoesNotRunOrReleaseThePermit()
		{
			using var semaphore = new TSemaphore(reentranceable: false);
			var releaseOwner = CreateGate();
			Task owner = semaphore.DoSynchronized(() => releaseOwner.Task);
			try
			{
				bool actionRan = false;
				var attempt = await semaphore.TryDoSynchronizedWithTimeout(
					TimeSpan.FromMilliseconds(20),
					() =>
					{
						actionRan = true;
						return Task.FromResult(42);
					}).WaitAsync(TestTimeout);

				Assert.AreEqual((succeeded: false, result: 0), attempt);
				Assert.IsFalse(actionRan);
				Assert.IsFalse(await TryEnterImmediatelyAsync(semaphore));
			}
			finally
			{
				releaseOwner.TrySetResult();
				await owner.WaitAsync(TestTimeout);
			}
		}

		[TestMethod]
		public async Task FailedActionReleasesThePermit()
		{
			using var semaphore = new TSemaphore(reentranceable: true);
			await Assert.ThrowsExactlyAsync<InvalidOperationException>(
				() => semaphore.DoSynchronized(() => throw new InvalidOperationException()).WaitAsync(TestTimeout));

			Assert.IsTrue(await TryEnterImmediatelyAsync(semaphore));
		}

		[TestMethod]
		public async Task ConstructorTokenCancelsTheWaitButNotTheRunningAction()
		{
			using var cancellation = new CancellationTokenSource();
			using var semaphore = new TSemaphore(cancellation.Token, reentranceable: false);
			var releaseOwner = CreateGate();
			Task owner = semaphore.DoSynchronized(() => releaseOwner.Task);
			Task queued = semaphore.DoSynchronized(() => Task.CompletedTask);
			try
			{
				cancellation.Cancel();
				var canceled = await Assert.ThrowsAsync<OperationCanceledException>(() => queued.WaitAsync(TestTimeout));
				Assert.AreEqual(cancellation.Token, canceled.CancellationToken);
				Assert.IsFalse(owner.IsCompleted);
			}
			finally
			{
				releaseOwner.TrySetResult();
				await owner.WaitAsync(TestTimeout);
			}
		}

		[TestMethod]
		public async Task DisposeCancelsQueuedOperationsAndRejectsNewOnes()
		{
			using var semaphore = new TSemaphore(reentranceable: false);
			var releaseOwner = CreateGate();
			Task owner = semaphore.DoSynchronized(() => releaseOwner.Task);
			Task queued = semaphore.DoSynchronized(() => Task.CompletedTask);
			Task<bool> timed = semaphore.TryDoSynchronizedWithTimeout(TimeSpan.FromMinutes(1), () => Task.CompletedTask);

			try
			{
				await Task.Run(() =>
				{
					semaphore.Dispose();
					semaphore.Dispose();
				}).WaitAsync(TestTimeout);
				await Assert.ThrowsAsync<OperationCanceledException>(() => queued.WaitAsync(TestTimeout));
				await Assert.ThrowsAsync<OperationCanceledException>(() => timed.WaitAsync(TestTimeout));
				await Assert.ThrowsExactlyAsync<ObjectDisposedException>(
					() => semaphore.DoSynchronized(() => Task.CompletedTask).WaitAsync(TestTimeout));
				Assert.IsFalse(owner.IsCompleted);
			}
			finally
			{
				releaseOwner.TrySetResult();
			}

			await owner.WaitAsync(TestTimeout);
		}

		[TestMethod]
		public async Task DisposeDoesNotMaskFailureFromRunningAction()
		{
			using var semaphore = new TSemaphore(reentranceable: true);
			var releaseOwner = CreateGate();
			var expected = new InvalidOperationException("Action failed.");
			Task owner = semaphore.DoSynchronized(async () =>
			{
				await releaseOwner.Task;
				throw expected;
			});

			try
			{
				await Task.Run(semaphore.Dispose).WaitAsync(TestTimeout);
			}
			finally
			{
				releaseOwner.TrySetResult();
			}

			var failure = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => owner.WaitAsync(TestTimeout));
			Assert.AreSame(expected, failure);
		}

		private static Task<bool> TryEnterImmediatelyAsync(TSemaphore semaphore)
		{
			return semaphore
				.TryDoSynchronizedWithTimeout(TimeSpan.Zero, () => Task.CompletedTask)
				.WaitAsync(TestTimeout);
		}

		private static TaskCompletionSource CreateGate() => new(TaskCreationOptions.RunContinuationsAsynchronously);
	}
}

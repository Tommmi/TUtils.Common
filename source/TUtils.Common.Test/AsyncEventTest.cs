using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TUtils.Common.Async;

namespace TUtils.Common.Test
{
	[TestClass]
	public class AsyncEventTest
	{
		[TestMethod]
		public async Task TestAsyncEvent1()
		{
			using var ready = new AsyncEvent(cancellationToken: null);
			ready.Rise();
			Task firstWait = ready.WaitAsync();
			Task secondWait = ready.WaitAsync();
			Assert.IsFalse(firstWait.IsCompleted);
			Assert.IsFalse(secondWait.IsCompleted);

			ready.Rise();
			await Task.WhenAll(firstWait, secondWait).WaitAsync(TimeSpan.FromSeconds(5));

			using var published = new AsyncEvent<int>(CancellationToken.None);
			Task<int> firstResult = published.WaitAsync();
			Task<int> secondResult = published.WaitAsync();
			published.Rise(42);
			int[] results = await Task.WhenAll(firstResult, secondResult).WaitAsync(TimeSpan.FromSeconds(5));
			CollectionAssert.AreEqual(new[] { 42, 42 }, results);
		}

		[TestMethod]
		public void WaitAsyncRejectsAnAlreadyCanceledToken()
		{
			using var cancellationSource = new CancellationTokenSource();
			cancellationSource.Cancel();
			using var ready = new AsyncEvent(cancellationSource.Token);
			using var published = new AsyncEvent<int>(cancellationSource.Token);

			var readyCancellation = Assert.ThrowsExactly<OperationCanceledException>(() => { _ = ready.WaitAsync(); });
			var resultCancellation = Assert.ThrowsExactly<OperationCanceledException>(() => { _ = published.WaitAsync(); });
			Assert.AreEqual(cancellationSource.Token, readyCancellation.CancellationToken);
			Assert.AreEqual(cancellationSource.Token, resultCancellation.CancellationToken);
		}

		[TestMethod]
		public async Task CancelingTokenCancelsRegisteredWaits()
		{
			using var cancellationSource = new CancellationTokenSource();
			using var ready = new AsyncEvent(cancellationSource.Token);
			using var published = new AsyncEvent<int>(cancellationSource.Token);
			Task[] pendingWaits = [ready.WaitAsync(), published.WaitAsync()];

			cancellationSource.Cancel();

			foreach (Task pendingWait in pendingWaits)
			{
				Assert.IsTrue(pendingWait.IsCanceled);
				var cancellation = await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => pendingWait);
				Assert.AreEqual(cancellationSource.Token, cancellation.CancellationToken);
			}

			Assert.ThrowsExactly<OperationCanceledException>(() => { _ = ready.WaitAsync(); });
			Assert.ThrowsExactly<OperationCanceledException>(() => { _ = published.WaitAsync(); });
		}

		[TestMethod]
		public void DisposeCancelsRegisteredWaitsAndRejectsNewWaits()
		{
			using var ready = new AsyncEvent(cancellationToken: null);
			using var published = new AsyncEvent<int>(CancellationToken.None);
			Task readyWait = ready.WaitAsync();
			Task resultWait = published.WaitAsync();

			ready.Dispose();
			published.Dispose();

			Assert.IsTrue(readyWait.IsCanceled);
			Assert.IsTrue(resultWait.IsCanceled);
			Assert.ThrowsExactly<ObjectDisposedException>(() => { _ = ready.WaitAsync(); });
			Assert.ThrowsExactly<ObjectDisposedException>(() => { _ = published.WaitAsync(); });
		}
	}
}

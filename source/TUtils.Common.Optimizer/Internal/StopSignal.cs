namespace TUtils.Common.Optimizer.Internal;

/// <summary>Thread-safe one-way signal that requests a graceful stop.</summary>
internal sealed class StopSignal
{
    private readonly TaskCompletionSource _requested = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool IsRequested => _requested.Task.IsCompleted;

    public void Request() => _requested.TrySetResult();

    public Task WaitAsync(CancellationToken cancellationToken) => _requested.Task.WaitAsync(cancellationToken);
}

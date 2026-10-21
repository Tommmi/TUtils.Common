namespace TUtils.Common.Optimizer.Test;

internal sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
{
    public void Report(T value) => handler(value);
}

internal sealed class DelegateMutation(Func<int[], int[]> mutate) : IMutationStrategy
{
    public int[] Mutate(ReadOnlySpan<int> parent) => mutate(parent.ToArray());
}

internal sealed class CountingMutation(IMutationStrategy inner) : IMutationStrategy
{
    private int _count;

    public int Count => Volatile.Read(ref _count);

    public int[] Mutate(ReadOnlySpan<int> parent)
    {
        Interlocked.Increment(ref _count);
        return inner.Mutate(parent);
    }
}

/// <summary>Random shuffle; makes duplicate candidates practically impossible for larger sets.</summary>
internal sealed class ShuffleMutation : IMutationStrategy
{
    public int[] Mutate(ReadOnlySpan<int> parent)
    {
        int[] result = parent.ToArray();
        Random.Shared.Shuffle(result);
        return result;
    }
}

internal static class TestFunctions
{
    public static Task<double> Inversions(IReadOnlyList<int> permutation, CancellationToken _)
    {
        int count = 0;
        for (int i = 0; i < permutation.Count; i++)
        for (int j = i + 1; j < permutation.Count; j++)
            if (permutation[i] > permutation[j])
                count++;
        return Task.FromResult((double)count);
    }

    public static string Key(IReadOnlyList<int> permutation) => string.Join(",", permutation);
}

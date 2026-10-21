namespace TUtils.Common.Optimizer;

/// <summary>Configuration of a <see cref="PermutationOptimizer{T}"/>.</summary>
public sealed record PermutationOptimizerOptions
{
    /// <summary>Size n of a batch: parent permutation plus n-1 mutations. Must be &gt;= 1.</summary>
    public int BatchSize { get; init; } = 10;

    /// <summary>Recursion depth R below the root batch. 0 evaluates the root batch only. Must be &gt;= 0.</summary>
    /// <remarks>The number of candidates per round grows roughly with BatchSize^(Depth+1).</remarks>
    public int Depth { get; init; } = 1;

    /// <summary>Maximum number of concurrent calls of the evaluation function. Must be &gt;= 1.</summary>
    public int MaxDegreeOfParallelism { get; init; } = Environment.ProcessorCount;

    /// <summary>Maximum number of cached evaluations; least recently used entries are evicted. Must be &gt;= 1.</summary>
    public int CacheCapacity { get; init; } = 1_000_000;

    /// <summary>Mutation strategy used to create batch members.</summary>
    public IMutationStrategy Mutation { get; init; } = new AdjacentSwapMutation();

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(BatchSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(Depth, 0);
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxDegreeOfParallelism, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(CacheCapacity, 1);
        ArgumentNullException.ThrowIfNull(Mutation);
    }
}

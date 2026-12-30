namespace TUtils.Common.Optimizer;

/// <summary>Configuration of a <see cref="PermutationOptimizer{T}"/>.</summary>
public sealed record PermutationOptimizerOptions
{
    /// <summary>Maximum number of concurrent calls of the evaluation function. Must be &gt;= 1.</summary>
    /// <remarks>This is also the number of neighbors that a local descent evaluates at once.</remarks>
    public int MaxDegreeOfParallelism { get; init; } = Environment.ProcessorCount;

    /// <summary>Maximum number of cached evaluations; least recently used entries are evicted. Must be &gt;= 1.</summary>
    public int CacheCapacity { get; init; } = 1_000_000;

    /// <summary>Performs the jumps out of local minima.</summary>
    public IMutationStrategy JumpMutation { get; init; } = new AdjacentSwapMutation();

    /// <summary>
    /// Creates the strategy that controls the jump strength. Receives the number of objects and is called
    /// once per run; it must return a new instance each time because strategies are stateful.
    /// </summary>
    public Func<int, IJumpStrengthStrategy> CreateJumpStrength { get; init; } = AdaptiveJumpStrength.ForItemCount;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxDegreeOfParallelism, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(CacheCapacity, 1);
        ArgumentNullException.ThrowIfNull(JumpMutation);
        ArgumentNullException.ThrowIfNull(CreateJumpStrength);
    }
}

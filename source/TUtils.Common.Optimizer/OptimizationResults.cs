namespace TUtils.Common.Optimizer;

/// <summary>Reason of a progress report.</summary>
public enum ProgressReason
{
    /// <summary>A new global best permutation was found.</summary>
    NewBest,

    /// <summary>A round has been completed: the first descent from x0, or a jump with its descent.</summary>
    RoundCompleted,

    /// <summary>The run was stopped via <see cref="PermutationOptimizer{T}.Stop"/>.</summary>
    Stopped,

    /// <summary>The run was cancelled via the cancellation token.</summary>
    Cancelled,

    /// <summary>All permutations have been evaluated; the optimizer waits for stop or cancellation.</summary>
    SearchSpaceExhausted,
}

/// <summary>Statistics of a run.</summary>
/// <param name="EvaluationCount">Number of calls of the evaluation function.</param>
/// <param name="CacheHitCount">Number of candidates answered from the cache.</param>
/// <param name="CompletedRounds">Number of completed rounds.</param>
/// <param name="Elapsed">Time since the run was started.</param>
public sealed record OptimizationStatistics(
    long EvaluationCount,
    long CacheHitCount,
    long CompletedRounds,
    TimeSpan Elapsed);

/// <summary>Result of a run that was stopped via <see cref="PermutationOptimizer{T}.Stop"/>.</summary>
/// <param name="BestPermutation">Best permutation found.</param>
/// <param name="BestValue">Evaluation of <paramref name="BestPermutation"/>; NaN results are treated as +infinity.</param>
/// <param name="Statistics">Run statistics.</param>
public sealed record OptimizationResult<T>(
    IReadOnlyList<T> BestPermutation,
    double BestValue,
    OptimizationStatistics Statistics);

/// <summary>Immutable progress snapshot.</summary>
/// <param name="Reason">Reason of the report.</param>
/// <param name="Round">Current round number (1-based).</param>
/// <param name="BestPermutation">Best permutation found so far.</param>
/// <param name="BestValue">Evaluation of <paramref name="BestPermutation"/>.</param>
/// <param name="Statistics">Run statistics.</param>
public sealed record OptimizationProgress<T>(
    ProgressReason Reason,
    long Round,
    IReadOnlyList<T> BestPermutation,
    double BestValue,
    OptimizationStatistics Statistics);

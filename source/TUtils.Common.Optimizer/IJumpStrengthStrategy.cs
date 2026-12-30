namespace TUtils.Common.Optimizer;

/// <summary>Decides how far the next jump out of the current local minimum goes.</summary>
/// <remarks>
/// Strategies are stateful. Every run uses its own instance
/// (see <see cref="PermutationOptimizerOptions.CreateJumpStrength"/>) and never calls it concurrently.
/// </remarks>
public interface IJumpStrengthStrategy
{
    /// <summary>Strength of the next jump, passed to <see cref="IMutationStrategy.Mutate"/>. Must be &gt;= 1.</summary>
    int Steps { get; }

    /// <summary>Called once after every jump whose local descent has been completed.</summary>
    /// <param name="result">Outcome of the jump.</param>
    void Adapt(JumpResult result);
}

/// <summary>Outcome of a jump and its subsequent local descent.</summary>
/// <param name="Outcome">Where the descent ended relative to the current minimum.</param>
/// <param name="EvaluationCount">Calls of the evaluation function caused by the jump and its descent, without cache hits.</param>
public sealed record JumpResult(JumpOutcome Outcome, long EvaluationCount);

/// <summary>Where the local descent after a jump ended.</summary>
public enum JumpOutcome
{
    /// <summary>A strictly better minimum was reached; it becomes the current minimum.</summary>
    Improved,

    /// <summary>The descent led back to the current minimum; the jump was probably too short.</summary>
    ReturnedToSameMinimum,

    /// <summary>A different minimum was reached, but it is not strictly better.</summary>
    ReachedOtherMinimum,
}

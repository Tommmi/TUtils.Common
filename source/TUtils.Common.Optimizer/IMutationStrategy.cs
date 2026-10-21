namespace TUtils.Common.Optimizer;

/// <summary>
/// Creates a variant of a permutation. Permutations are represented as index arrays:
/// index <c>i</c> refers to the object at position <c>i</c> of the start permutation x0.
/// </summary>
/// <remarks>
/// Implementations must be thread-safe if <see cref="PermutationOptimizerOptions.MaxDegreeOfParallelism"/> is greater than 1.
/// </remarks>
public interface IMutationStrategy
{
    /// <summary>
    /// Returns a new permutation derived from <paramref name="parent"/>.
    /// Must not modify <paramref name="parent"/> and must return a permutation of the same indices.
    /// </summary>
    int[] Mutate(ReadOnlySpan<int> parent);
}

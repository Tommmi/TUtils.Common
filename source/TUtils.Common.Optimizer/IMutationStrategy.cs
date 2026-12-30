namespace TUtils.Common.Optimizer;

/// <summary>
/// Performs a jump: derives a permutation from a local minimum so that the search can leave it.
/// Permutations are represented as index arrays: index <c>i</c> refers to the object at position
/// <c>i</c> of the start permutation x0.
/// </summary>
/// <remarks>
/// Implementations must be thread-safe if the same instance is used by several optimizers running in parallel.
/// </remarks>
public interface IMutationStrategy
{
    /// <summary>
    /// Returns a new permutation derived from <paramref name="parent"/>.
    /// Must not modify <paramref name="parent"/> and must return a permutation of the same indices.
    /// </summary>
    /// <param name="parent">Permutation to start from.</param>
    /// <param name="steps">Jump strength (&gt;= 1): number of mutation steps to apply.</param>
    int[] Mutate(ReadOnlySpan<int> parent, int steps);
}

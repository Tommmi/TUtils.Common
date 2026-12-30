namespace TUtils.Common.Optimizer.Internal;

/// <summary>Maps index permutations to the objects of the start permutation.</summary>
internal static class PermutationMapper
{
    public static IReadOnlyList<T> ToObjects<T>(T[] items, int[] indices) =>
        Array.AsReadOnly(Array.ConvertAll(indices, index => items[index]));
}

namespace TUtils.Common.Optimizer.Internal;

/// <summary>Index permutation together with its evaluation. The array must not be modified.</summary>
internal sealed record EvaluatedPermutation(int[] Indices, double Value);

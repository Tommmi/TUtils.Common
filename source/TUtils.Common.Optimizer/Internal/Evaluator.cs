namespace TUtils.Common.Optimizer.Internal;

/// <summary>Evaluates index permutations via cache and user function and updates the run state.</summary>
internal sealed class Evaluator<T>
{
    private readonly T[] _items;
    private readonly Func<IReadOnlyList<T>, CancellationToken, Task<double>> _evaluate;
    private readonly EvaluationCache _cache;
    private readonly RunState<T> _state;

    public Evaluator(
        T[] items,
        Func<IReadOnlyList<T>, CancellationToken, Task<double>> evaluate,
        EvaluationCache cache,
        RunState<T> state)
    {
        _items = items;
        _evaluate = evaluate;
        _cache = cache;
        _state = state;
    }

    public static T[] ToObjects(T[] items, int[] indices)
    {
        var result = new T[indices.Length];
        for (int i = 0; i < indices.Length; i++)
            result[i] = items[indices[i]];
        return result;
    }

    public async ValueTask EvaluateAsync(int[] candidate, CancellationToken cancellationToken)
    {
        var task = _cache.GetOrEvaluate(
            new PermutationKey(candidate),
            key => InvokeAsync(key.Indices, cancellationToken),
            out bool isHit);

        if (isHit)
            _state.RecordCacheHit();

        double value = await task.ConfigureAwait(false);

        // Cache hits were already offered by the request that triggered the evaluation.
        if (!isHit)
            _state.OfferCandidate(candidate, value);
    }

    private async Task<double> InvokeAsync(int[] indices, CancellationToken cancellationToken)
    {
        _state.RecordEvaluation();
        var permutation = Array.AsReadOnly(ToObjects(_items, indices));
        double value = await _evaluate(permutation, cancellationToken).ConfigureAwait(false);
        return double.IsNaN(value) ? double.PositiveInfinity : value;
    }
}

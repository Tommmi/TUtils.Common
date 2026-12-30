namespace TUtils.Common.Optimizer.Internal;

/// <summary>
/// Executes one run: descends from the start permutation to a local minimum, then repeatedly jumps out of the
/// current minimum, descends again and keeps the new minimum only if it is strictly better.
/// </summary>
internal sealed class IteratedLocalSearch<T>
{
    private readonly Evaluator<T> _evaluator;
    private readonly LocalDescent<T> _descent;
    private readonly IMutationStrategy _mutation;
    private readonly IJumpStrengthStrategy _jumpStrength;
    private readonly RunState<T> _state;
    private readonly StopSignal _stopSignal;

    public IteratedLocalSearch(
        Evaluator<T> evaluator,
        LocalDescent<T> descent,
        IMutationStrategy mutation,
        IJumpStrengthStrategy jumpStrength,
        RunState<T> state,
        StopSignal stopSignal)
    {
        _evaluator = evaluator;
        _descent = descent;
        _mutation = mutation;
        _jumpStrength = jumpStrength;
        _state = state;
        _stopSignal = stopSignal;
    }

    public async Task<OptimizationResult<T>> RunAsync(int[] start, CancellationToken cancellationToken)
    {
        try
        {
            await SearchUntilStoppedAsync(start, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            _state.Report(ProgressReason.Stopped);
            return _state.CreateResult();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _state.Report(ProgressReason.Cancelled);
            throw;
        }
    }

    private async Task SearchUntilStoppedAsync(int[] start, CancellationToken cancellationToken)
    {
        // The start is always evaluated so that a result exists even if the stop was requested before the run.
        var evaluatedStart = await _evaluator.EvaluateAsync(start, cancellationToken).ConfigureAwait(false);
        var minimum = await _descent.DescendAsync(evaluatedStart, cancellationToken).ConfigureAwait(false);

        while (minimum is not null)
        {
            _state.CompleteRound();
            cancellationToken.ThrowIfCancellationRequested();
            if (_stopSignal.IsRequested)
                return;

            if (_evaluator.IsSearchSpaceExhausted)
            {
                _state.Report(ProgressReason.SearchSpaceExhausted);
                await _stopSignal.WaitAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            minimum = await JumpAndDescendAsync(minimum, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Returns the minimum to continue with, or null if a stop was requested before the descent ended.</summary>
    private async Task<EvaluatedPermutation?> JumpAndDescendAsync(
        EvaluatedPermutation current, CancellationToken cancellationToken)
    {
        long evaluationCountBefore = _state.EvaluationCount;
        var landing = await _evaluator.EvaluateAsync(Jump(current.Indices), cancellationToken).ConfigureAwait(false);
        var reached = await _descent.DescendAsync(landing, cancellationToken).ConfigureAwait(false);
        if (reached is null)
            return null;

        JumpOutcome outcome = Compare(reached, current);
        _jumpStrength.Adapt(new JumpResult(outcome, _state.EvaluationCount - evaluationCountBefore));
        return outcome == JumpOutcome.Improved ? reached : current;
    }

    private static JumpOutcome Compare(EvaluatedPermutation reached, EvaluatedPermutation current)
    {
        if (reached.Value < current.Value)
            return JumpOutcome.Improved;

        return reached.Indices.AsSpan().SequenceEqual(current.Indices)
            ? JumpOutcome.ReturnedToSameMinimum
            : JumpOutcome.ReachedOtherMinimum;
    }

    private int[] Jump(int[] parent)
    {
        int steps = _jumpStrength.Steps;
        if (steps < 1)
            throw new InvalidOperationException(
                $"Jump strength strategy {_jumpStrength.GetType().Name} returned {steps}; at least 1 is required.");

        int[]? result = _mutation.Mutate(parent, steps);
        if (result is null || result.Length != parent.Length)
            throw new InvalidOperationException(
                $"Mutation strategy {_mutation.GetType().Name} returned a permutation of invalid length.");

        var seen = new bool[result.Length];
        foreach (int index in result)
        {
            if ((uint)index >= (uint)seen.Length || seen[index])
                throw new InvalidOperationException(
                    $"Mutation strategy {_mutation.GetType().Name} returned an invalid permutation.");
            seen[index] = true;
        }

        return result;
    }
}

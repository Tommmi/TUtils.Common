using System.Diagnostics;

namespace TUtils.Common.Optimizer.Internal;

/// <summary>Global best result, statistics and progress reporting of one run.</summary>
internal sealed class RunState<T>
{
    private readonly object _sync = new();
    private readonly T[] _items;
    private readonly IProgress<OptimizationProgress<T>>? _progress;
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
    private int[] _bestIndices;
    private double _bestValue = double.PositiveInfinity;
    private long _evaluationCount;
    private long _cacheHitCount;
    private long _completedRounds;
    private long _round = 1;

    public RunState(T[] items, int[] start, IProgress<OptimizationProgress<T>>? progress)
    {
        _items = items;
        _bestIndices = start;
        _progress = progress;
    }

    public int[] BestIndices
    {
        get
        {
            lock (_sync)
                return _bestIndices;
        }
    }

    public void RecordEvaluation() => Interlocked.Increment(ref _evaluationCount);

    public void RecordCacheHit() => Interlocked.Increment(ref _cacheHitCount);

    public void OfferCandidate(int[] indices, double value)
    {
        lock (_sync)
        {
            if (!(value < _bestValue))
                return;

            _bestIndices = indices;
            _bestValue = value;
            ReportCore(ProgressReason.NewBest);
        }
    }

    public void CompleteRound()
    {
        lock (_sync)
        {
            _completedRounds++;
            ReportCore(ProgressReason.RoundCompleted);
            _round++;
        }
    }

    public void Report(ProgressReason reason)
    {
        lock (_sync)
            ReportCore(reason);
    }

    public OptimizationResult<T> CreateResult()
    {
        lock (_sync)
            return new OptimizationResult<T>(Map(_bestIndices), _bestValue, CreateStatistics());
    }

    // Reports are sent while holding the lock so that receivers observe best values in monotonic order.
    private void ReportCore(ProgressReason reason) =>
        _progress?.Report(new OptimizationProgress<T>(
            reason, _round, Map(_bestIndices), _bestValue, CreateStatistics()));

    private OptimizationStatistics CreateStatistics() => new(
        Interlocked.Read(ref _evaluationCount),
        Interlocked.Read(ref _cacheHitCount),
        _completedRounds,
        _stopwatch.Elapsed);

    private IReadOnlyList<T> Map(int[] indices) => Array.AsReadOnly(Evaluator<T>.ToObjects(_items, indices));
}

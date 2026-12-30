using FluentAssertions;
using TUtils.Common.Optimizer.Internal;

namespace TUtils.Common.Optimizer.Test;

[TestClass]
public class EvaluationCacheTests
{
    // TST-09
    [TestMethod]
    public void Add_CapacityExceeded_EvictsLeastRecentlyUsedEntry()
    {
        var cache = new EvaluationCache(capacity: 2);
        cache.Add(new PermutationKey([0, 1, 2]), 10);
        cache.Add(new PermutationKey([0, 2, 1]), 20);
        cache.TryGet(new PermutationKey([0, 1, 2]), out _).Should().BeTrue();

        cache.Add(new PermutationKey([1, 0, 2]), 30);

        cache.Count.Should().Be(2);
        cache.TryGet(new PermutationKey([0, 2, 1]), out _).Should().BeFalse();
        cache.TryGet(new PermutationKey([0, 1, 2]), out double value).Should().BeTrue();
        value.Should().Be(10);
    }
}

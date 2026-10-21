namespace TUtils.Common.Optimizer.Internal;

/// <summary>Index permutation with structural equality. The wrapped array must not be modified.</summary>
internal sealed class PermutationKey : IEquatable<PermutationKey>
{
    private readonly int _hash;

    public PermutationKey(int[] indices)
    {
        Indices = indices;
        var hash = new HashCode();
        foreach (int index in indices)
            hash.Add(index);
        _hash = hash.ToHashCode();
    }

    public int[] Indices { get; }

    public bool Equals(PermutationKey? other) =>
        ReferenceEquals(this, other)
        || (other is not null && _hash == other._hash && Indices.AsSpan().SequenceEqual(other.Indices));

    public override bool Equals(object? obj) => Equals(obj as PermutationKey);

    public override int GetHashCode() => _hash;
}

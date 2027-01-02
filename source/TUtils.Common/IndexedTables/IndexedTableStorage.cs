#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;

namespace TUtils.Common.IndexedTables;

/// <summary>Stores rows and maintains the on-demand indexes used by generated tables.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class IndexedTableStorage<TRow> where TRow : notnull
{
    private static long _lastAssignedColumnId;

    private readonly CompositeIndexDefinition _rowIdentity;
    private readonly Dictionary<object?[], StoredRow> _rowByKey;
    private readonly Dictionary<object, IRowIndex> _indexByDefinition = new();

    public IndexedTableStorage(params ColumnDefinition[] columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one column is required.", nameof(columns));
        }

        ColumnDefinition[] orderedColumns = columns.OrderBy(static column => column.Id).ToArray();
        _rowIdentity = new CompositeIndexDefinition(orderedColumns);
        _rowByKey = new(_rowIdentity.GetKeyComparer());
    }

    public void Insert(TRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        AddRow(_rowIdentity.ReadKey(row), row);
    }

    public void Upsert(TRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        object?[] key = _rowIdentity.ReadKey(row);
        if (_rowByKey.TryGetValue(key, out StoredRow? storedRow))
        {
            // Secondary indexes reference the same entry, and its indexed values are unchanged.
            storedRow.Value = row;
            return;
        }

        AddRow(key, row);
    }

    public void Remove(TRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        object?[] key = _rowIdentity.ReadKey(row);
        if (!_rowByKey.Remove(key, out StoredRow? storedRow))
        {
            return;
        }

        try
        {
            ForeachIndex(storedRow, static (index, rowToRemove) => index.Remove(rowToRemove));
        }
        catch
        {
            _rowByKey.Add(storedRow.Key, storedRow);
            throw;
        }
    }

    public int RemoveWhere(Filter filter)
    {
        IReadOnlyList<TRow> matchingRows = Find(filter);
        foreach (TRow row in matchingRows)
        {
            Remove(row);
        }

        return matchingRows.Count;
    }

    public void Clear()
    {
        _rowByKey.Clear();
        _indexByDefinition.Clear();
    }

    public IReadOnlyList<TRow> GetAllRows() => _rowByKey.Values.Select(static row => row.Value).ToArray();

    public IReadOnlyList<TRow> Find<TKey>(Column<TKey> column, TKey value)
    {
        ArgumentNullException.ThrowIfNull(column);
        var key = new SingleColumnKey<TKey>(value);
        return FindByIndex(column, key);
    }

    public IReadOnlyList<TRow> Find(Filter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return filter.FindIn(this);
    }

    private void AddRow(object?[] key, TRow row)
    {
        var storedRow = new StoredRow(key, row);
        if (!_rowByKey.TryAdd(key, storedRow))
        {
            throw new InvalidOperationException("A row with the same column values already exists.");
        }

        try
        {
            ForeachIndex(storedRow, static (index, rowToInsert) => index.Add(rowToInsert));
        }
        catch
        {
            _rowByKey.Remove(key);
            throw;
        }
    }

    private void ForeachIndex(StoredRow row, Action<IRowIndex, StoredRow> updateIndexAction)
    {
        try
        {
            foreach (IRowIndex index in _indexByDefinition.Values)
            {
                updateIndexAction(index, row);
            }
        }
        catch
        {
            // A failed update can leave the indexes out of sync with the row set.
            _indexByDefinition.Clear();
            throw;
        }
    }

    private IReadOnlyList<TRow> FindByIndex<TKey>(IIndexDefinition<TKey> definition, TKey key) where TKey : notnull
    {
        RowIndex<TKey> index = GetOrBuildIndex(definition);
        return index.FindSnapshot(key);
    }

    private IReadOnlyList<TRow> FindByCompositeIndex(CompositeIndexDefinition definition, object?[] key)
    {
        if (!_rowIdentity.Equals(definition))
        {
            return FindByIndex(definition, key);
        }

        return _rowByKey.TryGetValue(key, out StoredRow? storedRow)
            ? new[] { storedRow.Value }
            : Array.Empty<TRow>();
    }

    private RowIndex<TKey> GetOrBuildIndex<TKey>(IIndexDefinition<TKey> definition) where TKey : notnull
    {
        if (_indexByDefinition.TryGetValue(definition, out IRowIndex? existingIndex))
        {
            return (RowIndex<TKey>)existingIndex;
        }

        var index = new RowIndex<TKey>(definition);
        foreach (StoredRow row in _rowByKey.Values)
        {
            index.Add(row);
        }

        _indexByDefinition.Add(definition, index);
        return index;
    }

    internal interface IIndexDefinition<TKey> where TKey : notnull
    {
        TKey ReadKey(TRow row);
        IEqualityComparer<TKey> GetKeyComparer() => EqualityComparer<TKey>.Default;
    }

    public abstract class ColumnDefinition
    {
        internal ColumnDefinition()
        {
        }

        internal long Id { get; } = Interlocked.Increment(ref _lastAssignedColumnId);
        internal abstract object? ReadValue(TRow row);
        internal abstract bool ValuesEqual(object? leftValue, object? rightValue);
        internal abstract int GetValueHashCode(object? value);
    }

    public sealed class Column<TKey> : ColumnDefinition, IIndexDefinition<SingleColumnKey<TKey>>
    {
        private readonly Func<TRow, TKey> _readKeyFunc;

        public Column(Func<TRow, TKey> readKeyFunc)
        {
            ArgumentNullException.ThrowIfNull(readKeyFunc);
            _readKeyFunc = readKeyFunc;
        }

        public Condition EqualTo(TKey value) => new EqualityCondition<TKey>(this, value);

        internal override object? ReadValue(TRow row) => _readKeyFunc(row);

        internal override bool ValuesEqual(object? leftValue, object? rightValue)
        {
            TKey typedLeftValue = (TKey)leftValue!;
            TKey typedRightValue = (TKey)rightValue!;
            return EqualityComparer<TKey>.Default.Equals(typedLeftValue, typedRightValue);
        }

        internal override int GetValueHashCode(object? value)
        {
            return value is null ? 0 : EqualityComparer<TKey>.Default.GetHashCode((TKey)value);
        }

        SingleColumnKey<TKey> IIndexDefinition<SingleColumnKey<TKey>>.ReadKey(TRow row) => new(_readKeyFunc(row));
    }

    // A column value can be null, but a dictionary key cannot.
    internal readonly record struct SingleColumnKey<TKey>(TKey Value);

    public abstract class Filter
    {
        private static readonly IComparer<Condition> _columnOrder = Comparer<Condition>.Create(
            static (left, right) => left.Column.Id.CompareTo(right.Column.Id));

        private readonly Condition[] _orderedConditions;
        private readonly CompositeLookup? _compositeLookup;

        protected Filter(Condition firstCondition)
        {
            ArgumentNullException.ThrowIfNull(firstCondition);
            _orderedConditions = [firstCondition];
        }

        protected Filter(Filter filter, Condition nextCondition)
        {
            ArgumentNullException.ThrowIfNull(filter);
            ArgumentNullException.ThrowIfNull(nextCondition);
            _orderedConditions = InsertConditionInColumnOrder(filter._orderedConditions, nextCondition);
            _compositeLookup = new CompositeLookup(_orderedConditions);
        }

        internal IReadOnlyList<TRow> FindIn(IndexedTableStorage<TRow> table)
        {
            if (_compositeLookup.HasValue)
            {
                return _compositeLookup.Value.FindIn(table);
            }

            return _orderedConditions[0].FindIn(table);
        }

        private static Condition[] InsertConditionInColumnOrder(Condition[] orderedConditions, Condition nextCondition)
        {
            int searchResult = Array.BinarySearch(orderedConditions, nextCondition, _columnOrder);
            bool hasConditionForColumn = searchResult >= 0;
            if (hasConditionForColumn)
            {
                throw new ArgumentException(
                    "The filter already contains a condition for this column.", nameof(nextCondition));
            }

            int insertionIndex = ~searchResult;
            var updatedConditions = new Condition[orderedConditions.Length + 1];
            orderedConditions.AsSpan(0, insertionIndex).CopyTo(updatedConditions);
            updatedConditions[insertionIndex] = nextCondition;
            orderedConditions.AsSpan(insertionIndex).CopyTo(updatedConditions.AsSpan(insertionIndex + 1));
            return updatedConditions;
        }
    }

    public abstract class Condition
    {
        internal Condition()
        {
        }

        internal abstract ColumnDefinition Column { get; }
        internal abstract object? Value { get; }
        internal abstract IReadOnlyList<TRow> FindIn(IndexedTableStorage<TRow> table);
    }

    private sealed class EqualityCondition<TKey>(Column<TKey> column, TKey value) : Condition
    {
        internal override ColumnDefinition Column => column;
        internal override object? Value => value;

        internal override IReadOnlyList<TRow> FindIn(IndexedTableStorage<TRow> table) => table.Find(column, value);
    }

    private readonly struct CompositeLookup(Condition[] orderedConditions)
    {
        private readonly CompositeIndexDefinition _definition = new(
            Array.ConvertAll(orderedConditions, static condition => condition.Column));
        private readonly object?[] _key = Array.ConvertAll(orderedConditions, static condition => condition.Value);

        public IReadOnlyList<TRow> FindIn(IndexedTableStorage<TRow> table)
        {
            return table.FindByCompositeIndex(_definition, _key);
        }
    }

    private sealed class CompositeIndexDefinition(ColumnDefinition[] orderedColumns)
        : IIndexDefinition<object?[]>, IEquatable<CompositeIndexDefinition>
    {
        private readonly ColumnDefinition[] _orderedColumns = orderedColumns;
        private readonly int _columnSetHashCode = GetColumnSetHashCode(orderedColumns);

        public object?[] ReadKey(TRow row)
        {
            var key = new object?[_orderedColumns.Length];
            for (int i = 0; i < _orderedColumns.Length; i++)
            {
                key[i] = _orderedColumns[i].ReadValue(row);
            }

            return key;
        }

        public IEqualityComparer<object?[]> GetKeyComparer() => new CompositeKeyComparer(_orderedColumns);

        public bool Equals(CompositeIndexDefinition? other)
        {
            if (ReferenceEquals(this, other))
            {
                return true;
            }

            return other is not null
                && _orderedColumns.SequenceEqual(other._orderedColumns, ReferenceEqualityComparer.Instance);
        }

        public override bool Equals(object? obj) => obj is CompositeIndexDefinition other && Equals(other);

        public override int GetHashCode() => _columnSetHashCode;

        private static int GetColumnSetHashCode(ColumnDefinition[] orderedColumns)
        {
            var hash = new HashCode();
            foreach (ColumnDefinition column in orderedColumns)
            {
                hash.Add(column.Id);
            }

            return hash.ToHashCode();
        }
    }

    private sealed class CompositeKeyComparer(ColumnDefinition[] columns) : IEqualityComparer<object?[]>
    {
        public bool Equals(object?[]? left, object?[]? right)
        {
            if (ReferenceEquals(left, right))
            {
                return true;
            }

            if (left is null || right is null)
            {
                return false;
            }

            for (int i = 0; i < columns.Length; i++)
            {
                if (!columns[i].ValuesEqual(left[i], right[i]))
                {
                    return false;
                }
            }

            return true;
        }

        public int GetHashCode(object?[] key)
        {
            var hash = new HashCode();
            for (int i = 0; i < columns.Length; i++)
            {
                int valueHashCode = columns[i].GetValueHashCode(key[i]);
                hash.Add(valueHashCode);
            }

            return hash.ToHashCode();
        }
    }

    private interface IRowIndex
    {
        void Add(StoredRow row);
        void Remove(StoredRow row);
    }

    private sealed class StoredRow(object?[] key, TRow value)
    {
        public object?[] Key { get; } = key;
        public TRow Value { get; set; } = value;
    }

    private sealed class RowIndex<TKey> : IRowIndex where TKey : notnull
    {
        private readonly IIndexDefinition<TKey> _definition;
        private readonly Dictionary<TKey, HashSet<StoredRow>> _rowsByKey;

        public RowIndex(IIndexDefinition<TKey> definition)
        {
            _definition = definition;
            _rowsByKey = new(definition.GetKeyComparer());
        }

        public IReadOnlyList<TRow> FindSnapshot(TKey key)
        {
            return _rowsByKey.TryGetValue(key, out HashSet<StoredRow>? matchingRows)
                ? matchingRows.Select(static row => row.Value).ToArray()
                : Array.Empty<TRow>();
        }

        public void Add(StoredRow row)
        {
            TKey key = _definition.ReadKey(row.Value);
            if (!_rowsByKey.TryGetValue(key, out HashSet<StoredRow>? rows))
            {
                rows = new HashSet<StoredRow>(ReferenceEqualityComparer.Instance);
                _rowsByKey.Add(key, rows);
            }

            rows.Add(row);
        }

        public void Remove(StoredRow row)
        {
            TKey key = _definition.ReadKey(row.Value);
            if (!_rowsByKey.TryGetValue(key, out HashSet<StoredRow>? rows))
            {
                return;
            }

            rows.Remove(row);
            if (rows.Count == 0)
            {
                _rowsByKey.Remove(key);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

// ReSharper disable once CheckNamespace
namespace TUtils.Common
{
	/// <summary>
	/// A set of rows, that provides performance optimzed Find-methods to it's values.
	/// 
	/// </summary>
	public class IndexedTableBase
	{
		#region types

		/// <summary>
		/// It's like a database index: represents an index of one or more columns of a row-set.
		/// Contains a mapping between keys and matching rows
		/// </summary>
		protected class Index
		{
			/// <summary>
			/// Stores rows for one index key. The dictionary is allocated only after a second insertion.
			/// </summary>
			private class RowBucket
			{
				private Dictionary<ComparableObjectArray, bool> _rows;
				private ComparableObjectArray _singleRow;

				public bool IsEmpty => _rows is null ? _singleRow is null : _rows.Count == 0;

				public void AddRow(ComparableObjectArray row)
				{
					if (_rows is not null)
					{
						_rows[row] = true;
						return;
					}

					if (_singleRow is null)
					{
						_singleRow = row;
						return;
					}

					_rows = new Dictionary<ComparableObjectArray, bool>();
					_rows[_singleRow] = true;
					_rows[row] = true;
					_singleRow = null;
				}

				public void RemoveRow(ComparableObjectArray row)
				{
					if (_rows is not null)
					{
						_rows.Remove(row);
						return;
					}

					if (_singleRow is not null && _singleRow == row)
					{
						_singleRow = null;
					}
				}

				public IEnumerable<ComparableObjectArray> SnapshotRows()
				{
					if (_rows is not null)
					{
						return _rows.Keys.ToList();
					}

					if (_singleRow is not null)
					{
						return new[] { _singleRow };
					}

					return new ComparableObjectArray[0];
				}
			}

			/// <summary>
			/// The column numbers of the columns which are being indexed by this Index object.
			/// Zero-based !
			/// size: number of indexed columns
			/// </summary>
			private readonly int[] _indexedColPositions;

			/// <summary>
			/// Dictionary !
			/// (indexed row values) -> (rows matching the pattern)
			/// e.g.: Assume the table contains 4 columns of type int - 
			/// One entry of the dictionary could be:
			/// (null,2,12,null) -> {(11,2,12,65),(53,2,12,73),(25,2,12,53)}
			/// This means the key (null,2,12,null) references 3 rows with same key-pattern
			/// </summary>
			private readonly Dictionary<ComparableObjectArray, RowBucket> _rowsByKey = new();

			/// <summary>
			/// 
			/// </summary>
			/// <param name="indexedColPositions">
			/// The column numbers of the columns which are being indexed by this Index object.
			/// Zero-based !
			/// size: number of indexed columns
			/// Must be ordered !
			/// e.g.: (1,3,6)
			/// </param>
			public Index(int[] indexedColPositions)
			{
				_indexedColPositions = indexedColPositions;
			}

			/// <summary>
			/// Checks if given index-definition is the same as this index
			/// </summary>
			/// <param name="indexedColPositions"></param>
			/// <returns></returns>
			public bool IsEqual(int[] indexedColPositions)
			{
				if (_indexedColPositions.Length != indexedColPositions.Length)
					return false;

				// ReSharper disable once LoopCanBeConvertedToQuery
				for (int i = 0; i < indexedColPositions.Length; i++)
				{
					if (_indexedColPositions[i] != indexedColPositions[i])
						return false;
				}

				return true;
			}

			/// <summary>
			/// All rows of table. Since all rows will be indexed the index conatins all 
			/// rows of the table.
			/// Note ! A data table "IndexedTableBase" may contain more than one Index.
			/// Each Index contains all rows !
			/// </summary>
			/// <returns></returns>
			internal IEnumerable<ComparableObjectArray> GetAllValues()
			{
				var rows = new List<ComparableObjectArray>();
				foreach (RowBucket bucket in _rowsByKey.Values)
				{
					rows.AddRange(bucket.SnapshotRows());
				}

				return rows;
			}

			/// <summary>Returns a snapshot of the rows for the given key, or null if the key is absent.</summary>
			internal IEnumerable<ComparableObjectArray> GetValuesOfKey(ComparableObjectArray key)
			{
				if (_rowsByKey.TryGetValue(key, out RowBucket bucket))
				{
					return bucket.SnapshotRows();
				}

				return null;
			}

			/// <summary>
			/// e.g.:
			/// value = (63,0,765,7) and _indexedColPositions= {1,2}
			/// ==> 
			/// returns: (null,0,765,null)
			/// </summary>
			/// <param name="value"></param>
			/// <returns></returns>
			private ComparableObjectArray CreateKey(object[] value)
			{
				var key = new object[value.Length];
				foreach (var indexedColPosition in _indexedColPositions)
				{
					key[indexedColPosition] = value[indexedColPosition];
				}
				return new ComparableObjectArray(key);
			}

			/// <summary>
			/// Inserts a row into the Index
			/// </summary>
			/// <param name="value"></param>
			internal void InsertValue(ComparableObjectArray value)
			{
				var key = CreateKey(value.Array);
				GetOrCreateBucket(key).AddRow(value);
			}


			private RowBucket GetOrCreateBucket(ComparableObjectArray key)
			{
				if (!_rowsByKey.TryGetValue(key, out RowBucket bucket))
				{
					bucket = new RowBucket();
					_rowsByKey[key] = bucket;
				}

				return bucket;
			}

			internal IEnumerable<ComparableObjectArray> TakeRowsForKey(ComparableObjectArray key)
			{
				return _rowsByKey.Remove(key, out RowBucket bucket) ? bucket.SnapshotRows() : null;
			}

			/// <summary>
			/// Removes a single value / row from the Index.
			/// </summary>
			/// <param name="value"></param>
			internal void RemoveValue(ComparableObjectArray value)
			{
				var key = CreateKey(value.Array);
				if (!_rowsByKey.TryGetValue(key, out RowBucket bucket))
				{
					return;
				}

				bucket.RemoveRow(value);
				if (bucket.IsEmpty)
				{
					_rowsByKey.Remove(key);
				}
			}
		}

		#endregion

		#region private

		private int _countColumns;

		private readonly List<Index> _indexes = new List<Index>();

		/// <summary>
		/// In the original key pattern, a null value leaves that column unfiltered.
		/// e.g.: keys = {null,234,null,"jhs"} -> returns new int[] {1,3}
		/// e.g.: keys = {234,"jhs",null,null} -> returns new int[] {0,1}
		/// </summary>
		/// <param name="keys"></param>
		/// <returns></returns>
		private int[] GetKeyIndexes(object[] keys)
		{
			List<int> keyIndexes = new List<int>();
			for (int i = 0; i < keys.Length; i++)
			{
				if ( keys[i] != null)
					keyIndexes.Add(i);
			}
			return keyIndexes.ToArray();
		}

		private Index FindIndex(int[] keyIndexes)
		{
			return _indexes.FirstOrDefault(indx => indx.IsEqual(keyIndexes));
		}

		#endregion

		#region protected

		/// <summary>
		/// 
		/// </summary>
		/// <param name="countColumns">
		/// count of items in a row / count of columns
		/// </param>
		protected void Init(int countColumns)
		{
			_countColumns = countColumns;
		}

		protected void InsertValue(object[] value)
		{
			if (!_indexes.Any())
				EnsureIndex(GetKeyIndexes(value));

			var val = new ComparableObjectArray(value);

			foreach (var index in _indexes)
			{
				index.InsertValue(val);
			}			
		}

		protected void RemoveValue(object[] value)
		{
			var val = new ComparableObjectArray(value);

			foreach (var index in _indexes)
			{
				index.RemoveValue(val);
			}
		}

		protected void RemoveAllBy(object[] keys)
		{
			Index index = EnsureIndex(GetKeyIndexes(keys));
			RemoveMatchingRows(index, new ComparableObjectArray(keys));
		}

		internal void RemoveAllByColumns(params (int position, object value)[] columnFilters)
		{
			(Index index, ComparableObjectArray key) = ResolveIndexAndKey(columnFilters);
			RemoveMatchingRows(index, key);
		}

		private void RemoveMatchingRows(Index matchingIndex, ComparableObjectArray key)
		{
			IEnumerable<ComparableObjectArray> rows = matchingIndex.TakeRowsForKey(key);
			if (rows is null)
			{
				return;
			}

			foreach (Index index in _indexes)
			{
				if (index == matchingIndex)
				{
					continue;
				}

				foreach (ComparableObjectArray row in rows)
				{
					index.RemoveValue(row);
				}
			}
		}

		protected IEnumerable<object[]> GetAllRows()
		{
			var firstIndex = _indexes.FirstOrDefault();
			if (firstIndex == null)
				return new List<object[]>();
			return firstIndex.GetAllValues().Select(val => val.Array);
		}

		protected IEnumerable<object[]> Find(object[] keys)
		{
			Index index = EnsureIndex(GetKeyIndexes(keys));
			return FindMatchingRows(index, new ComparableObjectArray(keys));
		}

		internal IEnumerable<object[]> FindByColumns(params (int position, object value)[] columnFilters)
		{
			(Index index, ComparableObjectArray key) = ResolveIndexAndKey(columnFilters);
			return FindMatchingRows(index, key);
		}

		private static IEnumerable<object[]> FindMatchingRows(Index index, ComparableObjectArray key)
		{
			IEnumerable<ComparableObjectArray> rows = index.GetValuesOfKey(key) ?? Array.Empty<ComparableObjectArray>();
			return rows.Select(row => row.Array);
		}

		private (Index index, ComparableObjectArray key) ResolveIndexAndKey(
			(int position, object value)[] columnFilters)
		{
			var columnPositions = new int[columnFilters.Length];
			var keyValues = new object[_countColumns];
			for (int i = 0; i < columnFilters.Length; i++)
			{
				(int position, object value) = columnFilters[i];
				columnPositions[i] = position;
				keyValues[position] = value;
			}

			return (EnsureIndex(columnPositions), new ComparableObjectArray(keyValues));
		}

		/// <summary>
		///  ensures that there is an index for the given combined column key
		/// </summary>
		/// <param name="columnsNumbers"></param>
		/// <returns></returns>
		protected Index EnsureIndex(params int[] columnsNumbers)
		{
			int[] orderedColumns = columnsNumbers.OrderBy(column => column).ToArray();
			Index index = FindIndex(orderedColumns);
			if (index is not null)
			{
				return index;
			}

			if (orderedColumns.Any(column => column >= _countColumns))
			{
				throw new ApplicationException("0 <= column number < _countColumns " + _countColumns);
			}

			index = new Index(orderedColumns);
			_indexes.Add(index);
			IndexExistingRows(index);
			return index;
		}

		private void IndexExistingRows(Index newIndex)
		{
			if (_indexes.Count > 1)
			{
				foreach (ComparableObjectArray row in _indexes[0].GetAllValues())
				{
					newIndex.InsertValue(row);
				}
			}
		}

		#endregion
	}

}
using System;
using System.Collections.Generic;
using System.Linq;
// ReSharper disable UnusedMember.Global

namespace TUtils.Common.Extensions
{
	public static class EnumerableExtension
	{
		public static bool IsNotNullOrEmpty<T>(this IEnumerable<T> @this)
		{
			return @this != null && @this.Any();
		}

		public static T[] Append<T>(this T[] array, params T[] newObj)
		{
			int len = array.Length;
			T[] newArray = new T[len + newObj.Length];
			Array.Copy(array, newArray, len);

			for (int i = 0; i < newObj.Length; i++)
				newArray[len + i] = newObj[i];

			return newArray;
		}

		public static void ForEach<T>(this IEnumerable<T> @this, Action<T> bodyAction)
		{
			foreach (var item in @this)
				bodyAction(item);
		}

		/// <summary>
		/// Compares two enumerables, which contains comparable items.
		/// Returns the intersection and also the single items of the first and the second
		/// list.
		/// </summary>
		/// <typeparam name="T"> 
		/// must realize interface IComparable !
		/// </typeparam>
		/// <param name="firstList"></param>
		/// <param name="secondList"></param>
		/// <param name="singlesInFirstList"></param>
		/// <param name="singlesInSecondList"></param>
		/// <returns></returns>
		public static IEnumerable<T> Intersect2<T>(
			this IEnumerable<T> firstList, 
			IEnumerable<T> secondList,
			out IEnumerable<T> singlesInFirstList, 
			out IEnumerable<T> singlesInSecondList)
			where T: IComparable
		{
			var sortedFirst = firstList.OrderBy(item => item).ToList();
			var sortedSecond = secondList.OrderBy(item => item).ToList();
			var firstOnly = new List<T>();
			var secondOnly = new List<T>();
			var intersection = new List<T>();
			singlesInFirstList = firstOnly;
			singlesInSecondList = secondOnly;

			int firstIndex = 0;
			int secondIndex = 0;
			while (firstIndex < sortedFirst.Count && secondIndex < sortedSecond.Count)
			{
				T firstItem = sortedFirst[firstIndex];
				T secondItem = sortedSecond[secondIndex];
				int comparison = firstItem.CompareTo(secondItem);
				switch (comparison)
				{
					case < 0:
						firstOnly.Add(firstItem);
						firstIndex++;
						break;
					case > 0:
						secondOnly.Add(secondItem);
						secondIndex++;
						break;
					default:
						intersection.Add(firstItem);
						firstIndex++;
						secondIndex++;
						break;
				}
			}

			firstOnly.AddRange(sortedFirst.Skip(firstIndex));
			secondOnly.AddRange(sortedSecond.Skip(secondIndex));
			return intersection;
		}

	}
}

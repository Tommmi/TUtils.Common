using System;
using System.Collections.Generic;
#pragma warning disable IDE0130

namespace TUtils.Common
{
	public class Debouncer : IDebouncer
	{
		private readonly int _debounceTimeMs;
		private readonly object _sync = new();
		private readonly Dictionary<object, DateTime> _acceptAfterByChannel = new();

		public Debouncer(int debounceTimeMs)
		{
			_debounceTimeMs = debounceTimeMs;
		}

		bool IDebouncer.ShouldIgnore(object inputChannel)
		{
			if (inputChannel is null)
			{
				throw new ArgumentException("761gdqk32r9rgh");
			}

			lock (_sync)
			{
				DateTime now = DateTime.Now;
				bool isDebouncing = _acceptAfterByChannel.TryGetValue(inputChannel, out DateTime acceptAfter)
					&& now < acceptAfter;
				if (isDebouncing)
				{
					return true;
				}

				_acceptAfterByChannel[inputChannel] = now.AddMilliseconds(_debounceTimeMs);
				return false;
			}
		}
	}
}
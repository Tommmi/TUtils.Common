using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TUtils.Common.Async;

namespace TUtils.Common.Test
{
	[TestClass]
	public class TSemaphoreTest
	{
		[TestMethod]
		public async Task TestSemaphore()
		{
			List<Task> tasks = new();
			for(int i=0; i<10; i++)
			{
				tasks.Add(DoOneTask(firstStep: true));
			}
			await Task.WhenAll(tasks);
			Assert.AreEqual(20,_cnt);
		}

		private TSemaphore _sync = new(reentranceable:true);
		private int _cnt = 0;
		private async Task DoOneTask(bool firstStep)
		{
			try
			{
				await _sync.DoSynchronized(async () =>
				{
					int oldCnt = _cnt;
					await Task.Delay(200);
					Assert.AreEqual(oldCnt, _cnt);
					_cnt++;
					if(firstStep)
					{
						await DoOneTask(firstStep: false);
					}
				});
			}
			catch (Exception ex)
			{
				int a = 0;
			}
		}
	}
}

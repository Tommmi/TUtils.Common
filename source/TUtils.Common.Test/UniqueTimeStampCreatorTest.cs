using System;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TUtils.Common.Common;

namespace TUtils.Common.Test;

[TestClass]
public class UniqueTimeStampCreatorTest
{
	[TestMethod]
	public void CreateIncrementsThePreviousTimestampWhenTheClockIsBehind()
	{
		IUniqueTimeStampCreator creator = new UniqueTimeStampCreator();
		long previousTimestamp = DateTime.MaxValue.Ticks - 2;
		FieldInfo lastTimestampField = typeof(UniqueTimeStampCreator)
			.GetField("_lastTimeStamp", BindingFlags.Instance | BindingFlags.NonPublic);
		lastTimestampField.SetValue(creator, previousTimestamp);

		Assert.AreEqual(previousTimestamp + 1, creator.Create());
		Assert.AreEqual(previousTimestamp + 2, creator.Create());
	}
}

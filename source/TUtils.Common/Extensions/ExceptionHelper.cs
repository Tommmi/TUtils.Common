using System;
using System.Reflection;
using System.Text;

namespace TUtils.Common.Extensions
{
	[AttributeUsage(AttributeTargets.Property)]
	public class LoggingAdditionalInfoAttribute : Attribute
	{
	}

	/// <summary>
	/// Formats exception details and searches inner exception chains.
	/// </summary>
	public static class ExceptionHelper
	{
		/// <summary>
		/// Formats the exception and its inner exceptions for a log entry.
		/// For each exception, includes the first readable property marked with LoggingAdditionalInfoAttribute.
		/// </summary>
		/// <param name="e">The exception to format, or null to write only the error header.</param>
		public static string DumpException(this Exception e)
		{
			var text = new StringBuilder("ERROR: \n");
			AppendException(text, e);
			return text.ToString();
		}

		private static void AppendException(StringBuilder text, Exception exception)
		{
			if (exception is null)
			{
				return;
			}

			text.AppendFormat("Exception {0} was thrown\n", exception.GetType().FullName);
			text.AppendFormat("Message: {0}\n", exception.Message);
			text.AppendFormat("Stack: {0}\n", exception.StackTrace);
			AppendAdditionalInfo(text, exception);
			text.Append("...............................................\n");

			AppendException(text, exception.InnerException);
			if (exception is AggregateException aggregateException)
			{
				foreach (Exception innerException in aggregateException.InnerExceptions)
				{
					AppendException(text, innerException);
				}
			}
		}

		private static void AppendAdditionalInfo(StringBuilder text, Exception exception)
		{
			foreach (PropertyInfo property in exception.GetType().GetProperties())
			{
				if (property.GetCustomAttribute<LoggingAdditionalInfoAttribute>() is null)
				{
					continue;
				}

				try
				{
					object value = property.GetValue(exception, index: null);
					text.AppendFormat("{0}={1}\n", property.Name, value?.ToString() ?? "null");
					return;
				}
				catch
				{
					text.Append("..\n");
				}
			}
		}

		/// <summary>
		/// Returns the first exception of the exact type in the inner exception chain, or null.
		/// </summary>
		/// <param name="ex">The first exception to check.</param>
		/// <param name="innerExceptionType">The exact type to find.</param>
		// ReSharper disable once MemberCanBePrivate.Global
		public static Exception FindInnerException(this Exception ex, Type innerExceptionType)
		{
			if (ex.GetType() == innerExceptionType)
			{
				return ex;
			}

			Exception innerException = ex.InnerException;
			return innerException is null ? null : FindInnerException(innerException, innerExceptionType);
		}
	}
}

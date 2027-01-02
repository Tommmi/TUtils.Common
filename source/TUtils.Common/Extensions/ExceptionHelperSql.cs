using System;
using System.Data.SqlClient;

namespace TUtils.Common.Extensions
{
	public static class ExceptionHelperSql
	{
		private const int DuplicateIndexKeyErrorNumber = 2601;

		/// <summary>
		/// Returns true when the first SQL exception in the chain reports a duplicate unique index key.
		/// </summary>
		// ReSharper disable once UnusedMember.Global
		public static bool HasSqlException_UniqueKeyViolation(Exception ex)
		{
			var sqlException = (SqlException)ex.FindInnerException(typeof(SqlException));
			return sqlException?.Number == DuplicateIndexKeyErrorNumber;
		}
	}
}
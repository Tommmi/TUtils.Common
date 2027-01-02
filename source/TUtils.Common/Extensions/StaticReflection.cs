using System;
using System.Linq.Expressions;
// ReSharper disable UnusedMember.Global
// ReSharper disable MemberCanBePrivate.Global

namespace TUtils.Common.Extensions
{
	public static class StaticReflection
	{
		public static string GetMemberName<T, TMemberType>(
			// ReSharper disable once UnusedParameter.Global
			this T instance,
			Expression<Func<T, TMemberType>> expression)
		{
			return GetMemberName(expression);
		}

		public static string GetMemberName<T, TMemberType>(
			Expression<Func<T, TMemberType>> expression)
		{
			return GetMemberName((Expression)expression);
		}

		public static string GetMemberName<T>(
			// ReSharper disable once UnusedParameter.Global
			this T instance,
			Expression<Action<T>> expression)
		{
			return GetMemberName(expression);
		}

		public static string GetMemberName<T>(
			Expression<Action<T>> expression)
		{
			return GetMemberName((Expression)expression);
		}

		public static string GetMemberName<T>(this Expression<Func<T>> staticMember)
		{
			return GetMemberName((Expression)staticMember);
		}

		private static string GetMemberName(Expression expression)
		{
			return expression switch
			{
				null => throw new ArgumentException("The expression cannot be null."),
				MemberExpression member => member.Member.Name,
				MethodCallExpression call => call.Method.Name,
				UnaryExpression unary => GetConvertedMemberName(unary),
				LambdaExpression lambda => GetMemberName(lambda.Body),
				_ => throw new ArgumentException("Invalid expression")
			};
		}

		private static string GetConvertedMemberName(UnaryExpression unaryExpression)
		{
			Expression operand = unaryExpression.Operand;
			if (operand is MethodCallExpression call)
			{
				return call.Method.Name;
			}

			return ((MemberExpression)operand).Member.Name;
		}
	}
}

using System;
using System.Linq;
using TUtils.Common.Common;

// ReSharper disable MemberCanBePrivate.Global

namespace TUtils.Common.Extensions
{
	public static class ObjectExtension
	{
		/// <summary>
		/// Tries to convert a value, including enums, booleans, and ASCII text or bytes.
		/// </summary>
		/// <param name="sourceValue">The value to convert.</param>
		/// <param name="destinationValue">The converted value, or defaultValue when no value is produced.</param>
		/// <param name="defaultValue">The fallback value.</param>
		public static bool TryConvertToType<TType>(this object sourceValue, out TType destinationValue, TType defaultValue)
		{
			return TryConvertToType(sourceValue, out destinationValue, defaultValue, @throw: true);
		}

		/// <summary>
		/// Tries to convert a value while allowing unsupported enum backing types to return false.
		/// </summary>
		/// <param name="sourceValue">The value to convert.</param>
		/// <param name="destinationValue">The converted value, or defaultValue when no value is produced.</param>
		/// <param name="defaultValue">The fallback value.</param>
		/// <param name="throw">Whether to throw for an unsupported enum backing type.</param>
		public static bool TryConvertToType<TType>(
			this object sourceValue,
			out TType destinationValue,
			TType defaultValue,
			bool @throw)
		{
			destinationValue = defaultValue;
			if (sourceValue is null)
			{
				return false;
			}

			Type destinationType = typeof(TType);
			Type sourceType = sourceValue.GetType();
			if (destinationType == sourceType)
			{
				destinationValue = (TType)sourceValue;
				return true;
			}

			if (destinationType.IsEnum)
			{
				return TryConvertToEnum(sourceValue, ref destinationValue, throwOnUnsupportedType: @throw);
			}

			if (sourceType.IsEnum)
			{
				ulong numericValue = Convert.ToUInt64(sourceValue);
				return TryConvertToType(numericValue, out destinationValue, defaultValue, @throw);
			}

			if (destinationType == typeof(bool))
			{
				return TryConvertToBoolean(sourceValue, ref destinationValue);
			}

			if (destinationType == typeof(byte[]) && sourceValue is string asciiText)
			{
				return TryAssignAsciiValue(asciiText.FromAsciiStringToByteArray(), ref destinationValue);
			}

			if (destinationType == typeof(string) && sourceValue is byte[] asciiBytes)
			{
				return TryAssignAsciiValue(asciiBytes.ToStringAscii(), ref destinationValue);
			}

			return TryChangeType(sourceValue, ref destinationValue);
		}

		private static bool TryAssignAsciiValue<TType>(object asciiValue, ref TType destinationValue)
		{
			if (asciiValue is null)
			{
				return false;
			}

			destinationValue = (TType)asciiValue;
			return true;
		}

		private static bool TryConvertToEnum<TEnum>(
			object sourceValue,
			ref TEnum destinationValue,
			bool throwOnUnsupportedType)
		{
			Type enumType = typeof(TEnum);
			Type underlyingType = Enum.GetUnderlyingType(enumType);
			TypeCode backingType = Type.GetTypeCode(underlyingType);
			bool isSupportedBackingType = backingType is TypeCode.Int32
				or TypeCode.UInt32
				or TypeCode.Int64
				or TypeCode.UInt64
				or TypeCode.UInt16
				or TypeCode.Byte;
			if (!isSupportedBackingType)
			{
				if (throwOnUnsupportedType)
				{
					throw new NotImplementedException("2736zdshst15 " + underlyingType.FullName);
				}

				return false;
			}

			bool isFlagsEnum = enumType.IsDefined(typeof(FlagsAttribute), inherit: false);
			if (sourceValue is string enumText && !isFlagsEnum)
			{
				return TryParseEnumName(enumText, ref destinationValue);
			}

			if (!TryReadEnumNumber<TEnum>(sourceValue, isFlagsEnum, out ulong numericValue))
			{
				return false;
			}

			destinationValue = ConvertEnumNumber<TEnum>(numericValue, backingType);
			return true;
		}

		private static bool TryParseEnumName<TEnum>(string enumText, ref TEnum destinationValue)
		{
			try
			{
				destinationValue = (TEnum)Enum.Parse(typeof(TEnum), enumText, ignoreCase: true);
				return true;
			}
			catch
			{
				return false;
			}
		}

		private static bool TryReadEnumNumber<TEnum>(object sourceValue, bool isFlagsEnum, out ulong numericValue)
		{
			if (sourceValue is string flagsText)
			{
				return TryParseFlags<TEnum>(flagsText, out numericValue);
			}

			try
			{
				numericValue = Convert.ToUInt64(sourceValue);
				return isFlagsEnum || HasDeclaredEnumValue<TEnum>(numericValue);
			}
			catch
			{
				numericValue = default;
				return false;
			}
		}

		private static bool TryParseFlags<TEnum>(string flagsText, out ulong flags)
		{
			string compactFlagsText = StringExtension.Remove(flagsText, ignoreCase: true, " ", "\t");
			string[] flagNames = compactFlagsText.Split('|', StringSplitOptions.RemoveEmptyEntries);

			flags = 0;
			foreach (string flagName in flagNames)
			{
				try
				{
					object flag = Enum.Parse(typeof(TEnum), flagName, ignoreCase: true);
					flags |= Convert.ToUInt64(flag);
				}
				catch
				{
					return false;
				}
			}

			return true;
		}

		private static bool HasDeclaredEnumValue<TEnum>(ulong numericValue)
		{
			Type enumType = typeof(TEnum);
			var parsedValue = (TEnum)Enum.Parse(enumType, numericValue.ToString(), ignoreCase: true);
			var declaredValues = enumType.GetFields()
				.Where(field => field.FieldType == enumType)
				.Select(field => (TEnum)Enum.Parse(enumType, field.Name, ignoreCase: true))
				.ToArray();
			return declaredValues.Any(value => value.Equals(parsedValue));
		}

		private static TEnum ConvertEnumNumber<TEnum>(ulong numericValue, TypeCode backingType)
		{
			return backingType switch
			{
				TypeCode.Int32 => (TEnum)(object)Convert.ToInt32(numericValue),
				TypeCode.UInt32 => (TEnum)(object)Convert.ToUInt32(numericValue),
				TypeCode.Int64 => (TEnum)(object)Convert.ToInt64(numericValue),
				TypeCode.UInt64 => (TEnum)(object)numericValue,
				TypeCode.UInt16 => (TEnum)(object)Convert.ToUInt16(numericValue),
				TypeCode.Byte => (TEnum)(object)Convert.ToByte(numericValue),
				_ => throw new NotImplementedException("76172e4hghhsfd3r " + backingType)
			};
		}

		private static bool TryConvertToBoolean<TType>(object sourceValue, ref TType destinationValue)
		{
			if (sourceValue is string booleanText)
			{
				switch (booleanText.ToLower())
				{
					case "true":
						destinationValue = (TType)(object)true;
						return true;
					case "false":
						destinationValue = (TType)(object)false;
						return true;
					default:
						return false;
				}
			}

			if (sourceValue is not IConvertible)
			{
				// The legacy Boolean conversion reports success with the caller's fallback.
				return true;
			}

			return TryConvertNumberToBoolean(sourceValue, ref destinationValue);
		}

		private static bool TryConvertNumberToBoolean<TType>(object sourceValue, ref TType destinationValue)
		{
			try
			{
				short numericValue = Convert.ToInt16(sourceValue);
				if (numericValue is not (0 or 1))
				{
					return false;
				}

				destinationValue = (TType)(object)(numericValue == 1);
				return true;
			}
			catch
			{
				return false;
			}
		}

		private static bool TryChangeType<TType>(object sourceValue, ref TType destinationValue)
		{
			if (sourceValue is not IConvertible)
			{
				return false;
			}

			try
			{
				destinationValue = (TType)Convert.ChangeType(sourceValue, typeof(TType), provider: null);
				return true;
			}
			catch
			{
				return false;
			}
		}

		public static string SerializeByTUtils(this object value) => TSerializer.Serialize(value);
	}
}

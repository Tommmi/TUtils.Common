using System;
using System.IO;
using System.Security.Cryptography;
using TUtils.Common.Extensions;
using TUtils.Common.Security.Symmetric.Common;

namespace TUtils.Common.Security.Symmetric.AesCryptoServiceProvider
{
	public class SymmetricCrypt : ISymmetricCrypt
	{
		private const int BlockSizeInBits = 128;
		private const int KeySizeInBits = 256;
		private readonly Guid _publicId;
		private readonly SymmetricSecret _secret;
		private Aes _cipher;

		public SymmetricCrypt(SymmetricSecret secret)
		{
			_publicId = Guid.NewGuid();
			_cipher = CreateCipher();
			if (secret is null)
			{
				_cipher.GenerateKey();
				_secret = new SymmetricSecret(_cipher.Key);
			}
			else
			{
				_secret = secret;
				_cipher.Key = _secret.Key;
			}
		}

		public SymmetricCrypt() : this(secret: null)
		{
		}

		private static Aes CreateCipher()
		{
			var cipher = Aes.Create();
			cipher.BlockSize = BlockSizeInBits;
			cipher.KeySize = KeySizeInBits;
			cipher.Padding = PaddingMode.PKCS7;
			cipher.Mode = CipherMode.CBC;
			cipher.GenerateIV();
			return cipher;
		}

		void IDisposable.Dispose()
		{
			_cipher?.Dispose();
			_cipher = null;
		}

		Guid ISymmetricCrypt.PublicId => _publicId;

		ISymmetricSecret ISymmetricCrypt.Secret => _secret;

		EncryptedData ISymmetricCrypt.Encrypt(PlainData plainData)
		{
			byte[] plaintext = plainData.Data;
			_cipher.GenerateIV();
			using var encryptor = _cipher.CreateEncryptor(_secret.Key, _cipher.IV);
			using var ciphertext = new MemoryStream();
			using var encryptingStream = new CryptoStream(ciphertext, encryptor, CryptoStreamMode.Write);
			encryptingStream.Write(plaintext, 0, plaintext.Length);
			encryptingStream.FlushFinalBlock();
			return new EncryptedData(ciphertext.ToArray(), _cipher.IV);
		}

		EncryptedText ISymmetricCrypt.Encrypt(PlainText plainText)
		{
			EncryptedData encryptedData = ((ISymmetricCrypt)this).Encrypt(new PlainData(plainText.AsUTF8EncodedByteArray()));
			return new EncryptedText(encryptedData.Data, encryptedData.IV);
		}

		PlainText ISymmetricCrypt.Decrypt(EncryptedText encryptedText)
		{
			var encryptedData = new EncryptedData(encryptedText.Data, encryptedText.IV);
			PlainData plaintext = ((ISymmetricCrypt)this).Decrypt(encryptedData);
			return new PlainText(plaintext.Data.ToStringFromUTF8CodedByteArray());
		}

		PlainData ISymmetricCrypt.Decrypt(EncryptedData encryptedData)
		{
			using var decryptor = _cipher.CreateDecryptor(_secret.Key, encryptedData.IV);
			using var ciphertext = new MemoryStream(encryptedData.Data);
			using var decryptingStream = new CryptoStream(ciphertext, decryptor, CryptoStreamMode.Read);
			using var plaintext = new MemoryStream();
			decryptingStream.CopyTo(plaintext);
			return new PlainData(plaintext.ToArray());
		}
	}
}
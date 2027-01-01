using System;
using System.Security.Cryptography;
using TUtils.Common.Security.Symmetric.Common;

namespace TUtils.Common.Security.Symmetric.AesGcmCryptoServiceProvider;

public sealed class AesGcmCryptProvider : ISymmetricCryptProvider
{
    public ISymmetricCrypt Create()
    {
        return new AesGcmCrypt(RandomNumberGenerator.GetBytes(AesGcmCrypt.KeySizeInBytes));
    }

    public ISymmetricCrypt Create(ISymmetricSecret secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (secret is not SymmetricSecret { Key.Length: AesGcmCrypt.KeySizeInBytes } sharedSecret)
            throw new ArgumentException("AES-256-GCM requires a SymmetricSecret with a 32-byte key.", nameof(secret));

        return new AesGcmCrypt((byte[])sharedSecret.Key.Clone());
    }
}

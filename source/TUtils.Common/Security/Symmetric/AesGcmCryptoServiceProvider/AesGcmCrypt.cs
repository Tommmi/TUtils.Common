using System;
using System.Security.Cryptography;
using System.Text;
using TUtils.Common.Security.Symmetric.Common;

namespace TUtils.Common.Security.Symmetric.AesGcmCryptoServiceProvider;

internal sealed class AesGcmCrypt : ISymmetricCrypt
{
    internal const int KeySizeInBytes = 32;
    private const int NonceSizeInBytes = 12;
    private const int TagSizeInBytes = 16;

    private readonly AesGcm _cipher;
    private byte[] _key;

    internal AesGcmCrypt(byte[] ownedKey)
    {
        try
        {
            _cipher = new AesGcm(ownedKey, TagSizeInBytes);
            _key = ownedKey;
        }
        catch
        {
            CryptographicOperations.ZeroMemory(ownedKey);
            throw;
        }
    }

    public Guid PublicId { get; } = Guid.NewGuid();

    public ISymmetricSecret Secret
    {
        get
        {
            ObjectDisposedException.ThrowIf(_key is null, this);
            return new SymmetricSecret((byte[])_key.Clone());
        }
    }

    public EncryptedData Encrypt(PlainData plainData)
    {
        ArgumentNullException.ThrowIfNull(plainData);
        ArgumentNullException.ThrowIfNull(plainData.Data);
        return Encrypt(plainData.Data);
    }

    public EncryptedText Encrypt(PlainText plainText)
    {
        ArgumentNullException.ThrowIfNull(plainText);
        var encrypted = Encrypt(Encoding.UTF8.GetBytes(plainText.Text));
        return new EncryptedText(encrypted.Data, encrypted.IV);
    }

    public PlainData Decrypt(EncryptedData encryptedData)
    {
        ArgumentNullException.ThrowIfNull(encryptedData);
        return new PlainData(Decrypt(encryptedData.Data, encryptedData.IV));
    }

    public PlainText Decrypt(EncryptedText encryptedText)
    {
        ArgumentNullException.ThrowIfNull(encryptedText);
        return new PlainText(Encoding.UTF8.GetString(Decrypt(encryptedText.Data, encryptedText.IV)));
    }

    public void Dispose()
    {
        if (_key is null)
            return;

        CryptographicOperations.ZeroMemory(_key);
        _key = null;
        _cipher.Dispose();
    }

    private EncryptedData Encrypt(ReadOnlySpan<byte> plaintext)
    {
        ObjectDisposedException.ThrowIf(_key is null, this);
        var nonce = RandomNumberGenerator.GetBytes(NonceSizeInBytes);
        // Keep the tag with the ciphertext so both survive transport in the existing DTOs.
        var data = new byte[checked(plaintext.Length + TagSizeInBytes)];
        _cipher.Encrypt(nonce, plaintext, data.AsSpan(0, plaintext.Length), data.AsSpan(plaintext.Length));
        return new EncryptedData(data, nonce);
    }

    private byte[] Decrypt(byte[] data, byte[] nonce)
    {
        ObjectDisposedException.ThrowIf(_key is null, this);
        if (nonce is not { Length: NonceSizeInBytes } || data is null || data.Length < TagSizeInBytes)
            throw new CryptographicException("Invalid AES-GCM payload.");

        var ciphertextLength = data.Length - TagSizeInBytes;
        var plaintext = new byte[ciphertextLength];
        _cipher.Decrypt(nonce, data.AsSpan(0, ciphertextLength), data.AsSpan(ciphertextLength), plaintext);
        return plaintext;
    }
}

using System;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TUtils.Common.Security.Symmetric;
using TUtils.Common.Security.Symmetric.AesCryptoServiceProvider;
using TUtils.Common.Security.Symmetric.AesGcmCryptoServiceProvider;
using TUtils.Common.Security.Symmetric.Common;

namespace TUtils.Common.Test.Cert;

[TestClass]
public class AesGcmCryptTest
{
    private static readonly AesGcmCryptProvider Provider = new();

    [TestMethod]
    public void TextRoundTripsOverTransportWithTheSharedKey()
    {
        const string message = "Gr\u00fc\u00dfe \u03bb";
        string transport;
        ISymmetricSecret secret;
        using (var sender = Provider.Create())
        {
            transport = JsonSerializer.Serialize(sender.Encrypt(new PlainText(message)));
            secret = sender.Secret;
        }

        using var receiver = Provider.Create(secret);
        var packet = JsonSerializer.Deserialize<EncryptedText>(transport);

        Assert.AreEqual(message, receiver.Decrypt(packet).Text);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BinaryDataRoundTripsWithDifferentNonces(bool empty)
    {
        byte[] message = empty ? [] : [0, 1, 128, 255];
        using var sender = Provider.Create();
        using var receiver = Provider.Create(sender.Secret);
        var first = sender.Encrypt(new PlainData(message));
        var second = sender.Encrypt(new PlainData(message));

        CollectionAssert.AreEqual(message, receiver.Decrypt(first).Data);
        CollectionAssert.AreEqual(message, receiver.Decrypt(second).Data);
        Assert.IsFalse(first.IV.AsSpan().SequenceEqual(second.IV));
    }

    [TestMethod]
    [DataRow("nonce")]
    [DataRow("ciphertext")]
    [DataRow("tag")]
    public void RejectsTamperedPackets(string part)
    {
        using var sender = Provider.Create();
        using var receiver = Provider.Create(sender.Secret);
        var packet = sender.Encrypt(new PlainData([1, 2, 3]));
        switch (part)
        {
            case "nonce":
                packet.IV[0] ^= 1;
                break;
            case "ciphertext":
                packet.Data[0] ^= 1;
                break;
            case "tag":
                packet.Data[^1] ^= 1;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(part));
        }

        Assert.ThrowsExactly<AuthenticationTagMismatchException>(() => receiver.Decrypt(packet));
    }

    [TestMethod]
    public void RejectsPacketsFromAnOtherKey()
    {
        using var sender = Provider.Create();
        using var receiver = Provider.Create();
        var packet = sender.Encrypt(new PlainText("test"));

        Assert.ThrowsExactly<AuthenticationTagMismatchException>(() => receiver.Decrypt(packet));
    }

    [TestMethod]
    public void DoesNotFallBackToCbc()
    {
        ISymmetricCryptProvider legacyProvider = new SymmetricCryptProvider();
        using var legacy = legacyProvider.Create();
        using var receiver = Provider.Create(legacy.Secret);
        var packet = legacy.Encrypt(new PlainData([1, 2, 3]));

        Assert.ThrowsExactly<CryptographicException>(() => receiver.Decrypt(packet));
    }
}

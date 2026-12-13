using System.Security.Cryptography;
using System.Text;
using Archeion.Domain.ValueObjects;
using Archeion.Security;
using Xunit;

namespace Archeion.SecurityTests;

public class SecurityTests
{
    private readonly AesGcmEncryptionService _encryptionService = new();
    private readonly Pbkdf2KeyDerivationService _kdfService = new();

    [Fact]
    public void Encrypt_Decrypt_RoundTrip_Succeeds()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var plaintext = Encoding.UTF8.GetBytes("Archeion Test Personal Android Backup Payload");
        var aad = Encoding.UTF8.GetBytes("Repo-12345");

        var encrypted = _encryptionService.Encrypt(plaintext, key, aad);
        Assert.NotNull(encrypted);
        Assert.True(encrypted.Length > plaintext.Length);

        var decrypted = _encryptionService.Decrypt(encrypted, key, aad);
        Assert.Equal(plaintext, decrypted);
    }

    [Fact]
    public void Decrypt_WithWrongKey_ThrowsCryptographicException()
    {
        var key1 = RandomNumberGenerator.GetBytes(32);
        var key2 = RandomNumberGenerator.GetBytes(32);
        var plaintext = Encoding.UTF8.GetBytes("Secret Data");

        var encrypted = _encryptionService.Encrypt(plaintext, key1);

        Assert.ThrowsAny<CryptographicException>(() => _encryptionService.Decrypt(encrypted, key2));
    }

    [Fact]
    public void Decrypt_WithTamperedCiphertext_ThrowsCryptographicException()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var plaintext = Encoding.UTF8.GetBytes("Important Database Payload");
        var encrypted = _encryptionService.Encrypt(plaintext, key);

        // Tamper with one byte in the ciphertext body
        encrypted[15] ^= 0xFF;

        Assert.ThrowsAny<CryptographicException>(() => _encryptionService.Decrypt(encrypted, key));
    }

    [Fact]
    public void Decrypt_WithMismatchedAssociatedData_ThrowsCryptographicException()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var plaintext = Encoding.UTF8.GetBytes("Sensitive photo chunk");
        var aad1 = Encoding.UTF8.GetBytes("Object-A");
        var aad2 = Encoding.UTF8.GetBytes("Object-B");

        var encrypted = _encryptionService.Encrypt(plaintext, key, aad1);

        Assert.ThrowsAny<CryptographicException>(() => _encryptionService.Decrypt(encrypted, key, aad2));
    }

    [Fact]
    public void KeyEnvelope_Password_And_RecoveryKey_RoundTrip_Succeeds()
    {
        var manager = new KeyEnvelopeManager(_encryptionService, _kdfService);
        const string password = "StrongMasterPassword2026!";

        var (envelope, masterKey, recoveryKey) = manager.CreateEnvelope(password);

        Assert.NotNull(envelope);
        Assert.Equal(32, masterKey.Length);
        Assert.NotNull(recoveryKey);

        // 1. Unlock with password
        var unlockedWithPassword = manager.UnlockWithPassword(envelope, password);
        Assert.Equal(masterKey, unlockedWithPassword);

        // 2. Unlock with recovery key
        var unlockedWithRecoveryKey = manager.UnlockWithRecoveryKey(envelope, recoveryKey);
        Assert.Equal(masterKey, unlockedWithRecoveryKey);

        // 3. Wrong password fails
        Assert.ThrowsAny<CryptographicException>(() => manager.UnlockWithPassword(envelope, "WrongPassword!"));

        // 4. Wrong recovery key fails
        var fakeRecoveryKey = RecoveryKey.Generate();
        Assert.ThrowsAny<CryptographicException>(() => manager.UnlockWithRecoveryKey(envelope, fakeRecoveryKey));
    }

    [Fact]
    public async Task Stream_Encrypt_Decrypt_RoundTrip_Succeeds()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var testData = RandomNumberGenerator.GetBytes(128 * 1024); // 128 KB
        using var inputStream = new MemoryStream(testData);
        using var encryptedStream = new MemoryStream();
        using var decryptedStream = new MemoryStream();

        await _encryptionService.EncryptStreamAsync(inputStream, encryptedStream, key);
        encryptedStream.Position = 0;

        await _encryptionService.DecryptStreamAsync(encryptedStream, decryptedStream, key);
        Assert.Equal(testData, decryptedStream.ToArray());
    }

    [Fact]
    public async Task ChunkedStream_MultiChunkNonAligned_And_Tamper_Truncation_Tests()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var aad = Encoding.UTF8.GetBytes("ChunkTestAAD");
        var testData = RandomNumberGenerator.GetBytes(300_013); // ~4.6 chunks of 64 KB

        using var inputStream = new MemoryStream(testData);
        using var encryptedStream = new MemoryStream();
        await _encryptionService.EncryptStreamAsync(inputStream, encryptedStream, key, aad);

        var cipherBytes = encryptedStream.ToArray();
        Assert.StartsWith("ARCHENC1", Encoding.ASCII.GetString(cipherBytes, 0, 8));

        // Happy path roundtrip
        using var decryptOut = new MemoryStream();
        await _encryptionService.DecryptStreamAsync(new MemoryStream(cipherBytes), decryptOut, key, aad);
        Assert.Equal(testData, decryptOut.ToArray());

        // Wrong AAD must fail
        await Assert.ThrowsAnyAsync<CryptographicException>(() =>
            _encryptionService.DecryptStreamAsync(new MemoryStream(cipherBytes), new MemoryStream(), key, Encoding.UTF8.GetBytes("WrongAAD")));

        // Tampered ciphertext byte must fail
        var tampered = (byte[])cipherBytes.Clone();
        tampered[^5] ^= 0xFF;
        await Assert.ThrowsAnyAsync<CryptographicException>(() =>
            _encryptionService.DecryptStreamAsync(new MemoryStream(tampered), new MemoryStream(), key, aad));

        // Truncated stream missing final chunk must throw InvalidDataException / CryptographicException / EndOfStreamException
        var truncated = cipherBytes.Take(cipherBytes.Length - 40).ToArray();
        await Assert.ThrowsAnyAsync<Exception>(() =>
            _encryptionService.DecryptStreamAsync(new MemoryStream(truncated), new MemoryStream(), key, aad));
    }
}

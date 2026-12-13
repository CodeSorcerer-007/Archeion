using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Archeion.Security;

public interface IEncryptionService
{
    byte[] Encrypt(byte[] plaintext, byte[] key, byte[]? associatedData = null);
    byte[] Decrypt(byte[] encryptedPayload, byte[] key, byte[]? associatedData = null);
    Task EncryptStreamAsync(Stream inputStream, Stream outputStream, byte[] key, byte[]? associatedData = null, CancellationToken cancellationToken = default);
    Task DecryptStreamAsync(Stream encryptedStream, Stream outputStream, byte[] key, byte[]? associatedData = null, CancellationToken cancellationToken = default);
}

public sealed class AesGcmEncryptionService : IEncryptionService
{
    public const int NonceSizeBytes = 12; // 96 bits standard GCM IV
    public const int TagSizeBytes = 16;   // 128 bits standard GCM tag
    public const int KeySizeBytes = 32;   // 256 bits AES key
    public const int DefaultStreamChunkSize = 65536; // 64 KB bounded streaming chunk
    private static readonly byte[] StreamMagic = "ARCHENC1"u8.ToArray(); // 8-byte chunked AEAD magic

    public byte[] Encrypt(byte[] plaintext, byte[] key, byte[]? associatedData = null)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        ValidateKey(key);

        var nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSizeBytes];

        using var aesGcm = new AesGcm(key, TagSizeBytes);
        aesGcm.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);

        // Format: [12 bytes Nonce] [N bytes Ciphertext] [16 bytes Tag]
        var result = new byte[NonceSizeBytes + ciphertext.Length + TagSizeBytes];
        Buffer.BlockCopy(nonce, 0, result, 0, NonceSizeBytes);
        Buffer.BlockCopy(ciphertext, 0, result, NonceSizeBytes, ciphertext.Length);
        Buffer.BlockCopy(tag, 0, result, NonceSizeBytes + ciphertext.Length, TagSizeBytes);

        return result;
    }

    public byte[] Decrypt(byte[] encryptedPayload, byte[] key, byte[]? associatedData = null)
    {
        ArgumentNullException.ThrowIfNull(encryptedPayload);
        ValidateKey(key);

        if (encryptedPayload.Length < NonceSizeBytes + TagSizeBytes)
        {
            throw new CryptographicException("Encrypted payload is too short to contain a valid nonce and authentication tag.");
        }

        var nonce = new byte[NonceSizeBytes];
        Buffer.BlockCopy(encryptedPayload, 0, nonce, 0, NonceSizeBytes);

        var ciphertextLength = encryptedPayload.Length - NonceSizeBytes - TagSizeBytes;
        var ciphertext = new byte[ciphertextLength];
        Buffer.BlockCopy(encryptedPayload, NonceSizeBytes, ciphertext, 0, ciphertextLength);

        var tag = new byte[TagSizeBytes];
        Buffer.BlockCopy(encryptedPayload, NonceSizeBytes + ciphertextLength, tag, 0, TagSizeBytes);

        var plaintext = new byte[ciphertextLength];
        using var aesGcm = new AesGcm(key, TagSizeBytes);
        aesGcm.Decrypt(nonce, ciphertext, tag, plaintext, associatedData);

        return plaintext;
    }

    public async Task EncryptStreamAsync(Stream inputStream, Stream outputStream, byte[] key, byte[]? associatedData = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputStream);
        ArgumentNullException.ThrowIfNull(outputStream);
        ValidateKey(key);

        // Write 12-byte chunked AEAD header: [8B "ARCHENC1"][4B chunkSize]
        var header = new byte[StreamMagic.Length + 4];
        StreamMagic.CopyTo(header, 0);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(StreamMagic.Length, 4), DefaultStreamChunkSize);
        await outputStream.WriteAsync(header, cancellationToken);

        var readBuffer = new byte[DefaultStreamChunkSize];
        var nextBuffer = new byte[DefaultStreamChunkSize];
        var nonce = new byte[NonceSizeBytes];
        var tag = new byte[TagSizeBytes];
        var lenPrefix = new byte[4];

        using var aesGcm = new AesGcm(key, TagSizeBytes);

        int currentCount = await ReadChunkFullAsync(inputStream, readBuffer, cancellationToken);
        long chunkIndex = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int nextCount = currentCount > 0 ? await ReadChunkFullAsync(inputStream, nextBuffer, cancellationToken) : 0;
            bool isFinal = nextCount == 0;

            RandomNumberGenerator.Fill(nonce);
            var chunkCiphertext = new byte[currentCount];
            var chunkAad = BuildChunkAad(associatedData, chunkIndex, isFinal);
            aesGcm.Encrypt(nonce, readBuffer.AsSpan(0, currentCount), chunkCiphertext, tag, chunkAad);

            BinaryPrimitives.WriteInt32BigEndian(lenPrefix, currentCount);
            await outputStream.WriteAsync(lenPrefix, cancellationToken);
            await outputStream.WriteAsync(nonce, cancellationToken);
            if (currentCount > 0)
            {
                await outputStream.WriteAsync(chunkCiphertext, cancellationToken);
            }
            await outputStream.WriteAsync(tag, cancellationToken);

            if (isFinal)
            {
                break;
            }

            (readBuffer, nextBuffer) = (nextBuffer, readBuffer);
            currentCount = nextCount;
            chunkIndex++;
        }

        Array.Clear(readBuffer);
        Array.Clear(nextBuffer);
    }

    public async Task DecryptStreamAsync(Stream encryptedStream, Stream outputStream, byte[] key, byte[]? associatedData = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(encryptedStream);
        ArgumentNullException.ThrowIfNull(outputStream);
        ValidateKey(key);

        // Peek first 12 bytes to detect chunked AEAD format vs legacy single-shot format
        var prefix = new byte[StreamMagic.Length + 4];
        int prefixRead = await ReadAtMostAsync(encryptedStream, prefix, cancellationToken);

        if (prefixRead == prefix.Length && prefix.AsSpan(0, StreamMagic.Length).SequenceEqual(StreamMagic))
        {
            int maxChunkSize = BinaryPrimitives.ReadInt32BigEndian(prefix.AsSpan(StreamMagic.Length, 4));
            if (maxChunkSize <= 0 || maxChunkSize > 16 * 1024 * 1024)
            {
                throw new CryptographicException($"Invalid encrypted stream chunk size: {maxChunkSize}.");
            }

            using var aesGcm = new AesGcm(key, TagSizeBytes);
            var lenBytes = new byte[4];
            var nonce = new byte[NonceSizeBytes];
            var tag = new byte[TagSizeBytes];
            long chunkIndex = 0;
            bool sawFinal = false;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int lr = await ReadAtMostAsync(encryptedStream, lenBytes, cancellationToken);
                if (lr == 0)
                {
                    if (!sawFinal)
                    {
                        throw new CryptographicException("Truncated encrypted stream: missing final chunk.");
                    }
                    break;
                }
                if (lr < 4)
                {
                    throw new CryptographicException("Corrupted encrypted stream chunk header.");
                }

                int chunkLen = BinaryPrimitives.ReadInt32BigEndian(lenBytes);
                if (chunkLen < 0 || chunkLen > maxChunkSize)
                {
                    throw new CryptographicException($"Invalid encrypted chunk length: {chunkLen}.");
                }

                await encryptedStream.ReadExactlyAsync(nonce, cancellationToken);
                var ciphertext = chunkLen > 0 ? new byte[chunkLen] : Array.Empty<byte>();
                if (chunkLen > 0)
                {
                    await encryptedStream.ReadExactlyAsync(ciphertext, cancellationToken);
                }
                await encryptedStream.ReadExactlyAsync(tag, cancellationToken);

                var plaintext = chunkLen > 0 ? new byte[chunkLen] : Array.Empty<byte>();

                // Peek whether more bytes exist to know if this chunk must be final
                int nextByte = encryptedStream.CanSeek
                    ? (encryptedStream.Position < encryptedStream.Length ? 1 : -1)
                    : -2;

                bool decrypted = false;
                if (nextByte != 1)
                {
                    // Try final=true first if at EOF (or non-seekable)
                    try
                    {
                        var finalAad = BuildChunkAad(associatedData, chunkIndex, isFinal: true);
                        aesGcm.Decrypt(nonce, ciphertext, tag, plaintext, finalAad);
                        sawFinal = true;
                        decrypted = true;
                    }
                    catch (CryptographicException) when (nextByte == -2)
                    {
                        // Non-seekable stream: might be a non-final chunk
                    }
                }

                if (!decrypted)
                {
                    var nonFinalAad = BuildChunkAad(associatedData, chunkIndex, isFinal: false);
                    aesGcm.Decrypt(nonce, ciphertext, tag, plaintext, nonFinalAad);
                }

                if (chunkLen > 0)
                {
                    await outputStream.WriteAsync(plaintext, cancellationToken);
                    Array.Clear(plaintext);
                }

                if (sawFinal)
                {
                    // Ensure no trailing unauthenticated data follows final chunk
                    var trailing = new byte[1];
                    if (await encryptedStream.ReadAsync(trailing, cancellationToken) > 0)
                    {
                        throw new CryptographicException("Unexpected trailing data after final encrypted chunk.");
                    }
                    break;
                }

                chunkIndex++;
            }

            return;
        }

        // Legacy single-shot format fallback
        using var ms = new MemoryStream();
        if (prefixRead > 0)
        {
            ms.Write(prefix, 0, prefixRead);
        }
        await encryptedStream.CopyToAsync(ms, cancellationToken);
        var legacyDecrypted = Decrypt(ms.ToArray(), key, associatedData);
        await outputStream.WriteAsync(legacyDecrypted, cancellationToken);
    }

    private static byte[] BuildChunkAad(byte[]? baseAad, long chunkIndex, bool isFinal)
    {
        int baseLen = baseAad?.Length ?? 0;
        var aad = new byte[baseLen + 9];
        if (baseAad != null && baseLen > 0)
        {
            Buffer.BlockCopy(baseAad, 0, aad, 0, baseLen);
        }
        BinaryPrimitives.WriteInt64BigEndian(aad.AsSpan(baseLen, 8), chunkIndex);
        aad[baseLen + 8] = isFinal ? (byte)1 : (byte)0;
        return aad;
    }

    private static async Task<int> ReadChunkFullAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        int totalRead = 0;
        while (totalRead < buffer.Length)
        {
            int r = await stream.ReadAsync(buffer.AsMemory(totalRead, buffer.Length - totalRead), ct);
            if (r == 0) break;
            totalRead += r;
        }
        return totalRead;
    }

    private static async Task<int> ReadAtMostAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        int totalRead = 0;
        while (totalRead < buffer.Length)
        {
            int r = await stream.ReadAsync(buffer.AsMemory(totalRead, buffer.Length - totalRead), ct);
            if (r == 0) break;
            totalRead += r;
        }
        return totalRead;
    }

    private static void ValidateKey(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length != KeySizeBytes)
        {
            throw new ArgumentException($"Invalid AES-256 key size: {key.Length} bytes. Expected {KeySizeBytes} bytes (256 bits).", nameof(key));
        }
    }
}

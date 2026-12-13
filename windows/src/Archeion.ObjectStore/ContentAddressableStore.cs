using System.Security.Cryptography;
using Archeion.Contracts;
using Archeion.Domain.ValueObjects;
using Archeion.Security;

namespace Archeion.ObjectStore;

public interface IObjectStore
{
    Task<ContentHash> PutAsync(Stream contentStream, string jobId, byte[]? encryptionKey = null, byte[]? associatedData = null, CancellationToken cancellationToken = default);
    Task<Stream> GetAsync(ContentHash hash, byte[]? encryptionKey = null, byte[]? associatedData = null, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(ContentHash hash);
    Task<bool> VerifyObjectIntegrityAsync(ContentHash hash, byte[]? encryptionKey = null, byte[]? associatedData = null, CancellationToken cancellationToken = default);
    Task<bool> DeleteObjectAsync(ContentHash hash);
    Task<int> CleanupStagingAsync(string jobId);
    Task<int> CleanupAllOrphanStagingAsync();
    Task<List<ContentHash>> ListAllObjectsAsync();
    string GetObjectPhysicalPath(ContentHash hash);
}

public sealed class ContentAddressableStore : IObjectStore
{
    private readonly string _repositoryRoot;
    private readonly string _objectsRoot;
    private readonly string _stagingRoot;
    private readonly IEncryptionService _encryptionService;

    public ContentAddressableStore(string repositoryRoot, IEncryptionService encryptionService)
    {
        ArgumentNullException.ThrowIfNull(repositoryRoot);
        _repositoryRoot = repositoryRoot;
        _objectsRoot = Path.Combine(repositoryRoot, "objects");
        _stagingRoot = Path.Combine(repositoryRoot, "staging");
        _encryptionService = encryptionService ?? throw new ArgumentNullException(nameof(encryptionService));

        Directory.CreateDirectory(_objectsRoot);
        Directory.CreateDirectory(_stagingRoot);
    }

    public async Task<ContentHash> PutAsync(
        Stream contentStream,
        string jobId,
        byte[]? encryptionKey = null,
        byte[]? associatedData = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contentStream);
        ArgumentNullException.ThrowIfNull(jobId);

        var jobStagingDir = Path.Combine(_stagingRoot, SanitizePath(jobId));
        Directory.CreateDirectory(jobStagingDir);

        var tempFilePath = Path.Combine(jobStagingDir, $"{Guid.NewGuid():N}.tmp");
        string? tempPlaintextPath = null;

        try
        {
            ContentHash plaintextHash;
            // 1. Stage and compute SHA-256 without buffering entire file in RAM
            if (encryptionKey != null)
            {
                Stream plainSource;
                bool disposePlainSource = false;

                if (contentStream.CanSeek)
                {
                    long startPos = contentStream.Position;
                    plaintextHash = await ContentHash.ComputeAsync(contentStream, cancellationToken);
                    contentStream.Position = startPos;
                    plainSource = contentStream;
                }
                else
                {
                    tempPlaintextPath = Path.Combine(jobStagingDir, $"{Guid.NewGuid():N}.plain.tmp");
                    await using (var plainStaging = new FileStream(tempPlaintextPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                    {
                        using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                        var buffer = new byte[81920];
                        int bytesRead;
                        while ((bytesRead = await contentStream.ReadAsync(buffer, cancellationToken)) > 0)
                        {
                            sha256.AppendData(buffer, 0, bytesRead);
                            await plainStaging.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                        }
                        plaintextHash = new ContentHash(Convert.ToHexStringLower(sha256.GetHashAndReset()));
                    }
                    plainSource = new FileStream(tempPlaintextPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
                    disposePlainSource = true;
                }

                try
                {
                    var effectiveAad = associatedData ?? System.Text.Encoding.UTF8.GetBytes("ArcheionObject:" + plaintextHash.Value);
                    await using var stagingFile = new FileStream(tempFilePath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                    await _encryptionService.EncryptStreamAsync(plainSource, stagingFile, encryptionKey, effectiveAad, cancellationToken);
                }
                finally
                {
                    if (disposePlainSource)
                    {
                        await plainSource.DisposeAsync();
                    }
                }
            }
            else
            {
                // Unencrypted mode: stream directly to staging file while calculating SHA-256
                await using var stagingFile = new FileStream(tempFilePath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[81920];
                int bytesRead;
                while ((bytesRead = await contentStream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    sha256.AppendData(buffer, 0, bytesRead);
                    await stagingFile.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                }

                var hashBytes = sha256.GetHashAndReset();
                plaintextHash = new ContentHash(Convert.ToHexStringLower(hashBytes));
            }

            // 2. Atomic promotion to objects/xx/<hash>
            var finalPath = GetObjectPhysicalPath(plaintextHash);
            var parentDir = Path.GetDirectoryName(finalPath)!;
            Directory.CreateDirectory(parentDir);

            if (!File.Exists(finalPath))
            {
                File.Move(tempFilePath, finalPath, overwrite: false);
            }
            else
            {
                // Object already exists (deduplication) - discard staged temp file safely
                File.Delete(tempFilePath);
            }

            return plaintextHash;
        }
        catch
        {
            if (File.Exists(tempFilePath))
            {
                try { File.Delete(tempFilePath); } catch { /* best effort */ }
            }
            throw;
        }
        finally
        {
            if (tempPlaintextPath != null && File.Exists(tempPlaintextPath))
            {
                try { File.Delete(tempPlaintextPath); } catch { /* best effort */ }
            }
        }
    }

    public async Task<Stream> GetAsync(
        ContentHash hash,
        byte[]? encryptionKey = null,
        byte[]? associatedData = null,
        CancellationToken cancellationToken = default)
    {
        var finalPath = GetObjectPhysicalPath(hash);
        if (!File.Exists(finalPath))
        {
            throw new FileNotFoundException($"Object with hash '{hash}' not found in object store.", finalPath);
        }

        if (encryptionKey != null)
        {
            await using var encryptedStream = new FileStream(finalPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            var effectiveAad = associatedData ?? System.Text.Encoding.UTF8.GetBytes("ArcheionObject:" + hash.Value);

            Stream outputStream;
            if (encryptedStream.Length <= 4 * 1024 * 1024)
            {
                outputStream = new MemoryStream();
            }
            else
            {
                Directory.CreateDirectory(_stagingRoot);
                var tempOutPath = Path.Combine(_stagingRoot, $"dec_{Guid.NewGuid():N}.tmp");
                outputStream = new FileStream(tempOutPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
            }

            try
            {
                await _encryptionService.DecryptStreamAsync(encryptedStream, outputStream, encryptionKey, effectiveAad, cancellationToken);
                outputStream.Position = 0;

                // Verify decrypted plaintext hash matches object ID
                var computedHash = await ContentHash.ComputeAsync(outputStream, cancellationToken);
                if (computedHash != hash)
                {
                    throw new CryptographicException($"Integrity violation: Decrypted object hash '{computedHash}' does not match expected '{hash}'.");
                }

                outputStream.Position = 0;
                return outputStream;
            }
            catch
            {
                await outputStream.DisposeAsync();
                throw;
            }
        }
        else
        {
            var stream = new FileStream(finalPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            return stream;
        }
    }

    public Task<bool> ExistsAsync(ContentHash hash)
    {
        var finalPath = GetObjectPhysicalPath(hash);
        return Task.FromResult(File.Exists(finalPath));
    }

    public async Task<bool> VerifyObjectIntegrityAsync(
        ContentHash hash,
        byte[]? encryptionKey = null,
        byte[]? associatedData = null,
        CancellationToken cancellationToken = default)
    {
        var finalPath = GetObjectPhysicalPath(hash);
        if (!File.Exists(finalPath)) return false;

        try
        {
            if (encryptionKey != null)
            {
                await using var stream = await GetAsync(hash, encryptionKey, associatedData, cancellationToken);
                return stream.Length >= 0;
            }
            else
            {
                await using var file = new FileStream(finalPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
                var computed = await ContentHash.ComputeAsync(file, cancellationToken);
                return computed == hash;
            }
        }
        catch
        {
            return false;
        }
    }

    public Task<bool> DeleteObjectAsync(ContentHash hash)
    {
        var finalPath = GetObjectPhysicalPath(hash);
        if (!File.Exists(finalPath)) return Task.FromResult(false);
        File.Delete(finalPath);
        return Task.FromResult(true);
    }

    public Task<int> CleanupStagingAsync(string jobId)
    {
        if (string.IsNullOrWhiteSpace(jobId) || jobId == "*" || jobId.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            return CleanupAllOrphanStagingAsync();
        }

        var jobStagingDir = Path.Combine(_stagingRoot, SanitizePath(jobId));
        if (!Directory.Exists(jobStagingDir)) return Task.FromResult(0);

        var count = 0;
        foreach (var file in Directory.EnumerateFiles(jobStagingDir, "*", SearchOption.AllDirectories))
        {
            try
            {
                File.Delete(file);
                count++;
            }
            catch { /* best effort */ }
        }

        try { Directory.Delete(jobStagingDir, recursive: true); } catch { /* best effort */ }
        return Task.FromResult(count);
    }

    public Task<int> CleanupAllOrphanStagingAsync()
    {
        if (!Directory.Exists(_stagingRoot)) return Task.FromResult(0);
        var count = 0;
        foreach (var file in Directory.EnumerateFiles(_stagingRoot, "*", SearchOption.AllDirectories))
        {
            try
            {
                File.Delete(file);
                count++;
            }
            catch { /* best effort */ }
        }
        foreach (var dir in Directory.EnumerateDirectories(_stagingRoot))
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        }
        return Task.FromResult(count);
    }

    public Task<List<ContentHash>> ListAllObjectsAsync()
    {
        var results = new List<ContentHash>();
        if (!Directory.Exists(_objectsRoot)) return Task.FromResult(results);

        foreach (var prefixDir in Directory.EnumerateDirectories(_objectsRoot))
        {
            foreach (var filePath in Directory.EnumerateFiles(prefixDir))
            {
                var fileName = Path.GetFileName(filePath);
                if (fileName.Length == 64)
                {
                    try
                    {
                        results.Add(new ContentHash(fileName));
                    }
                    catch { /* ignore invalid names */ }
                }
            }
        }

        return Task.FromResult(results);
    }

    public string GetObjectPhysicalPath(ContentHash hash)
    {
        var prefix = hash.Value[..2];
        return Path.Combine(_objectsRoot, prefix, hash.Value);
    }

    private static string SanitizePath(string input) =>
        string.Concat(input.Split(Path.GetInvalidFileNameChars()));
}

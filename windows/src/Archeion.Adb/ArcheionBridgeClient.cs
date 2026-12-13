using System.Buffers.Binary;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Archeion.Contracts;

namespace Archeion.Adb;

public sealed record HandshakeResult(
    bool Accepted,
    string SessionToken,
    string ServerName,
    string ServerVersion,
    string DeviceFingerprint,
    bool PairingRequired = false
);

public sealed record PairingResult(
    bool Accepted,
    string PairingToken,
    string? ErrorMessage = null
);

public sealed record RestoreStreamItem(
    string Category,
    string LogicalPath,
    string Sha256,
    Func<CancellationToken, Task<Stream>> OpenStreamAsync,
    long SizeBytes
);

public sealed record BridgeRestoreResult(
    bool Success,
    long RestoredItems,
    long SkippedItems,
    long FailedItems,
    string Message
);

public sealed record DeviceCapabilityResult(
    string DeviceId,
    string Manufacturer,
    string Model,
    string Product,
    string AndroidVersion,
    int ApiLevel,
    string BuildFingerprint,
    bool IsRooted,
    Dictionary<string, bool> GrantedPermissions,
    List<string> SupportedCategories,
    Dictionary<string, string> RestrictedCategories
);

public sealed record TransferProgressUpdate(
    string CurrentCategory,
    string CurrentItem,
    long ProcessedBytes,
    long TotalBytes,
    long ProcessedItems
);

public sealed record BackupSessionResult(
    bool Success,
    long TotalItems,
    long TotalBytes,
    long SuccessfulItems,
    long FailedItems,
    List<string> SavedFiles,
    string? ErrorMessage = null
);

public interface IArcheionBridgeClient : IDisposable
{
    bool IsConnected { get; }
    Task<bool> ConnectAsync(string host = "127.0.0.1", int port = 8742, CancellationToken cancellationToken = default);
    Task<HandshakeResult> HandshakeAsync(string clientName = "ArcheionDesktop", string clientVersion = "1.0.0", CancellationToken cancellationToken = default);
    Task<HandshakeResult> HandshakeAsync(string clientName, string clientVersion, string? clientId, string? pairingToken, CancellationToken cancellationToken = default);
    Task<PairingResult> PairAsync(string pairingPin, string clientId, string clientName = "ArcheionDesktop", CancellationToken cancellationToken = default);
    Task<DeviceCapabilityResult> QueryCapabilitiesAsync(CancellationToken cancellationToken = default);
    Task<BackupSessionResult> StreamBackupAsync(
        IEnumerable<string> requestedCategories,
        string destinationDirectory,
        IProgress<TransferProgressUpdate>? progress = null,
        CancellationToken cancellationToken = default
    );
    Task<BridgeRestoreResult> RestoreItemsAsync(
        IEnumerable<RestoreStreamItem> items,
        string conflictPolicy = "Skip",
        IProgress<TransferProgressUpdate>? progress = null,
        CancellationToken cancellationToken = default
    );
    Task CancelBackupAsync(CancellationToken cancellationToken = default);
    void Disconnect();
}

public class ArcheionBridgeClient : IArcheionBridgeClient
{
    public const ushort MsgHandshakeRequest = BridgeMessageTypes.HandshakeRequest;
    public const ushort MsgHandshakeResponse = BridgeMessageTypes.HandshakeResponse;
    public const ushort MsgPairingRequest = BridgeMessageTypes.PairingRequest;
    public const ushort MsgPairingResponse = BridgeMessageTypes.PairingResponse;
    public const ushort MsgCapabilityReport = BridgeMessageTypes.CapabilityReport;
    public const ushort MsgStartBackup = BridgeMessageTypes.StartBackup;
    public const ushort MsgStartBackupAck = BridgeMessageTypes.StartBackupAck;
    public const ushort MsgCancelBackup = BridgeMessageTypes.CancelBackup;
    public const ushort MsgItemHeader = BridgeMessageTypes.ItemHeader;
    public const ushort MsgChunkData = BridgeMessageTypes.ChunkData;
    public const ushort MsgChunkAck = BridgeMessageTypes.ChunkAck;
    public const ushort MsgItemEnd = BridgeMessageTypes.ItemEnd;
    public const ushort MsgSessionComplete = BridgeMessageTypes.SessionComplete;
    public const ushort MsgRestoreStart = BridgeMessageTypes.RestoreStart;
    public const ushort MsgRestoreItemHeader = BridgeMessageTypes.RestoreItemHeader;
    public const ushort MsgRestoreChunkData = BridgeMessageTypes.RestoreChunkData;
    public const ushort MsgRestoreChunkAck = BridgeMessageTypes.RestoreChunkAck;
    public const ushort MsgRestoreItemEnd = BridgeMessageTypes.RestoreItemEnd;
    public const ushort MsgRestoreComplete = BridgeMessageTypes.RestoreComplete;
    public const ushort MsgError = BridgeMessageTypes.Error;

    private TcpClient? _tcpClient;
    private NetworkStream? _stream;
    private string? _currentSessionToken;
    private uint _sequenceCounter = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public bool IsConnected => _tcpClient != null && _tcpClient.Connected;

    public async Task<bool> ConnectAsync(string host = "127.0.0.1", int port = 8742, CancellationToken cancellationToken = default)
    {
        Disconnect();
        _tcpClient = new TcpClient();
        await _tcpClient.ConnectAsync(host, port, cancellationToken);
        _stream = _tcpClient.GetStream();
        _sequenceCounter = 1;
        return IsConnected;
    }

    public Task<HandshakeResult> HandshakeAsync(string clientName = "ArcheionDesktop", string clientVersion = "1.0.0", CancellationToken cancellationToken = default) =>
        HandshakeAsync(clientName, clientVersion, clientId: null, pairingToken: null, cancellationToken);

    public async Task<HandshakeResult> HandshakeAsync(
        string clientName,
        string clientVersion,
        string? clientId,
        string? pairingToken,
        CancellationToken cancellationToken = default)
    {
        EnsureConnected();

        var requestObj = new
        {
            clientName,
            clientVersion,
            protocolVersion = "1.0.0",
            clientId,
            pairingToken
        };
        var reqBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(requestObj, JsonOptions));

        await SendPacketAsync(MsgHandshakeRequest, reqBytes, _sequenceCounter++, cancellationToken);

        var (type, payload) = await ReadPacketAsync(cancellationToken);
        if (type == MsgError)
        {
            throw new InvalidOperationException($"Companion rejected handshake: {Encoding.UTF8.GetString(payload)}");
        }
        if (type != MsgHandshakeResponse)
        {
            throw new InvalidOperationException($"Expected HandshakeResponse (0x0002), got 0x{type:X4}");
        }

        var jsonStr = Encoding.UTF8.GetString(payload);
        using var doc = JsonDocument.Parse(jsonStr);
        var root = doc.RootElement;

        var accepted = root.GetProperty("accepted").GetBoolean();
        var sessionToken = root.TryGetProperty("sessionToken", out var st) ? st.GetString() ?? string.Empty : string.Empty;
        var serverName = root.TryGetProperty("serverName", out var sn) ? sn.GetString() ?? "" : "";
        var serverVer = root.TryGetProperty("serverVersion", out var sv) ? sv.GetString() ?? "" : "";
        var fingerprint = root.TryGetProperty("deviceFingerprint", out var fp) ? fp.GetString() ?? "" : "";
        var pairingRequired = root.TryGetProperty("pairingRequired", out var pr) && pr.GetBoolean();

        _currentSessionToken = accepted ? sessionToken : null;
        return new HandshakeResult(accepted, sessionToken, serverName, serverVer, fingerprint, pairingRequired);
    }

    public async Task<PairingResult> PairAsync(string pairingPin, string clientId, string clientName = "ArcheionDesktop", CancellationToken cancellationToken = default)
    {
        EnsureConnected();
        var requestObj = new
        {
            clientId,
            clientName,
            pairingPin
        };
        var reqBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(requestObj, JsonOptions));
        await SendPacketAsync(MsgPairingRequest, reqBytes, _sequenceCounter++, cancellationToken);

        var (type, payload) = await ReadPacketAsync(cancellationToken);
        if (type == MsgError)
        {
            return new PairingResult(false, "", Encoding.UTF8.GetString(payload));
        }
        if (type != MsgPairingResponse)
        {
            throw new InvalidOperationException($"Expected PairingResponse (0x0004), got 0x{type:X4}");
        }

        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(payload));
        var root = doc.RootElement;
        var accepted = root.TryGetProperty("accepted", out var acc) && acc.GetBoolean();
        var token = root.TryGetProperty("pairingToken", out var pt) ? pt.GetString() ?? "" : "";
        var err = root.TryGetProperty("errorMessage", out var em) ? em.GetString() : null;
        return new PairingResult(accepted, token, err);
    }

    public async Task<DeviceCapabilityResult> QueryCapabilitiesAsync(CancellationToken cancellationToken = default)
    {
        EnsureConnected();

        await SendPacketAsync(MsgCapabilityReport, [], _sequenceCounter++, cancellationToken);

        var (type, payload) = await ReadPacketAsync(cancellationToken);
        if (type == MsgError)
        {
            throw new InvalidOperationException($"Capability query rejected: {Encoding.UTF8.GetString(payload)}");
        }
        if (type != MsgCapabilityReport)
        {
            throw new InvalidOperationException($"Expected CapabilityReport (0x0010), got 0x{type:X4}");
        }

        var jsonStr = Encoding.UTF8.GetString(payload);
        var result = JsonSerializer.Deserialize<DeviceCapabilityResult>(jsonStr, JsonOptions);
        return result ?? throw new InvalidOperationException("Failed to deserialize capability report.");
    }

    public async Task CancelBackupAsync(CancellationToken cancellationToken = default)
    {
        if (!IsConnected || _stream == null) return;
        try
        {
            var payload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { sessionToken = _currentSessionToken ?? "" }, JsonOptions));
            await SendPacketAsync(MsgCancelBackup, payload, _sequenceCounter++, cancellationToken);
        }
        catch { /* best effort */ }
    }

    public async Task<BackupSessionResult> StreamBackupAsync(
        IEnumerable<string> requestedCategories,
        string destinationDirectory,
        IProgress<TransferProgressUpdate>? progress = null,
        CancellationToken cancellationToken = default
    )
    {
        EnsureConnected();
        if (string.IsNullOrEmpty(_currentSessionToken))
        {
            throw new InvalidOperationException("Must execute HandshakeAsync before starting backup stream.");
        }

        Directory.CreateDirectory(destinationDirectory);

        var requestObj = new
        {
            sessionToken = _currentSessionToken,
            requestedCategories = requestedCategories.ToList()
        };
        var reqBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(requestObj, JsonOptions));
        await SendPacketAsync(MsgStartBackup, reqBytes, _sequenceCounter++, cancellationToken);

        var savedFiles = new List<string>();
        FileStream? currentFileStream = null;
        IncrementalHash? currentHasher = null;
        string? currentItemExpectedSha = null;
        string currentCategory = "";
        string currentLogicalPath = "";
        long processedBytes = 0;
        long processedItems = 0;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var (type, seq, payload) = await ReadPacketWithSeqAsync(cancellationToken);

                if (type == MsgStartBackupAck)
                {
                    // Server acknowledged start of backup stream; continue reading items
                    continue;
                }
                else if (type == MsgItemHeader)
                {
                    // Close previous if any
                    currentFileStream?.Dispose();
                    currentFileStream = null;
                    currentHasher?.Dispose();
                    currentHasher = null;

                    var jsonStr = Encoding.UTF8.GetString(payload);
                    using var doc = JsonDocument.Parse(jsonStr);
                    var root = doc.RootElement;

                    currentLogicalPath = root.GetProperty("logicalPath").GetString() ?? $"item_{Guid.NewGuid()}";
                    currentCategory = root.GetProperty("category").GetString() ?? "Unknown";
                    currentItemExpectedSha = root.TryGetProperty("sha256", out var sha) ? sha.GetString() : null;

                    var targetPath = ResolveSafePath(destinationDirectory, currentCategory, currentLogicalPath);
                    var dir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                    currentFileStream = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                    currentHasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    savedFiles.Add(targetPath);
                    processedItems++;

                    progress?.Report(new TransferProgressUpdate(currentCategory, currentLogicalPath, processedBytes, 0, processedItems));
                }
                else if (type == MsgChunkData)
                {
                    if (currentFileStream != null && currentHasher != null)
                    {
                        await currentFileStream.WriteAsync(payload, cancellationToken);
                        currentHasher.AppendData(payload);
                        processedBytes += payload.Length;

                        // Acknowledge Chunk
                        var ackObj = new
                        {
                            sequenceNumber = seq,
                            bytesReceived = (long)payload.Length,
                            sha256Chunk = "",
                            acknowledged = true
                        };
                        var ackBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(ackObj, JsonOptions));
                        await SendPacketAsync(MsgChunkAck, ackBytes, _sequenceCounter++, cancellationToken);

                        progress?.Report(new TransferProgressUpdate(currentCategory, currentLogicalPath, processedBytes, 0, processedItems));
                    }
                }
                else if (type == MsgItemEnd)
                {
                    if (currentFileStream != null && currentHasher != null)
                    {
                        await currentFileStream.FlushAsync(cancellationToken);
                        var computedSha = Convert.ToHexStringLower(currentHasher.GetHashAndReset());
                        currentFileStream.Dispose();
                        currentFileStream = null;
                        currentHasher.Dispose();
                        currentHasher = null;

                        if (!string.IsNullOrEmpty(currentItemExpectedSha) &&
                            !string.Equals(currentItemExpectedSha, computedSha, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidOperationException($"SHA-256 integrity mismatch for {currentLogicalPath}! Expected: {currentItemExpectedSha}, Computed: {computedSha}");
                        }
                    }
                }
                else if (type == MsgSessionComplete)
                {
                    var jsonStr = Encoding.UTF8.GetString(payload);
                    using var doc = JsonDocument.Parse(jsonStr);
                    var root = doc.RootElement;

                    var totalItems = root.GetProperty("totalItems").GetInt64();
                    var totalBytes = root.GetProperty("totalBytes").GetInt64();
                    var successful = root.GetProperty("successfulItems").GetInt64();
                    var failed = root.GetProperty("failedItems").GetInt64();

                    return new BackupSessionResult(
                        Success: failed == 0,
                        TotalItems: totalItems,
                        TotalBytes: totalBytes,
                        SuccessfulItems: successful,
                        FailedItems: failed,
                        SavedFiles: savedFiles
                    );
                }
                else if (type == MsgError)
                {
                    var err = Encoding.UTF8.GetString(payload);
                    return new BackupSessionResult(
                        Success: false,
                        TotalItems: processedItems,
                        TotalBytes: processedBytes,
                        SuccessfulItems: 0,
                        FailedItems: 1,
                        SavedFiles: savedFiles,
                        ErrorMessage: err
                    );
                }
            }
        }
        finally
        {
            currentFileStream?.Dispose();
            currentHasher?.Dispose();
        }

        return new BackupSessionResult(false, processedItems, processedBytes, 0, 0, savedFiles, "Operation cancelled");
    }

    public async Task<BridgeRestoreResult> RestoreItemsAsync(
        IEnumerable<RestoreStreamItem> items,
        string conflictPolicy = "Skip",
        IProgress<TransferProgressUpdate>? progress = null,
        CancellationToken cancellationToken = default)
    {
        EnsureConnected();
        if (string.IsNullOrEmpty(_currentSessionToken))
        {
            throw new InvalidOperationException("Must execute HandshakeAsync before starting restore stream.");
        }

        var itemList = items.ToList();
        var startReq = new
        {
            sessionToken = _currentSessionToken,
            totalItems = itemList.Count,
            conflictPolicy
        };
        await SendPacketAsync(MsgRestoreStart, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(startReq, JsonOptions)), _sequenceCounter++, cancellationToken);

        var (ackType, ackPayload) = await ReadPacketAsync(cancellationToken);
        if (ackType == MsgError)
        {
            return new BridgeRestoreResult(false, 0, 0, itemList.Count, Encoding.UTF8.GetString(ackPayload));
        }

        long processedBytes = 0;
        long totalBytes = itemList.Sum(i => i.SizeBytes);
        long processedItems = 0;
        var buffer = new byte[65536];

        foreach (var item in itemList)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var itemHeader = new
            {
                logicalPath = item.LogicalPath,
                category = item.Category,
                sizeBytes = item.SizeBytes,
                sha256 = item.Sha256,
                lastModifiedUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };
            await SendPacketAsync(MsgRestoreItemHeader, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(itemHeader, JsonOptions)), _sequenceCounter++, cancellationToken);

            await using var stream = await item.OpenStreamAsync(cancellationToken);
            uint chunkSeq = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                var slice = buffer.AsSpan(0, read).ToArray();
                await SendPacketAsync(MsgRestoreChunkData, slice, chunkSeq++, cancellationToken);

                var (chunkAckType, chunkAckPayload) = await ReadPacketAsync(cancellationToken);
                if (chunkAckType == MsgError)
                {
                    return new BridgeRestoreResult(false, processedItems, 0, itemList.Count - processedItems, Encoding.UTF8.GetString(chunkAckPayload));
                }
                if (chunkAckType != MsgRestoreChunkAck)
                {
                    throw new InvalidOperationException($"Expected RestoreChunkAck (0x0053), got 0x{chunkAckType:X4}");
                }

                processedBytes += read;
                progress?.Report(new TransferProgressUpdate(item.Category, item.LogicalPath, processedBytes, totalBytes, processedItems));
            }

            await SendPacketAsync(MsgRestoreItemEnd, [], _sequenceCounter++, cancellationToken);
            processedItems++;
            progress?.Report(new TransferProgressUpdate(item.Category, item.LogicalPath, processedBytes, totalBytes, processedItems));
        }

        var (doneType, donePayload) = await ReadPacketAsync(cancellationToken);
        if (doneType == MsgError)
        {
            return new BridgeRestoreResult(false, 0, 0, itemList.Count, Encoding.UTF8.GetString(donePayload));
        }
        if (doneType == MsgRestoreComplete)
        {
            using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(donePayload));
            var root = doc.RootElement;
            var restored = root.TryGetProperty("restoredItems", out var r) ? r.GetInt64() : processedItems;
            var skipped = root.TryGetProperty("skippedItems", out var s) ? s.GetInt64() : 0;
            var failed = root.TryGetProperty("failedItems", out var f) ? f.GetInt64() : 0;
            var msg = root.TryGetProperty("message", out var m) ? m.GetString() ?? "Restore completed." : "Restore completed.";
            return new BridgeRestoreResult(failed == 0, restored, skipped, failed, msg);
        }

        return new BridgeRestoreResult(false, processedItems, 0, 0, $"Unexpected final restore response: 0x{doneType:X4}");
    }

    private static string ResolveSafePath(string rootDir, string category, string logicalPath)
    {
        var safeCategory = string.Concat((category ?? "Unknown").Split(Path.GetInvalidFileNameChars()));
        if (string.IsNullOrWhiteSpace(safeCategory)) safeCategory = "Unknown";

        var normalized = (logicalPath ?? "item.bin").Replace('\\', '/').Trim('/');
        var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var cleanSegments = new List<string>();
        foreach (var seg in segments)
        {
            if (seg == ".." || seg == "." || seg.Contains(':'))
            {
                throw new InvalidOperationException($"Unsafe path segment '{seg}' rejected in '{logicalPath}'.");
            }
            var clean = string.Concat(seg.Split(Path.GetInvalidFileNameChars()));
            if (!string.IsNullOrWhiteSpace(clean))
            {
                cleanSegments.Add(clean);
            }
        }
        if (cleanSegments.Count == 0) cleanSegments.Add($"item_{Guid.NewGuid():N}.bin");

        var baseFull = Path.GetFullPath(Path.Combine(rootDir, safeCategory));
        var combined = Path.GetFullPath(Path.Combine(new[] { baseFull }.Concat(cleanSegments).ToArray()));
        if (!combined.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Path traversal blocked for '{logicalPath}'.");
        }
        return combined;
    }

    private async Task SendPacketAsync(ushort messageType, byte[] payload, uint sequenceNumber, CancellationToken ct)
    {
        var packet = ArcheionBinaryFraming.CreatePacket(messageType, payload, sequenceNumber);
        await _stream!.WriteAsync(packet, ct);
        await _stream.FlushAsync(ct);
    }

    private async Task<(ushort MessageType, byte[] Payload)> ReadPacketAsync(CancellationToken ct)
    {
        var (type, _, payload) = await ReadPacketWithSeqAsync(ct);
        return (type, payload);
    }

    private async Task<(ushort MessageType, uint Sequence, byte[] Payload)> ReadPacketWithSeqAsync(CancellationToken ct)
    {
        var headerBytes = new byte[ArcheionBinaryFraming.HeaderSize];
        await _stream!.ReadExactlyAsync(headerBytes, ct);

        if (!headerBytes.AsSpan(0, 4).SequenceEqual(ArcheionBinaryFraming.MagicBytes))
        {
            throw new InvalidOperationException("Invalid magic header received from companion.");
        }

        var version = BinaryPrimitives.ReadUInt16BigEndian(headerBytes.AsSpan(4, 2));
        var msgType = BinaryPrimitives.ReadUInt16BigEndian(headerBytes.AsSpan(6, 2));
        var payloadLength = BinaryPrimitives.ReadInt32BigEndian(headerBytes.AsSpan(8, 4));
        var seq = BinaryPrimitives.ReadUInt32BigEndian(headerBytes.AsSpan(12, 4));

        var payload = new byte[payloadLength];
        if (payloadLength > 0)
        {
            await _stream.ReadExactlyAsync(payload, ct);
        }

        return (msgType, seq, payload);
    }

    private void EnsureConnected()
    {
        if (!IsConnected || _stream == null)
        {
            throw new InvalidOperationException("ArcheionBridgeClient is not connected. Call ConnectAsync first.");
        }
    }

    public void Disconnect()
    {
        try
        {
            _stream?.Dispose();
            _tcpClient?.Dispose();
        }
        catch { }
        finally
        {
            _stream = null;
            _tcpClient = null;
            _currentSessionToken = null;
        }
    }

    public void Dispose()
    {
        Disconnect();
        GC.SuppressFinalize(this);
    }
}

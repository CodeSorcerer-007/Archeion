using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Archeion.Adb;
using Archeion.BackupEngine;
using Archeion.CapabilityEngine;
using Archeion.Contracts;
using Archeion.DeviceDiscovery;
using Archeion.Domain.Entities;
using Archeion.Domain.ValueObjects;
using Archeion.ObjectStore;
using Archeion.Persistence;
using Archeion.RestoreEngine;
using Archeion.Security;
using Archeion.SnapshotComparison;

namespace Archeion.Application;

public sealed record ActiveRepositorySession(
    RepositoryMetadata Metadata,
    byte[]? MasterEncryptionKey,
    RecoveryKey? RecoveryKey
);

public sealed record IntegrityScanResult(
    DateTimeOffset ScannedAtUtc,
    int TotalObjectsChecked,
    int IntactObjectsCount,
    int CorruptedObjectsCount,
    int MissingObjectsCount,
    List<string> Discrepancies
);

public sealed record PortableExportResult(
    Guid SnapshotId,
    string ExportDirectory,
    int ExportedItemsCount,
    long ExportedBytes,
    bool IsEncrypted
);

public sealed record PortableImportResult(
    Guid SnapshotId,
    Guid DeviceId,
    int ImportedItemsCount,
    long ImportedBytes,
    int VerifiedObjectsCount
);

public interface IArcheionApplicationService
{
    ActiveRepositorySession? CurrentSession { get; }
    IAdbClient AdbClient { get; }

    Task<ActiveRepositorySession> CreateRepositoryAsync(string rootPath, string? password = null, string displayName = "ARCHEION Personal Library", CancellationToken cancellationToken = default);
    Task<ActiveRepositorySession> OpenRepositoryAsync(string rootPath, string? password = null, RecoveryKey? recoveryKey = null, CancellationToken cancellationToken = default);
    void CloseRepository();
    Task<ActiveRepositorySession> RelocateRepositoryAsync(string newRootPath, CancellationToken cancellationToken = default);
    Task<RepositoryStats> GetRepositoryStatsAsync(CancellationToken cancellationToken = default);
    Task<IntegrityScanResult> RunIntegrityScanAsync(CancellationToken cancellationToken = default);

    Task<List<DiscoveredEndpointResult>> DiscoverDevicesAsync(CancellationToken cancellationToken = default);
    Task<DiscoveredEndpointResult?> ProbeLanCompanionAsync(string host, int port = ProtocolConstants.DefaultBridgePort, string? clientId = null, string? pairingToken = null, CancellationToken cancellationToken = default);
    Task<PairingResult> PairBridgeAsync(string host, int port, string pairingPin, string clientId, string clientName = "ArcheionDesktop", CancellationToken cancellationToken = default);
    Task<Dictionary<string, bool>> ProbeLivePermissionsAsync(DiscoveredEndpointResult endpoint, string? clientId = null, string? pairingToken = null, CancellationToken cancellationToken = default);
    Task<bool> ForwardBridgePortAsync(string serial, int port = ProtocolConstants.DefaultBridgePort, CancellationToken cancellationToken = default);
    Task<(bool Success, string Message)> InstallAndLaunchCompanionAsync(string serial, string apkPath, CancellationToken cancellationToken = default);

    Task<DeviceRecord> RegisterDeviceFromEndpointAsync(DiscoveredEndpointResult endpoint, CancellationToken cancellationToken = default);
    Task RegisterDeviceAsync(DeviceRecord device, CancellationToken cancellationToken = default);
    Task<List<DeviceRecord>> GetRegisteredDevicesAsync(bool includeArchived = false, CancellationToken cancellationToken = default);
    Task UpdateDeviceProfileAsync(Guid deviceId, string displayName, string? notes, CancellationToken cancellationToken = default);
    Task RemoveDeviceFromRegistryAsync(Guid deviceId, CancellationToken cancellationToken = default);
    Task<CapabilityAssessment> AuditDeviceCapabilitiesAsync(Guid deviceId, Dictionary<string, bool>? livePermissions = null, CancellationToken cancellationToken = default);

    Task<BackupPlan> CreateBackupPlanAsync(Guid deviceId, List<BackupCategory> categories, List<string>? customFolders = null, List<string>? exclusions = null, CancellationToken cancellationToken = default);
    Task<SnapshotRecord> ExecuteBackupAsync(BackupPlan plan, IBackupDataSource dataSource, IProgress<BackupProgressReport>? progress = null, CancellationToken cancellationToken = default);
    Task<SnapshotRecord> ExecuteDeviceBackupAsync(
        Guid deviceId,
        DiscoveredEndpointResult endpoint,
        List<BackupCategory> categories,
        BackupTransportMode transportMode = BackupTransportMode.Auto,
        List<string>? customFolders = null,
        List<string>? exclusions = null,
        string? clientId = null,
        string? pairingToken = null,
        IProgress<BackupProgressReport>? progress = null,
        CancellationToken cancellationToken = default);

    Task<List<SnapshotRecord>> GetSnapshotsAsync(Guid deviceId, CancellationToken cancellationToken = default);
    Task<List<SnapshotRecord>> GetAllSnapshotsAsync(CancellationToken cancellationToken = default);
    Task<SnapshotRecord?> GetSnapshotAsync(Guid snapshotId, CancellationToken cancellationToken = default);
    Task<bool> VerifySnapshotAsync(Guid snapshotId, CancellationToken cancellationToken = default);
    Task<int> DeleteSnapshotAsync(Guid snapshotId, bool collectGarbage = true, CancellationToken cancellationToken = default);
    Task<int> ApplyRetentionPolicyAsync(Guid deviceId, int maxSnapshotsToKeep, CancellationToken cancellationToken = default);
    Task<int> CleanupGarbageObjectsAsync(CancellationToken cancellationToken = default);

    Task<PortableExportResult> ExportPortableSnapshotAsync(Guid snapshotId, string destinationDirectory, CancellationToken cancellationToken = default);
    Task<PortableImportResult> ImportPortableSnapshotAsync(string sourceDirectory, CancellationToken cancellationToken = default);

    Task<List<BackupItemRecord>> BrowseSnapshotItemsAsync(Guid snapshotId, BackupCategory? categoryFilter = null, string? search = null, CancellationToken cancellationToken = default);
    Task<byte[]> ReadItemPreviewBytesAsync(Guid snapshotId, Guid itemId, int maxBytes = 262144, CancellationToken cancellationToken = default);
    Task<bool> ExportItemToFileAsync(Guid snapshotId, Guid itemId, string destinationFilePath, CancellationToken cancellationToken = default);

    Task<RestorePlan> BuildRestorePlanAsync(Guid snapshotId, List<Guid>? itemIds, string destinationDir, RestoreConflictAction conflictAction = RestoreConflictAction.Skip, CancellationToken cancellationToken = default);
    Task<RestoreExecutionResult> ExecuteRestoreAsync(RestorePlan plan, IProgress<RestoreProgressReport>? progress = null, CancellationToken cancellationToken = default);
    Task<BridgeRestoreResult> ExecuteDeviceRestoreAsync(
        Guid snapshotId,
        List<Guid>? itemIds,
        DiscoveredEndpointResult targetEndpoint,
        RestoreConflictAction conflictAction = RestoreConflictAction.Skip,
        string? clientId = null,
        string? pairingToken = null,
        IProgress<RestoreProgressReport>? progress = null,
        CancellationToken cancellationToken = default);

    Task<SnapshotDiffResult> CompareSnapshotsAsync(Guid baseSnapshotId, Guid targetSnapshotId, CancellationToken cancellationToken = default);
    Task<int> CleanupStagingAsync(string jobId = "*", CancellationToken cancellationToken = default);
    Task<List<JobEventRecord>> GetJobEventsAsync(int limit = 100, CancellationToken cancellationToken = default);
    Task<string> ExportDiagnosticBundleAsync(string destinationDirectory, CancellationToken cancellationToken = default);
}

public sealed class ArcheionApplicationService : IArcheionApplicationService
{
    private readonly IAdbClient _adbClient;
    private readonly IDeviceDiscoveryService _discoveryService;
    private readonly ICapabilityEvaluator _capabilityEvaluator;
    private readonly IEncryptionService _encryptionService;
    private readonly IKeyDerivationService _kdfService;
    private readonly ISnapshotComparator _comparator;

    private ISqliteConnectionFactory? _connectionFactory;
    private IRepositoryStore? _repositoryStore;
    private IObjectStore? _objectStore;
    private IBackupCoordinator? _backupCoordinator;
    private IRestoreCoordinator? _restoreCoordinator;

    public ActiveRepositorySession? CurrentSession { get; private set; }
    public IAdbClient AdbClient => _adbClient;

    public ArcheionApplicationService(
        IAdbClient? adbClient = null,
        IEncryptionService? encryptionService = null,
        IKeyDerivationService? kdfService = null,
        ICapabilityEvaluator? capabilityEvaluator = null,
        ISnapshotComparator? comparator = null)
    {
        _adbClient = adbClient ?? new AdbClient();
        _discoveryService = new DeviceDiscoveryService(_adbClient);
        _capabilityEvaluator = capabilityEvaluator ?? new CapabilityEvaluator();
        _encryptionService = encryptionService ?? new AesGcmEncryptionService();
        _kdfService = kdfService ?? new Pbkdf2KeyDerivationService();
        _comparator = comparator ?? new SnapshotComparator();
    }

    public async Task<ActiveRepositorySession> CreateRepositoryAsync(
        string rootPath,
        string? password = null,
        string displayName = "ARCHEION Personal Library",
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rootPath);
        Directory.CreateDirectory(rootPath);

        var repoId = Guid.NewGuid();
        var encMode = string.IsNullOrEmpty(password) ? EncryptionMode.None : EncryptionMode.Aes256Gcm;

        byte[]? masterKey = null;
        RecoveryKey? recoveryKey = null;

        var keysDir = Path.Combine(rootPath, "keys");
        Directory.CreateDirectory(keysDir);

        if (encMode == EncryptionMode.Aes256Gcm)
        {
            var keyManager = new KeyEnvelopeManager(_encryptionService, _kdfService);
            var (envelope, derivedMasterKey, generatedRecoveryKey) = keyManager.CreateEnvelope(password!);
            masterKey = derivedMasterKey;
            recoveryKey = generatedRecoveryKey;

            var envelopeJson = KeyEnvelopeManager.SerializeEnvelope(envelope);
            await File.WriteAllTextAsync(Path.Combine(keysDir, "key-envelope.json"), envelopeJson, cancellationToken);
        }

        var dbPath = Path.Combine(rootPath, "database", "library.sqlite");
        _connectionFactory = new SqliteConnectionFactory(dbPath);
        var migrator = new DatabaseMigrator(_connectionFactory);
        migrator.MigrateToLatest();

        _repositoryStore = new RepositoryStore(_connectionFactory);
        _objectStore = new ContentAddressableStore(rootPath, _encryptionService);
        _backupCoordinator = new BackupCoordinator(rootPath, _objectStore, _repositoryStore);
        _restoreCoordinator = new RestoreCoordinator(_objectStore, _repositoryStore);

        var metadata = new RepositoryMetadata
        {
            RepositoryId = repoId,
            FormatVersion = "1.0.0",
            DisplayName = displayName,
            RootPath = rootPath,
            EncryptionMode = encMode,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            LastOpenedAtUtc = DateTimeOffset.UtcNow
        };

        await _repositoryStore.InitializeRepositoryAsync(metadata, cancellationToken);
        var repoDescriptor = JsonSerializer.Serialize(metadata, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(Path.Combine(rootPath, "repository.json"), repoDescriptor, cancellationToken);

        await _repositoryStore.RecordJobEventAsync(new JobEventRecord(
            Guid.NewGuid(), "repo_create", "RepositoryCreate", null, "Completed",
            $"Created repository ({encMode}) at {SanitizePathForLog(rootPath)}", 0, 0, 0, DateTimeOffset.UtcNow), cancellationToken);

        CurrentSession = new ActiveRepositorySession(metadata, masterKey, recoveryKey);
        return CurrentSession;
    }

    public async Task<ActiveRepositorySession> OpenRepositoryAsync(
        string rootPath,
        string? password = null,
        RecoveryKey? recoveryKey = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rootPath);
        var repoDescriptorPath = Path.Combine(rootPath, "repository.json");
        if (!File.Exists(repoDescriptorPath))
        {
            throw new FileNotFoundException("Invalid ARCHEION repository: 'repository.json' not found.", repoDescriptorPath);
        }

        var dbPath = Path.Combine(rootPath, "database", "library.sqlite");
        _connectionFactory = new SqliteConnectionFactory(dbPath);
        var migrator = new DatabaseMigrator(_connectionFactory);
        migrator.MigrateToLatest();

        _repositoryStore = new RepositoryStore(_connectionFactory);
        _objectStore = new ContentAddressableStore(rootPath, _encryptionService);
        _backupCoordinator = new BackupCoordinator(rootPath, _objectStore, _repositoryStore);
        _restoreCoordinator = new RestoreCoordinator(_objectStore, _repositoryStore);

        var metadata = await _repositoryStore.GetRepositoryMetadataAsync(cancellationToken)
            ?? throw new InvalidOperationException("Repository metadata record not found in database.");

        // Keep root_path synced to actual opened folder if moved across drives
        metadata.RootPath = rootPath;

        byte[]? masterKey = null;

        if (metadata.EncryptionMode == EncryptionMode.Aes256Gcm)
        {
            var envelopePath = Path.Combine(rootPath, "keys", "key-envelope.json");
            if (!File.Exists(envelopePath))
            {
                throw new FileNotFoundException("Key envelope file not found for encrypted repository.", envelopePath);
            }

            var envelopeJson = await File.ReadAllTextAsync(envelopePath, cancellationToken);
            var envelope = KeyEnvelopeManager.DeserializeEnvelope(envelopeJson);
            var keyManager = new KeyEnvelopeManager(_encryptionService, _kdfService);

            if (!string.IsNullOrEmpty(password))
            {
                masterKey = keyManager.UnlockWithPassword(envelope, password);
            }
            else if (recoveryKey != null)
            {
                masterKey = keyManager.UnlockWithRecoveryKey(envelope, recoveryKey);
            }
            else
            {
                throw new InvalidOperationException("Encrypted repository requires password or recovery key to unlock.");
            }
        }

        metadata.LastOpenedAtUtc = DateTimeOffset.UtcNow;
        await _repositoryStore.UpdateLastOpenedAsync(metadata.RepositoryId, metadata.LastOpenedAtUtc, cancellationToken);

        CurrentSession = new ActiveRepositorySession(metadata, masterKey, recoveryKey);
        return CurrentSession;
    }

    public void CloseRepository()
    {
        if (CurrentSession?.MasterEncryptionKey != null)
        {
            Array.Clear(CurrentSession.MasterEncryptionKey);
        }
        CurrentSession = null;
        _connectionFactory = null;
        _repositoryStore = null;
        _objectStore = null;
        _backupCoordinator = null;
        _restoreCoordinator = null;
    }

    public async Task<ActiveRepositorySession> RelocateRepositoryAsync(string newRootPath, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        ArgumentNullException.ThrowIfNull(newRootPath);

        var oldRoot = CurrentSession!.Metadata.RootPath;
        if (string.Equals(Path.GetFullPath(oldRoot), Path.GetFullPath(newRootPath), StringComparison.OrdinalIgnoreCase))
        {
            return CurrentSession;
        }

        // Flush SQLite WAL pages into library.sqlite and release pools before copying
        if (_connectionFactory != null)
        {
            await using var checkpointConn = _connectionFactory.CreateConnection();
            await using var walCmd = checkpointConn.CreateCommand();
            walCmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            await walCmd.ExecuteNonQueryAsync(cancellationToken);
        }
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        Directory.CreateDirectory(newRootPath);
        foreach (var dirPath in Directory.GetDirectories(oldRoot, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(oldRoot, dirPath);
            if (rel.StartsWith("staging", StringComparison.OrdinalIgnoreCase)) continue;
            Directory.CreateDirectory(Path.Combine(newRootPath, rel));
        }

        foreach (var filePath in Directory.GetFiles(oldRoot, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(oldRoot, filePath);
            if (rel.StartsWith("staging", StringComparison.OrdinalIgnoreCase)) continue;
            if (rel.EndsWith(".sqlite-wal", StringComparison.OrdinalIgnoreCase) || rel.EndsWith(".sqlite-shm", StringComparison.OrdinalIgnoreCase)) continue;

            var destPath = Path.Combine(newRootPath, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
            File.Copy(filePath, destPath, overwrite: true);
        }

        // Update repository.json in new root
        var updatedMeta = CurrentSession.Metadata with { RootPath = newRootPath, LastOpenedAtUtc = DateTimeOffset.UtcNow };
        await File.WriteAllTextAsync(
            Path.Combine(newRootPath, "repository.json"),
            JsonSerializer.Serialize(updatedMeta, new JsonSerializerOptions { WriteIndented = true }),
            cancellationToken);

        // Open new location & verify
        var keyCopy = CurrentSession.MasterEncryptionKey?.ToArray();
        var recKey = CurrentSession.RecoveryKey;
        var dbPath = Path.Combine(newRootPath, "database", "library.sqlite");
        _connectionFactory = new SqliteConnectionFactory(dbPath);
        new DatabaseMigrator(_connectionFactory).MigrateToLatest();
        _repositoryStore = new RepositoryStore(_connectionFactory);
        _objectStore = new ContentAddressableStore(newRootPath, _encryptionService);
        _backupCoordinator = new BackupCoordinator(newRootPath, _objectStore, _repositoryStore);
        _restoreCoordinator = new RestoreCoordinator(_objectStore, _repositoryStore);

        await _repositoryStore.InitializeRepositoryAsync(updatedMeta, cancellationToken);
        CurrentSession = new ActiveRepositorySession(updatedMeta, keyCopy, recKey);

        var scan = await RunIntegrityScanAsync(cancellationToken);
        if (scan.CorruptedObjectsCount > 0 || scan.MissingObjectsCount > 0)
        {
            throw new InvalidOperationException($"Relocation integrity check found {scan.MissingObjectsCount} missing and {scan.CorruptedObjectsCount} corrupted objects.");
        }

        return CurrentSession;
    }

    public Task<RepositoryStats> GetRepositoryStatsAsync(CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        return _repositoryStore!.GetRepositoryStatsAsync(cancellationToken);
    }

    public async Task<IntegrityScanResult> RunIntegrityScanAsync(CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var sw = Stopwatch.StartNew();
        var allTrackedObjectIds = await _repositoryStore!.GetAllTrackedObjectIdsAsync(cancellationToken);
        int intact = 0;
        int corrupted = 0;
        int missing = 0;
        var discrepancies = new List<string>();

        foreach (var objId in allTrackedObjectIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hash = new ContentHash(objId);

            if (!await _objectStore!.ExistsAsync(hash))
            {
                missing++;
                discrepancies.Add($"Missing object: {objId}");
                continue;
            }

            var isIntact = await _objectStore.VerifyObjectIntegrityAsync(hash, CurrentSession!.MasterEncryptionKey, cancellationToken: cancellationToken);
            if (isIntact)
            {
                intact++;
            }
            else
            {
                corrupted++;
                discrepancies.Add($"Corrupted or checksum mismatch: {objId}");
            }
        }

        sw.Stop();
        var status = (corrupted == 0 && missing == 0) ? "Healthy" : "Degraded";
        await _repositoryStore.RecordJobEventAsync(new JobEventRecord(
            Guid.NewGuid(), $"scan_{Guid.NewGuid():N}"[..14], "IntegrityScan", null, status,
            $"Checked {allTrackedObjectIds.Count} object(s): {intact} intact, {corrupted} corrupted, {missing} missing",
            allTrackedObjectIds.Count, 0, sw.ElapsedMilliseconds, DateTimeOffset.UtcNow), cancellationToken);

        return new IntegrityScanResult(
            ScannedAtUtc: DateTimeOffset.UtcNow,
            TotalObjectsChecked: allTrackedObjectIds.Count,
            IntactObjectsCount: intact,
            CorruptedObjectsCount: corrupted,
            MissingObjectsCount: missing,
            Discrepancies: discrepancies
        );
    }

    public Task<List<DiscoveredEndpointResult>> DiscoverDevicesAsync(CancellationToken cancellationToken = default) =>
        _discoveryService.DiscoverEndpointsAsync(cancellationToken);

    public Task<DiscoveredEndpointResult?> ProbeLanCompanionAsync(
        string host,
        int port = ProtocolConstants.DefaultBridgePort,
        string? clientId = null,
        string? pairingToken = null,
        CancellationToken cancellationToken = default) =>
        _discoveryService.ProbeLanCompanionAsync(host, port, clientId, pairingToken, cancellationToken);

    public async Task<PairingResult> PairBridgeAsync(
        string host,
        int port,
        string pairingPin,
        string clientId,
        string clientName = "ArcheionDesktop",
        CancellationToken cancellationToken = default)
    {
        using var client = new ArcheionBridgeClient();
        if (!await client.ConnectAsync(host, port, cancellationToken))
        {
            return new PairingResult(false, "", $"Could not connect to {host}:{port}");
        }
        return await client.PairAsync(pairingPin, clientId, clientName, cancellationToken);
    }

    public async Task<Dictionary<string, bool>> ProbeLivePermissionsAsync(
        DiscoveredEndpointResult endpoint,
        string? clientId = null,
        string? pairingToken = null,
        CancellationToken cancellationToken = default)
    {
        var perms = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (endpoint.Transport == TransportType.Adb && !string.IsNullOrWhiteSpace(endpoint.Serial))
            {
                await _adbClient.ForwardPortAsync(endpoint.Serial, ProtocolConstants.DefaultBridgePort, ProtocolConstants.DefaultBridgePort, cancellationToken);
            }

            var host = endpoint.Host ?? "127.0.0.1";
            var port = endpoint.Port > 0 ? endpoint.Port : ProtocolConstants.DefaultBridgePort;

            using var bridge = new ArcheionBridgeClient();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(3));

            if (await bridge.ConnectAsync(host, port, timeoutCts.Token))
            {
                var hs = await bridge.HandshakeAsync("ArcheionDesktop", "1.0.0", clientId, pairingToken, timeoutCts.Token);
                if (hs.Accepted)
                {
                    var report = await bridge.QueryCapabilitiesAsync(timeoutCts.Token);
                    foreach (var kv in report.GrantedPermissions)
                    {
                        perms[kv.Key] = kv.Value;
                    }
                    return perms;
                }
            }
        }
        catch { /* fallback to ADB dumpsys below */ }

        if (!string.IsNullOrWhiteSpace(endpoint.Serial) && _adbClient.IsAdbAvailable())
        {
            var dumpsysPerms = await _adbClient.ProbePackagePermissionsAsync(endpoint.Serial, "org.archeion.companion", cancellationToken);
            foreach (var kv in dumpsysPerms)
            {
                perms[kv.Key] = kv.Value;
            }
        }

        return perms;
    }

    public Task<bool> ForwardBridgePortAsync(string serial, int port = ProtocolConstants.DefaultBridgePort, CancellationToken cancellationToken = default) =>
        _adbClient.ForwardPortAsync(serial, port, port, cancellationToken);

    public async Task<(bool Success, string Message)> InstallAndLaunchCompanionAsync(string serial, string apkPath, CancellationToken cancellationToken = default)
    {
        if (!_adbClient.IsAdbAvailable()) return (false, "ADB executable not found.");
        if (!File.Exists(apkPath)) return (false, $"Companion APK not found at: {apkPath}");

        var (installed, output) = await _adbClient.InstallApkAsync(serial, apkPath, cancellationToken);
        if (!installed) return (false, $"APK install failed: {output}");

        await _adbClient.ForwardPortAsync(serial, ProtocolConstants.DefaultBridgePort, ProtocolConstants.DefaultBridgePort, cancellationToken);
        await _adbClient.LaunchActivityAsync(serial, "org.archeion.companion/.MainActivity", cancellationToken);
        return (true, "ARCHEION Companion installed and launched on device.");
    }

    public async Task<DeviceRecord> RegisterDeviceFromEndpointAsync(DiscoveredEndpointResult endpoint, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var device = await _discoveryService.ResolveDeviceIdentityAsync(endpoint, cancellationToken);
        await _repositoryStore!.RegisterOrUpdateDeviceAsync(device, cancellationToken);
        return device;
    }

    public async Task RegisterDeviceAsync(DeviceRecord device, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        ArgumentNullException.ThrowIfNull(device);
        await _repositoryStore!.RegisterOrUpdateDeviceAsync(device, cancellationToken);
    }

    public Task<List<DeviceRecord>> GetRegisteredDevicesAsync(bool includeArchived = false, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        return _repositoryStore!.GetAllDevicesAsync(includeArchived, cancellationToken);
    }

    public Task UpdateDeviceProfileAsync(Guid deviceId, string displayName, string? notes, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        return _repositoryStore!.UpdateDeviceProfileAsync(deviceId, displayName, notes, cancellationToken);
    }

    public Task RemoveDeviceFromRegistryAsync(Guid deviceId, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        return _repositoryStore!.ArchiveDeviceAsync(deviceId, cancellationToken);
    }

    public async Task<CapabilityAssessment> AuditDeviceCapabilitiesAsync(
        Guid deviceId,
        Dictionary<string, bool>? livePermissions = null,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var device = await _repositoryStore!.GetDeviceAsync(deviceId, cancellationToken)
            ?? throw new ArgumentException($"Device {deviceId} not found.", nameof(deviceId));

        var assessment = _capabilityEvaluator.Evaluate(device, livePermissions);
        await _repositoryStore.SaveCapabilityAssessmentAsync(assessment, cancellationToken);
        return assessment;
    }

    public async Task<BackupPlan> CreateBackupPlanAsync(
        Guid deviceId,
        List<BackupCategory> categories,
        List<string>? customFolders = null,
        List<string>? exclusions = null,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var device = await _repositoryStore!.GetDeviceAsync(deviceId, cancellationToken)
            ?? throw new ArgumentException($"Device {deviceId} not found.", nameof(deviceId));

        var priorSnapshots = await _repositoryStore.GetSnapshotsForDeviceAsync(device.Id, cancellationToken);
        var latestParent = priorSnapshots.FirstOrDefault(s => s.State == SnapshotState.Completed || s.State == SnapshotState.Partial);

        return new BackupPlan
        {
            DeviceId = device.Id,
            RepositoryId = CurrentSession!.Metadata.RepositoryId,
            ParentSnapshotId = latestParent?.Id,
            SelectedCategories = categories.ToHashSet(),
            CustomFolders = customFolders ?? new List<string>(),
            Exclusions = exclusions ?? new List<string>()
        };
    }

    public async Task<SnapshotRecord> ExecuteBackupAsync(
        BackupPlan plan,
        IBackupDataSource dataSource,
        IProgress<BackupProgressReport>? progress = null,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var sw = Stopwatch.StartNew();
        try
        {
            var snapshot = await _backupCoordinator!.ExecuteBackupAsync(
                plan,
                dataSource,
                CurrentSession!.MasterEncryptionKey,
                progress,
                cancellationToken);

            sw.Stop();
            await _repositoryStore!.RecordJobEventAsync(new JobEventRecord(
                Guid.NewGuid(), plan.PlanId.ToString("N")[..12], "Backup", plan.DeviceId,
                snapshot.State.ToString(),
                $"Snapshot {snapshot.Id:D} ({snapshot.TotalItems} items, {snapshot.TotalBytes} bytes)",
                snapshot.TotalItems, snapshot.TotalBytes, sw.ElapsedMilliseconds, DateTimeOffset.UtcNow), cancellationToken);

            return snapshot;
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            await _repositoryStore!.RecordJobEventAsync(new JobEventRecord(
                Guid.NewGuid(), plan.PlanId.ToString("N")[..12], "Backup", plan.DeviceId,
                "Cancelled", "Backup cancelled by user.", 0, 0, sw.ElapsedMilliseconds, DateTimeOffset.UtcNow), CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            sw.Stop();
            await _repositoryStore!.RecordJobEventAsync(new JobEventRecord(
                Guid.NewGuid(), plan.PlanId.ToString("N")[..12], "Backup", plan.DeviceId,
                "Failed", $"Backup failed: {ex.Message}", 0, 0, sw.ElapsedMilliseconds, DateTimeOffset.UtcNow), CancellationToken.None);
            throw;
        }
    }

    public async Task<SnapshotRecord> ExecuteDeviceBackupAsync(
        Guid deviceId,
        DiscoveredEndpointResult endpoint,
        List<BackupCategory> categories,
        BackupTransportMode transportMode = BackupTransportMode.Auto,
        List<string>? customFolders = null,
        List<string>? exclusions = null,
        string? clientId = null,
        string? pairingToken = null,
        IProgress<BackupProgressReport>? progress = null,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var plan = await CreateBackupPlanAsync(deviceId, categories, customFolders, exclusions, cancellationToken);
        var stagingRoot = Path.Combine(CurrentSession!.Metadata.RootPath, "staging");

        using var dataSource = new BridgeAndAdbBackupDataSource(
            _adbClient,
            endpoint.Serial,
            endpoint.Host ?? "127.0.0.1",
            endpoint.Port > 0 ? endpoint.Port : ProtocolConstants.DefaultBridgePort,
            transportMode,
            clientId,
            pairingToken,
            stagingRoot,
            progress);

        return await ExecuteBackupAsync(plan, dataSource, progress, cancellationToken);
    }

    public Task<List<SnapshotRecord>> GetSnapshotsAsync(Guid deviceId, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        return _repositoryStore!.GetSnapshotsForDeviceAsync(deviceId, cancellationToken);
    }

    public Task<List<SnapshotRecord>> GetAllSnapshotsAsync(CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        return _repositoryStore!.GetAllSnapshotsAsync(cancellationToken);
    }

    public Task<SnapshotRecord?> GetSnapshotAsync(Guid snapshotId, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        return _repositoryStore!.GetSnapshotAsync(snapshotId, cancellationToken);
    }

    public async Task<bool> VerifySnapshotAsync(Guid snapshotId, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var snapshot = await _repositoryStore!.GetSnapshotAsync(snapshotId, cancellationToken)
            ?? throw new ArgumentException($"Snapshot {snapshotId} not found.", nameof(snapshotId));

        bool allOk = true;
        foreach (var item in snapshot.Items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hash = new ContentHash(item.ObjectId);
            if (!await _objectStore!.VerifyObjectIntegrityAsync(hash, CurrentSession!.MasterEncryptionKey, cancellationToken: cancellationToken))
            {
                allOk = false;
                break;
            }
        }

        if (allOk && !string.IsNullOrEmpty(snapshot.ManifestObjectId))
        {
            var mHash = new ContentHash(snapshot.ManifestObjectId);
            allOk = await _objectStore!.VerifyObjectIntegrityAsync(mHash, CurrentSession!.MasterEncryptionKey, cancellationToken: cancellationToken);
        }

        await _repositoryStore.UpdateSnapshotVerificationAsync(snapshotId, allOk ? VerificationStatus.Verified : VerificationStatus.Corrupted, cancellationToken);
        await _repositoryStore.RecordJobEventAsync(new JobEventRecord(
            Guid.NewGuid(), snapshotId.ToString("N")[..12], "VerifySnapshot", snapshot.DeviceId,
            allOk ? "Verified" : "Corrupted",
            allOk ? $"Snapshot verified ({snapshot.Items.Count} objects intact)." : "Snapshot verification detected discrepancies.",
            snapshot.Items.Count, snapshot.TotalBytes, 0, DateTimeOffset.UtcNow), cancellationToken);

        return allOk;
    }

    public async Task<int> DeleteSnapshotAsync(Guid snapshotId, bool collectGarbage = true, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var snapshot = await _repositoryStore!.GetSnapshotAsync(snapshotId, cancellationToken);
        if (snapshot == null) return 0;

        var unreferenced = await _repositoryStore.DeleteSnapshotAndDereferenceObjectsAsync(snapshotId, cancellationToken);

        var snapshotDir = Path.Combine(CurrentSession!.Metadata.RootPath, "devices", snapshot.DeviceId.ToString(), "snapshots", snapshotId.ToString());
        if (Directory.Exists(snapshotDir))
        {
            try { Directory.Delete(snapshotDir, recursive: true); } catch { /* best effort */ }
        }

        int deletedObjects = 0;
        if (collectGarbage && unreferenced.Count > 0)
        {
            deletedObjects = await CleanupGarbageObjectsInternalAsync(unreferenced, cancellationToken);
        }

        await _repositoryStore.RecordJobEventAsync(new JobEventRecord(
            Guid.NewGuid(), snapshotId.ToString("N")[..12], "DeleteSnapshot", snapshot.DeviceId,
            "Completed", $"Deleted snapshot {snapshotId:D}; garbage collected {deletedObjects} unreferenced object(s).",
            0, 0, 0, DateTimeOffset.UtcNow), cancellationToken);

        return deletedObjects;
    }

    public async Task<int> ApplyRetentionPolicyAsync(Guid deviceId, int maxSnapshotsToKeep, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        if (maxSnapshotsToKeep < 1) throw new ArgumentException("Retention must keep at least 1 snapshot.", nameof(maxSnapshotsToKeep));

        var snapshots = await _repositoryStore!.GetSnapshotsForDeviceAsync(deviceId, cancellationToken);
        if (snapshots.Count <= maxSnapshotsToKeep) return 0;

        // Keep newest N; delete older ones
        var toDelete = snapshots.OrderByDescending(s => s.CreatedAtUtc).Skip(maxSnapshotsToKeep).ToList();
        foreach (var old in toDelete)
        {
            await DeleteSnapshotAsync(old.Id, collectGarbage: true, cancellationToken);
        }
        return toDelete.Count;
    }

    public async Task<int> CleanupGarbageObjectsAsync(CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var unreferenced = await _repositoryStore!.GetUnreferencedObjectIdsAsync(cancellationToken);
        return await CleanupGarbageObjectsInternalAsync(unreferenced, cancellationToken);
    }

    private async Task<int> CleanupGarbageObjectsInternalAsync(List<string> unreferencedObjectIds, CancellationToken cancellationToken)
    {
        int removed = 0;
        foreach (var objId in unreferencedObjectIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var hash = new ContentHash(objId);
                await _objectStore!.DeleteObjectAsync(hash);
            }
            catch { /* ignore invalid or already deleted */ }
            await _repositoryStore!.DeleteObjectRecordAsync(objId, cancellationToken);
            removed++;
        }
        return removed;
    }

    public async Task<PortableExportResult> ExportPortableSnapshotAsync(Guid snapshotId, string destinationDirectory, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var snapshot = await _repositoryStore!.GetSnapshotAsync(snapshotId, cancellationToken)
            ?? throw new ArgumentException($"Snapshot {snapshotId} not found.", nameof(snapshotId));
        var device = await _repositoryStore.GetDeviceAsync(snapshot.DeviceId, cancellationToken);

        var bundleDir = Path.Combine(destinationDirectory, $"ARCHEION_PORTABLE_{snapshot.Id:N}");
        var objectsOutDir = Path.Combine(bundleDir, "objects");
        Directory.CreateDirectory(objectsOutDir);

        // Export decrypted portable payload objects so the archive is self-contained and verified (or raw if unencrypted)
        var manifestItems = new List<ManifestItemDto>();
        long exportedBytes = 0;

        foreach (var item in snapshot.Items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hash = new ContentHash(item.ObjectId);
            var objDest = Path.Combine(objectsOutDir, hash.Value[..2], hash.Value);
            Directory.CreateDirectory(Path.GetDirectoryName(objDest)!);

            if (!File.Exists(objDest))
            {
                await using var src = await _objectStore!.GetAsync(hash, CurrentSession!.MasterEncryptionKey, cancellationToken: cancellationToken);
                await using var dst = new FileStream(objDest, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, useAsync: true);
                await src.CopyToAsync(dst, cancellationToken);
                dst.Position = 0;
                var checkHash = await ContentHash.ComputeAsync(dst, cancellationToken);
                if (checkHash != hash)
                {
                    throw new CryptographicException($"Portable export verification failed for {item.LogicalPath}.");
                }
            }

            exportedBytes += item.SizeBytes;
            manifestItems.Add(new ManifestItemDto
            {
                Id = item.Id,
                Category = item.Category,
                LogicalPath = item.LogicalPath,
                ObjectId = item.ObjectId,
                SizeBytes = item.SizeBytes,
                Sha256 = item.Sha256,
                SourceProvider = item.SourceProvider,
                LastModifiedUtc = item.LastModifiedUtc
            });
        }

        var portableManifest = new SnapshotManifestDto
        {
            SchemaVersion = "1.0.0",
            SnapshotId = snapshot.Id,
            DeviceId = snapshot.DeviceId,
            RepositoryId = snapshot.RepositoryId,
            ParentSnapshotId = snapshot.ParentSnapshotId,
            CreatedAtUtc = snapshot.CreatedAtUtc,
            State = snapshot.State,
            TotalBytes = snapshot.TotalBytes,
            TotalItems = snapshot.TotalItems,
            Categories = snapshot.Items.Select(i => i.Category).Distinct().ToList(),
            Items = manifestItems
        };

        await File.WriteAllTextAsync(
            Path.Combine(bundleDir, "manifest.json"),
            JsonSerializer.Serialize(portableManifest, new JsonSerializerOptions { WriteIndented = true }),
            cancellationToken);

        if (device != null)
        {
            var deviceProfile = new DeviceProfileDto
            {
                DeviceId = device.Id,
                DisplayName = device.DisplayName,
                Manufacturer = device.Manufacturer,
                Brand = device.Brand,
                Model = device.Model,
                ModelCode = device.ModelCode,
                Product = device.Product,
                Codename = device.Codename,
                AndroidVersion = device.AndroidVersion,
                ApiLevel = device.ApiLevel,
                BuildFingerprint = device.BuildFingerprint,
                SecurityPatch = device.SecurityPatch,
                FirstSeenUtc = device.FirstSeenUtc,
                LastSeenUtc = device.LastSeenUtc
            };
            await File.WriteAllTextAsync(
                Path.Combine(bundleDir, "device-profile.json"),
                JsonSerializer.Serialize(deviceProfile, new JsonSerializerOptions { WriteIndented = true }),
                cancellationToken);
        }

        var descriptor = new
        {
            format = "ARCHEION-PORTABLE-SNAPSHOT-1.0",
            isStandalone = true,
            exportedAtUtc = DateTimeOffset.UtcNow,
            payloadEncryption = "Plaintext-Verified"
        };
        await File.WriteAllTextAsync(
            Path.Combine(bundleDir, "portable.json"),
            JsonSerializer.Serialize(descriptor, new JsonSerializerOptions { WriteIndented = true }),
            cancellationToken);

        return new PortableExportResult(snapshot.Id, bundleDir, manifestItems.Count, exportedBytes, false);
    }

    public async Task<PortableImportResult> ImportPortableSnapshotAsync(string sourceDirectory, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var manifestPath = Path.Combine(sourceDirectory, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            throw new FileNotFoundException("Portable snapshot manifest.json not found.", manifestPath);
        }

        var manifestJson = await File.ReadAllTextAsync(manifestPath, cancellationToken);
        var manifest = JsonSerializer.Deserialize<SnapshotManifestDto>(manifestJson)
            ?? throw new InvalidOperationException("Failed to deserialize portable manifest.json.");

        // Check duplicate snapshot
        var existing = await _repositoryStore!.GetSnapshotAsync(manifest.SnapshotId, cancellationToken);
        if (existing != null)
        {
            throw new InvalidOperationException($"Snapshot {manifest.SnapshotId} already exists in this repository. Will not overwrite.");
        }

        // Register device if missing
        var device = await _repositoryStore.GetDeviceAsync(manifest.DeviceId, cancellationToken);
        if (device == null)
        {
            var profilePath = Path.Combine(sourceDirectory, "device-profile.json");
            if (File.Exists(profilePath))
            {
                var dto = JsonSerializer.Deserialize<DeviceProfileDto>(await File.ReadAllTextAsync(profilePath, cancellationToken));
                if (dto != null)
                {
                    device = new DeviceRecord
                    {
                        Id = dto.DeviceId,
                        DisplayName = dto.DisplayName,
                        Manufacturer = dto.Manufacturer,
                        Brand = dto.Brand,
                        Model = dto.Model,
                        ModelCode = dto.ModelCode,
                        Product = dto.Product,
                        Codename = dto.Codename,
                        AndroidVersion = dto.AndroidVersion,
                        ApiLevel = dto.ApiLevel,
                        BuildFingerprint = dto.BuildFingerprint,
                        SecurityPatch = dto.SecurityPatch,
                        FirstSeenUtc = dto.FirstSeenUtc,
                        LastSeenUtc = dto.LastSeenUtc,
                        State = DeviceState.Disconnected
                    };
                }
            }
            device ??= new DeviceRecord { Id = manifest.DeviceId, DisplayName = "Imported Device", Model = "Portable Import", State = DeviceState.Disconnected };
            await _repositoryStore.RegisterOrUpdateDeviceAsync(device, cancellationToken);
        }

        var jobId = $"import_{Guid.NewGuid():N}";
        var importedItems = new List<BackupItemRecord>();
        int verifiedCount = 0;

        foreach (var item in manifest.Items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Validate logical path against traversal
            var safePath = new StoragePath(item.LogicalPath);
            var expectedHash = new ContentHash(item.ObjectId);
            var srcObjPath = Path.Combine(sourceDirectory, "objects", expectedHash.Value[..2], expectedHash.Value);
            if (!File.Exists(srcObjPath))
            {
                throw new FileNotFoundException($"Portable object missing: {expectedHash.Value}", srcObjPath);
            }

            await using var srcStream = new FileStream(srcObjPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            var storedHash = await _objectStore!.PutAsync(srcStream, jobId, CurrentSession!.MasterEncryptionKey, cancellationToken: cancellationToken);
            if (storedHash != expectedHash)
            {
                throw new CryptographicException($"Portable import integrity mismatch on {item.LogicalPath}: expected {expectedHash}, computed {storedHash}.");
            }

            await _repositoryStore.RecordObjectReferenceAsync(storedHash.Value, item.SizeBytes, CurrentSession.Metadata.EncryptionMode, cancellationToken);
            verifiedCount++;

            importedItems.Add(new BackupItemRecord
            {
                Id = item.Id,
                SnapshotId = manifest.SnapshotId,
                Category = item.Category,
                LogicalPath = safePath.NormalizedPath,
                ObjectId = storedHash.Value,
                SizeBytes = item.SizeBytes,
                Sha256 = item.Sha256,
                SourceProvider = item.SourceProvider,
                LastModifiedUtc = item.LastModifiedUtc
            });
        }

        // Store manifest object
        using var mStream = new MemoryStream(Encoding.UTF8.GetBytes(manifestJson));
        var manifestHash = await _objectStore!.PutAsync(mStream, jobId, CurrentSession!.MasterEncryptionKey, cancellationToken: cancellationToken);
        await _repositoryStore.RecordObjectReferenceAsync(manifestHash.Value, mStream.Length, CurrentSession.Metadata.EncryptionMode, cancellationToken);

        var snapshotRecord = new SnapshotRecord
        {
            Id = manifest.SnapshotId,
            DeviceId = manifest.DeviceId,
            RepositoryId = CurrentSession.Metadata.RepositoryId,
            ParentSnapshotId = manifest.ParentSnapshotId,
            CreatedAtUtc = manifest.CreatedAtUtc,
            State = manifest.State,
            TotalBytes = manifest.TotalBytes,
            TotalItems = importedItems.Count,
            ManifestObjectId = manifestHash.Value,
            VerificationStatus = VerificationStatus.Verified,
            Items = importedItems
        };
        await _repositoryStore.SaveSnapshotAsync(snapshotRecord, cancellationToken);
        await _objectStore.CleanupStagingAsync(jobId);

        return new PortableImportResult(snapshotRecord.Id, snapshotRecord.DeviceId, importedItems.Count, snapshotRecord.TotalBytes, verifiedCount);
    }

    public async Task<List<BackupItemRecord>> BrowseSnapshotItemsAsync(
        Guid snapshotId,
        BackupCategory? categoryFilter = null,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var items = await _repositoryStore!.GetBackupItemsAsync(snapshotId, cancellationToken);

        if (categoryFilter.HasValue)
        {
            items = items.Where(i => i.Category == categoryFilter.Value).ToList();
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            items = items.Where(i => i.LogicalPath.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return items;
    }

    public async Task<byte[]> ReadItemPreviewBytesAsync(Guid snapshotId, Guid itemId, int maxBytes = 262144, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var items = await _repositoryStore!.GetBackupItemsAsync(snapshotId, cancellationToken);
        var item = items.FirstOrDefault(i => i.Id == itemId)
            ?? throw new ArgumentException($"Item {itemId} not found in snapshot {snapshotId}.", nameof(itemId));

        var objectHash = new ContentHash(item.ObjectId);
        await using var stream = await _objectStore!.GetAsync(objectHash, CurrentSession!.MasterEncryptionKey, cancellationToken: cancellationToken);
        var toRead = (int)Math.Min(maxBytes, stream.Length);
        var buf = new byte[toRead];
        int totalRead = 0;
        while (totalRead < toRead)
        {
            int r = await stream.ReadAsync(buf.AsMemory(totalRead, toRead - totalRead), cancellationToken);
            if (r == 0) break;
            totalRead += r;
        }
        return totalRead == buf.Length ? buf : buf[..totalRead];
    }

    public async Task<bool> ExportItemToFileAsync(
        Guid snapshotId,
        Guid itemId,
        string destinationFilePath,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var items = await _repositoryStore!.GetBackupItemsAsync(snapshotId, cancellationToken);
        var item = items.FirstOrDefault(i => i.Id == itemId)
            ?? throw new ArgumentException($"Item {itemId} not found in snapshot {snapshotId}.", nameof(itemId));

        var dir = Path.GetDirectoryName(destinationFilePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var objectHash = new ContentHash(item.ObjectId);
        await using var sourceStream = await _objectStore!.GetAsync(objectHash, CurrentSession!.MasterEncryptionKey, cancellationToken: cancellationToken);
        await using var destStream = new FileStream(destinationFilePath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, useAsync: true);

        await sourceStream.CopyToAsync(destStream, cancellationToken);

        destStream.Position = 0;
        var computedHash = await ContentHash.ComputeAsync(destStream, cancellationToken);
        return computedHash.Value == item.Sha256;
    }

    public async Task<RestorePlan> BuildRestorePlanAsync(
        Guid snapshotId,
        List<Guid>? itemIds,
        string destinationDir,
        RestoreConflictAction conflictAction = RestoreConflictAction.Skip,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var snapshot = await _repositoryStore!.GetSnapshotAsync(snapshotId, cancellationToken)
            ?? throw new ArgumentException($"Snapshot {snapshotId} not found.", nameof(snapshotId));

        return await _restoreCoordinator!.BuildRestorePlanAsync(snapshot, itemIds, destinationDir, conflictAction, cancellationToken);
    }

    public async Task<RestoreExecutionResult> ExecuteRestoreAsync(
        RestorePlan plan,
        IProgress<RestoreProgressReport>? progress = null,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var result = await _restoreCoordinator!.ExecuteRestoreAsync(
            plan,
            CurrentSession!.MasterEncryptionKey,
            progress,
            cancellationToken);

        await _repositoryStore!.RecordJobEventAsync(new JobEventRecord(
            Guid.NewGuid(), plan.PlanId.ToString("N")[..12], "RestoreLocal", null,
            result.FailedCount == 0 ? "Completed" : "Partial",
            $"Restored {result.RestoredCount} item(s) ({result.SkippedCount} skipped, {result.FailedCount} failed) to {SanitizePathForLog(plan.DestinationDirectory)}",
            result.RestoredCount, result.RestoredBytes, 0, DateTimeOffset.UtcNow), cancellationToken);

        return result;
    }

    public async Task<BridgeRestoreResult> ExecuteDeviceRestoreAsync(
        Guid snapshotId,
        List<Guid>? itemIds,
        DiscoveredEndpointResult targetEndpoint,
        RestoreConflictAction conflictAction = RestoreConflictAction.Skip,
        string? clientId = null,
        string? pairingToken = null,
        IProgress<RestoreProgressReport>? progress = null,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var snapshot = await _repositoryStore!.GetSnapshotAsync(snapshotId, cancellationToken)
            ?? throw new ArgumentException($"Snapshot {snapshotId} not found.", nameof(snapshotId));

        var selectedItems = itemIds == null || itemIds.Count == 0
            ? snapshot.Items
            : snapshot.Items.Where(i => itemIds.Contains(i.Id)).ToList();

        if (selectedItems.Count == 0)
        {
            return new BridgeRestoreResult(false, 0, 0, 0, "No items selected for restore.");
        }

        if (targetEndpoint.Transport == TransportType.Adb && !string.IsNullOrWhiteSpace(targetEndpoint.Serial))
        {
            await _adbClient.ForwardPortAsync(targetEndpoint.Serial, ProtocolConstants.DefaultBridgePort, ProtocolConstants.DefaultBridgePort, cancellationToken);
        }

        var host = targetEndpoint.Host ?? "127.0.0.1";
        var port = targetEndpoint.Port > 0 ? targetEndpoint.Port : ProtocolConstants.DefaultBridgePort;

        using var bridge = new ArcheionBridgeClient();
        if (await bridge.ConnectAsync(host, port, cancellationToken))
        {
            var hs = await bridge.HandshakeAsync("ArcheionDesktop", "1.0.0", clientId, pairingToken, cancellationToken);
            if (!hs.Accepted)
            {
                return new BridgeRestoreResult(false, 0, 0, selectedItems.Count,
                    hs.PairingRequired ? "Device requires pairing PIN before restore." : "Companion handshake rejected.");
            }

            var streamItems = selectedItems.Select(item => new RestoreStreamItem(
                Category: item.Category.ToString(),
                LogicalPath: item.LogicalPath,
                Sha256: item.Sha256,
                OpenStreamAsync: ct => _objectStore!.GetAsync(new ContentHash(item.ObjectId), CurrentSession!.MasterEncryptionKey, cancellationToken: ct),
                SizeBytes: item.SizeBytes)).ToList();

            var bridgeProgress = new Progress<TransferProgressUpdate>(u =>
            {
                progress?.Report(new RestoreProgressReport(u.CurrentItem, (int)u.ProcessedItems, selectedItems.Count, u.ProcessedBytes));
            });

            var res = await bridge.RestoreItemsAsync(streamItems, conflictAction.ToString(), bridgeProgress, cancellationToken);

            await _repositoryStore.RecordJobEventAsync(new JobEventRecord(
                Guid.NewGuid(), snapshotId.ToString("N")[..12], "RestoreToDevice", snapshot.DeviceId,
                res.Success ? "Completed" : "Partial",
                res.Message, res.RestoredItems, selectedItems.Sum(i => i.SizeBytes), 0, DateTimeOffset.UtcNow), cancellationToken);

            return res;
        }

        // ADB fallback push for files into /sdcard/Download/Archeion_Restored/<path>
        if (!string.IsNullOrWhiteSpace(targetEndpoint.Serial) && _adbClient.IsAdbAvailable())
        {
            int restored = 0, failed = 0;
            var tempStage = Path.Combine(CurrentSession!.Metadata.RootPath, "staging", $"restore_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempStage);
            try
            {
                for (int idx = 0; idx < selectedItems.Count; idx++)
                {
                    var item = selectedItems[idx];
                    progress?.Report(new RestoreProgressReport(item.LogicalPath, idx, selectedItems.Count, 0));
                    var tempLocal = Path.Combine(tempStage, Path.GetFileName(item.LogicalPath));
                    await ExportItemToFileAsync(snapshotId, item.Id, tempLocal, cancellationToken);
                    var remoteDest = $"/sdcard/Download/Archeion_Restored/{item.LogicalPath.TrimStart('/')}";
                    if (await _adbClient.PushFileAsync(targetEndpoint.Serial, tempLocal, remoteDest, cancellationToken))
                        restored++;
                    else
                        failed++;
                }
                return new BridgeRestoreResult(failed == 0, restored, 0, failed, $"Pushed {restored} file(s) to /sdcard/Download/Archeion_Restored/ via ADB.");
            }
            finally
            {
                try { Directory.Delete(tempStage, true); } catch { }
            }
        }

        return new BridgeRestoreResult(false, 0, 0, selectedItems.Count, "Target Android device bridge is not reachable.");
    }

    public async Task<SnapshotDiffResult> CompareSnapshotsAsync(
        Guid baseSnapshotId,
        Guid targetSnapshotId,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        var baseSnap = await _repositoryStore!.GetSnapshotAsync(baseSnapshotId, cancellationToken)
            ?? throw new ArgumentException($"Base snapshot {baseSnapshotId} not found.", nameof(baseSnapshotId));

        var targetSnap = await _repositoryStore.GetSnapshotAsync(targetSnapshotId, cancellationToken)
            ?? throw new ArgumentException($"Target snapshot {targetSnapshotId} not found.", nameof(targetSnapshotId));

        return _comparator.Compare(baseSnap, targetSnap);
    }

    public Task<int> CleanupStagingAsync(string jobId = "*", CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        return _objectStore?.CleanupStagingAsync(jobId) ?? Task.FromResult(0);
    }

    public Task<List<JobEventRecord>> GetJobEventsAsync(int limit = 100, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        return _repositoryStore!.GetJobEventsAsync(limit, cancellationToken);
    }

    public async Task<string> ExportDiagnosticBundleAsync(string destinationDirectory, CancellationToken cancellationToken = default)
    {
        EnsureSessionOpen();
        Directory.CreateDirectory(destinationDirectory);
        var filePath = Path.Combine(destinationDirectory, $"archeion_diagnostics_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss}.json");

        var stats = await _repositoryStore!.GetRepositoryStatsAsync(cancellationToken);
        var events = await _repositoryStore.GetJobEventsAsync(50, cancellationToken);
        var devices = await _repositoryStore.GetAllDevicesAsync(includeArchived: false, cancellationToken);

        var bundle = new
        {
            generatedAtUtc = DateTimeOffset.UtcNow,
            appVersion = "1.0.0",
            osDescription = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            adbAvailable = _adbClient.IsAdbAvailable(),
            repository = new
            {
                id = CurrentSession!.Metadata.RepositoryId,
                formatVersion = CurrentSession.Metadata.FormatVersion,
                encryptionMode = CurrentSession.Metadata.EncryptionMode.ToString(),
                stats
            },
            devices = devices.Select(d => new
            {
                d.Id,
                d.Manufacturer,
                d.Model,
                d.AndroidVersion,
                d.ApiLevel,
                d.State,
                d.LastSeenUtc
            }),
            recentEvents = events
        };

        await File.WriteAllTextAsync(filePath, JsonSerializer.Serialize(bundle, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
        return filePath;
    }

    private static string SanitizePathForLog(string path)
    {
        var user = Environment.UserName;
        return string.IsNullOrEmpty(user) ? path : path.Replace(user, "<user>", StringComparison.OrdinalIgnoreCase);
    }

    private void EnsureSessionOpen()
    {
        if (CurrentSession == null || _repositoryStore == null || _objectStore == null)
        {
            throw new InvalidOperationException("No repository session is currently open. Please create or open a repository first.");
        }
    }
}

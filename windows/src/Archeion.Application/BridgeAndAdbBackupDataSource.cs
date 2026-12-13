using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Archeion.Adb;
using Archeion.BackupEngine;
using Archeion.Contracts;
using Archeion.Domain.Entities;

namespace Archeion.Application;

public enum BackupTransportMode
{
    Auto = 0,
    CompanionBridgeOnly = 1,
    AdbDirectOnly = 2
}

public sealed class BridgeAndAdbBackupDataSource : IBackupDataSource, IDisposable
{
    private readonly IAdbClient _adbClient;
    private readonly string? _serial;
    private readonly string _bridgeHost;
    private readonly int _bridgePort;
    private readonly BackupTransportMode _transportMode;
    private readonly string? _clientId;
    private readonly string? _pairingToken;
    private readonly string _stagingDir;
    private readonly Dictionary<string, string> _stagedFilesByLogicalPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly IProgress<BackupProgressReport>? _liveBridgeProgress;

    public List<string> DiagnosticsWarnings { get; } = new();
    public string UsedTransportDescription { get; private set; } = "Pending";

    public BridgeAndAdbBackupDataSource(
        IAdbClient adbClient,
        string? serial,
        string bridgeHost = "127.0.0.1",
        int bridgePort = ProtocolConstants.DefaultBridgePort,
        BackupTransportMode transportMode = BackupTransportMode.Auto,
        string? clientId = null,
        string? pairingToken = null,
        string? stagingRoot = null,
        IProgress<BackupProgressReport>? liveBridgeProgress = null)
    {
        _adbClient = adbClient ?? throw new ArgumentNullException(nameof(adbClient));
        _serial = serial;
        _bridgeHost = string.IsNullOrWhiteSpace(bridgeHost) ? "127.0.0.1" : bridgeHost;
        _bridgePort = bridgePort;
        _transportMode = transportMode;
        _clientId = clientId;
        _pairingToken = pairingToken;
        _liveBridgeProgress = liveBridgeProgress;

        var baseStaging = stagingRoot ?? Path.Combine(Path.GetTempPath(), "ArcheionSourceStaging");
        _stagingDir = Path.Combine(baseStaging, $"src_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_stagingDir);
    }

    public async Task<List<SourceItemDescriptor>> EnumerateItemsAsync(BackupPlan plan, CancellationToken cancellationToken = default)
    {
        var items = new List<SourceItemDescriptor>();
        var coveredCategories = new HashSet<BackupCategory>();

        // 1. Try Companion Bridge first (for Auto or CompanionBridgeOnly)
        if (_transportMode != BackupTransportMode.AdbDirectOnly)
        {
            bool forwarded = false;
            if (!string.IsNullOrWhiteSpace(_serial) && _bridgeHost == "127.0.0.1" && _adbClient.IsAdbAvailable())
            {
                forwarded = await _adbClient.ForwardPortAsync(_serial, _bridgePort, _bridgePort, cancellationToken);
            }

            using var bridge = new ArcheionBridgeClient();
            bool connected = false;
            try
            {
                using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                connectCts.CancelAfter(TimeSpan.FromSeconds(3));
                connected = await bridge.ConnectAsync(_bridgeHost, _bridgePort, connectCts.Token);
            }
            catch (Exception ex)
            {
                DiagnosticsWarnings.Add($"Companion bridge unreachable on {_bridgeHost}:{_bridgePort} ({ex.Message}).");
            }

            if (connected)
            {
                var hs = await bridge.HandshakeAsync("ArcheionDesktop", "1.0.0", _clientId, _pairingToken, cancellationToken);
                if (!hs.Accepted)
                {
                    if (_transportMode == BackupTransportMode.CompanionBridgeOnly)
                    {
                        throw new InvalidOperationException(hs.PairingRequired
                            ? "Companion requires explicit pairing PIN approval. Pair the device on the Devices tab first."
                            : "Companion rejected the session handshake.");
                    }
                    DiagnosticsWarnings.Add(hs.PairingRequired
                        ? "Companion bridge requires pairing PIN; falling back to ADB direct mode where possible."
                        : "Companion handshake rejected; falling back to ADB direct mode.");
                }
                else
                {
                    var bridgeCategories = MapPlanCategoriesToBridge(plan.SelectedCategories);
                    if (bridgeCategories.Count > 0)
                    {
                        UsedTransportDescription = forwarded ? $"Companion Bridge over USB ADB ({_bridgeHost}:{_bridgePort})" : $"Companion Bridge over LAN ({_bridgeHost}:{_bridgePort})";
                        _liveBridgeProgress?.Report(new BackupProgressReport("Companion Streaming", "Streaming selected categories from phone...", BackupCategory.DeviceIdentity, 0, 0, 0, 0));

                        var bridgeProgress = new Progress<TransferProgressUpdate>(u =>
                        {
                            if (Enum.TryParse<BackupCategory>(u.CurrentCategory, true, out var cat))
                            {
                                _liveBridgeProgress?.Report(new BackupProgressReport(
                                    "Streaming from Companion",
                                    u.CurrentItem,
                                    cat,
                                    u.ProcessedBytes,
                                    u.TotalBytes,
                                    u.ProcessedItems,
                                    0));
                            }
                        });

                        var sessionResult = await bridge.StreamBackupAsync(bridgeCategories, _stagingDir, bridgeProgress, cancellationToken);
                        if (!sessionResult.Success && !string.IsNullOrEmpty(sessionResult.ErrorMessage))
                        {
                            DiagnosticsWarnings.Add($"Companion reported partial/error status: {sessionResult.ErrorMessage}");
                        }

                        foreach (var savedFile in sessionResult.SavedFiles)
                        {
                            if (!File.Exists(savedFile)) continue;
                            var rel = Path.GetRelativePath(_stagingDir, savedFile).Replace('\\', '/');
                            var firstSlash = rel.IndexOf('/');
                            var catSegment = firstSlash > 0 ? rel[..firstSlash] : "Documents";
                            var logicalPath = firstSlash > 0 ? rel[(firstSlash + 1)..] : rel;
                            var cat = ParseCategory(catSegment);
                            coveredCategories.Add(cat);

                            var fi = new FileInfo(savedFile);
                            var fullLogical = $"{cat}/{logicalPath}";
                            _stagedFilesByLogicalPath[fullLogical] = savedFile;

                            items.Add(new SourceItemDescriptor(
                                Category: cat,
                                LogicalPath: fullLogical,
                                SizeBytes: fi.Length,
                                LastModifiedUtc: fi.LastWriteTimeUtc,
                                SourceProvider: "ArcheionCompanionBridge",
                                RemoteId: savedFile
                            ));
                        }
                    }
                }
            }
            else if (_transportMode == BackupTransportMode.CompanionBridgeOnly)
            {
                throw new InvalidOperationException($"Cannot connect to ARCHEION Companion at {_bridgeHost}:{_bridgePort}. Open ARCHEION Companion on your Android device and ensure bridge is listening.");
            }
        }

        // 2. Direct ADB fallback/supplement for any remaining categories if ADB is connected
        if (!string.IsNullOrWhiteSpace(_serial) && _adbClient.IsAdbAvailable() && _transportMode != BackupTransportMode.CompanionBridgeOnly)
        {
            if (string.IsNullOrEmpty(UsedTransportDescription) || UsedTransportDescription == "Pending")
            {
                UsedTransportDescription = $"USB ADB Direct ({_serial})";
            }

            if (plan.SelectedCategories.Contains(BackupCategory.DeviceIdentity) && !coveredCategories.Contains(BackupCategory.DeviceIdentity))
            {
                var props = await _adbClient.GetAllPropertiesAsync(_serial, cancellationToken);
                var identityJson = JsonSerializer.Serialize(props, new JsonSerializerOptions { WriteIndented = true });
                var localFile = Path.Combine(_stagingDir, "adb_device_identity.json");
                await File.WriteAllTextAsync(localFile, identityJson, Encoding.UTF8, cancellationToken);
                var lp = "DeviceIdentity/device_identity.json";
                _stagedFilesByLogicalPath[lp] = localFile;
                items.Add(new SourceItemDescriptor(BackupCategory.DeviceIdentity, lp, new FileInfo(localFile).Length, DateTimeOffset.UtcNow, "AdbGetProp"));
            }

            if (plan.SelectedCategories.Contains(BackupCategory.AppInventory) && !coveredCategories.Contains(BackupCategory.AppInventory))
            {
                var pkgs = await _adbClient.ListPackagesAsync(_serial, thirdPartyOnly: false, cancellationToken);
                var pkgJson = JsonSerializer.Serialize(pkgs, new JsonSerializerOptions { WriteIndented = true });
                var localFile = Path.Combine(_stagingDir, "adb_app_inventory.json");
                await File.WriteAllTextAsync(localFile, pkgJson, Encoding.UTF8, cancellationToken);
                var lp = "AppInventory/app_inventory_adb.json";
                _stagedFilesByLogicalPath[lp] = localFile;
                items.Add(new SourceItemDescriptor(BackupCategory.AppInventory, lp, new FileInfo(localFile).Length, DateTimeOffset.UtcNow, "AdbPackageManager"));
            }

            if (plan.SelectedCategories.Contains(BackupCategory.Apks) && !coveredCategories.Contains(BackupCategory.Apks))
            {
                var thirdPartyPkgs = await _adbClient.ListPackagesAsync(_serial, thirdPartyOnly: true, cancellationToken);
                foreach (var entry in thirdPartyPkgs.Take(50))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var eqIdx = entry.LastIndexOf('=');
                    if (eqIdx <= 0) continue;
                    var remoteApk = entry[..eqIdx].Trim();
                    var pkgName = entry[(eqIdx + 1)..].Trim();
                    var lp = $"Apks/{SanitizeSegment(pkgName)}/base.apk";
                    var localApk = Path.Combine(_stagingDir, "apks", $"{SanitizeSegment(pkgName)}.apk");
                    if (await _adbClient.PullFileAsync(_serial, remoteApk, localApk, cancellationToken))
                    {
                        _stagedFilesByLogicalPath[lp] = localApk;
                        items.Add(new SourceItemDescriptor(BackupCategory.Apks, lp, new FileInfo(localApk).Length, DateTimeOffset.UtcNow, "AdbPullApk"));
                    }
                }
            }

            // Pull shared storage folders over ADB for Photos/Videos/Audio/Documents/Downloads/CustomFolders if not already collected by Companion
            await CollectAdbFolderIfNeededAsync(plan, coveredCategories, BackupCategory.Photos, "/sdcard/DCIM/Camera", "Photos/DCIM/Camera", items, cancellationToken);
            await CollectAdbFolderIfNeededAsync(plan, coveredCategories, BackupCategory.Videos, "/sdcard/Movies", "Videos/Movies", items, cancellationToken);
            await CollectAdbFolderIfNeededAsync(plan, coveredCategories, BackupCategory.Audio, "/sdcard/Music", "Audio/Music", items, cancellationToken);
            await CollectAdbFolderIfNeededAsync(plan, coveredCategories, BackupCategory.Documents, "/sdcard/Documents", "Documents", items, cancellationToken);
            await CollectAdbFolderIfNeededAsync(plan, coveredCategories, BackupCategory.Downloads, "/sdcard/Download", "Downloads", items, cancellationToken);

            if (plan.SelectedCategories.Contains(BackupCategory.UserFolders))
            {
                foreach (var folder in plan.CustomFolders)
                {
                    if (string.IsNullOrWhiteSpace(folder)) continue;
                    var cleanName = SanitizeSegment(folder.Trim('/').Split('/').LastOrDefault() ?? "CustomFolder");
                    await CollectAdbFolderDirectAsync(BackupCategory.UserFolders, folder.Trim(), $"UserFolders/{cleanName}", items, cancellationToken);
                }
            }
        }

        return items;
    }

    private async Task CollectAdbFolderIfNeededAsync(
        BackupPlan plan,
        HashSet<BackupCategory> coveredCategories,
        BackupCategory category,
        string remoteDir,
        string logicalPrefix,
        List<SourceItemDescriptor> items,
        CancellationToken cancellationToken)
    {
        if (!plan.SelectedCategories.Contains(category) || coveredCategories.Contains(category))
        {
            return;
        }
        await CollectAdbFolderDirectAsync(category, remoteDir, logicalPrefix, items, cancellationToken);
    }

    private async Task CollectAdbFolderDirectAsync(
        BackupCategory category,
        string remoteDir,
        string logicalPrefix,
        List<SourceItemDescriptor> items,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_serial)) return;
        var remoteFiles = await _adbClient.ListRemoteFilesAsync(_serial, remoteDir, maxFiles: 300, cancellationToken);
        foreach (var rf in remoteFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rel = rf.RemotePath.StartsWith(remoteDir, StringComparison.OrdinalIgnoreCase)
                ? rf.RemotePath[remoteDir.Length..].TrimStart('/')
                : Path.GetFileName(rf.RemotePath);
            if (string.IsNullOrWhiteSpace(rel)) continue;

            var lp = $"{logicalPrefix}/{rel.Replace('\\', '/')}";
            var localTarget = Path.Combine(_stagingDir, "adb_pull", lp.Replace('/', Path.DirectorySeparatorChar));
            _liveBridgeProgress?.Report(new BackupProgressReport("Pulling via ADB", lp, category, 0, 0, items.Count, remoteFiles.Count));

            if (await _adbClient.PullFileAsync(_serial, rf.RemotePath, localTarget, cancellationToken))
            {
                _stagedFilesByLogicalPath[lp] = localTarget;
                var fi = new FileInfo(localTarget);
                items.Add(new SourceItemDescriptor(category, lp, fi.Length, fi.LastWriteTimeUtc, "AdbPull"));
            }
        }
    }

    public Task<Stream> OpenReadStreamAsync(SourceItemDescriptor item, CancellationToken cancellationToken = default)
    {
        if (_stagedFilesByLogicalPath.TryGetValue(item.LogicalPath, out var localPath) && File.Exists(localPath))
        {
            Stream fs = new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            return Task.FromResult(fs);
        }
        throw new FileNotFoundException($"Staged source file missing for '{item.LogicalPath}'.");
    }

    private static List<string> MapPlanCategoriesToBridge(HashSet<BackupCategory> categories)
    {
        var list = new List<string>();
        foreach (var c in categories)
        {
            switch (c)
            {
                case BackupCategory.DeviceIdentity: list.Add("DeviceIdentity"); break;
                case BackupCategory.Photos: list.Add("Photos"); break;
                case BackupCategory.Videos: list.Add("Videos"); break;
                case BackupCategory.Audio: list.Add("Audio"); break;
                case BackupCategory.Documents: list.Add("Documents"); break;
                case BackupCategory.Downloads: list.Add("Downloads"); break;
                case BackupCategory.UserFolders: list.Add("UserFolders"); break;
                case BackupCategory.Contacts: list.Add("Contacts"); break;
                case BackupCategory.Calendar: list.Add("Calendar"); break;
                case BackupCategory.AppInventory: list.Add("AppInventory"); break;
                case BackupCategory.Apks: list.Add("Apks"); break;
            }
        }
        return list;
    }

    private static BackupCategory ParseCategory(string name) =>
        Enum.TryParse<BackupCategory>(name, ignoreCase: true, out var cat) ? cat : BackupCategory.Documents;

    private static string SanitizeSegment(string s) =>
        string.Concat(s.Split(Path.GetInvalidFileNameChars()));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_stagingDir))
            {
                Directory.Delete(_stagingDir, recursive: true);
            }
        }
        catch { /* best effort */ }
    }
}

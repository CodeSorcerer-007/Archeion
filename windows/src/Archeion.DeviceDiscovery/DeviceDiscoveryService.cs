using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Archeion.Adb;
using Archeion.Contracts;
using Archeion.Domain.Entities;

namespace Archeion.DeviceDiscovery;

public interface IDeviceDiscoveryService
{
    Task<List<DiscoveredEndpointResult>> DiscoverEndpointsAsync(CancellationToken cancellationToken = default);
    Task<DiscoveredEndpointResult?> ProbeLanCompanionAsync(string host, int port = ProtocolConstants.DefaultBridgePort, string? clientId = null, string? pairingToken = null, CancellationToken cancellationToken = default);
    Task<List<string>> DiscoverMdnsHostsAsync(CancellationToken cancellationToken = default);
    Task<DeviceRecord> ResolveDeviceIdentityAsync(DiscoveredEndpointResult endpoint, CancellationToken cancellationToken = default);
}

public sealed record DiscoveredEndpointResult(
    string EndpointIdentifier,
    TransportType Transport,
    DeviceState State,
    string? Serial,
    string? Manufacturer,
    string? Model,
    string? StatusMessage,
    string? Host = null,
    int Port = ProtocolConstants.DefaultBridgePort,
    bool CompanionReachable = false
);

public sealed class DeviceDiscoveryService : IDeviceDiscoveryService
{
    private readonly IAdbClient _adbClient;

    public DeviceDiscoveryService(IAdbClient adbClient)
    {
        _adbClient = adbClient ?? throw new ArgumentNullException(nameof(adbClient));
    }

    public async Task<List<DiscoveredEndpointResult>> DiscoverEndpointsAsync(CancellationToken cancellationToken = default)
    {
        var results = new List<DiscoveredEndpointResult>();
        if (_adbClient.IsAdbAvailable())
        {
            var adbEndpoints = await _adbClient.GetDevicesAsync(cancellationToken);
            foreach (var ep in adbEndpoints)
            {
                var (state, msg) = ParseState(ep.State);
                bool companionReachable = false;
                if (state == DeviceState.Connected)
                {
                    var installed = await _adbClient.IsPackageInstalledAsync(ep.Serial, "org.archeion.companion", cancellationToken);
                    if (installed)
                    {
                        await _adbClient.ForwardPortAsync(ep.Serial, ProtocolConstants.DefaultBridgePort, ProtocolConstants.DefaultBridgePort, cancellationToken);
                        companionReachable = await CanHandshakeCompanionAsync("127.0.0.1", ProtocolConstants.DefaultBridgePort, cancellationToken);
                        msg = companionReachable
                            ? "USB ADB authorized + Companion Bridge active (127.0.0.1:8742)"
                            : "USB ADB authorized (Companion installed; tap Install / Launch Companion to start bridge)";
                    }
                    else
                    {
                        msg = "USB ADB authorized (Companion app not installed)";
                    }
                }

                results.Add(new DiscoveredEndpointResult(
                    EndpointIdentifier: $"adb:{ep.Serial}",
                    Transport: TransportType.Adb,
                    State: state,
                    Serial: ep.Serial,
                    Manufacturer: ep.Product,
                    Model: ep.Model,
                    StatusMessage: msg,
                    Host: "127.0.0.1",
                    Port: ProtocolConstants.DefaultBridgePort,
                    CompanionReachable: companionReachable
                ));
            }
        }

        // Probe mDNS advertised LAN companions and deduplicate against USB endpoints
        var lanHosts = await DiscoverMdnsHostsAsync(cancellationToken);
        foreach (var lanHost in lanHosts)
        {
            var lanEndpoint = await ProbeLanCompanionAsync(lanHost, ProtocolConstants.DefaultBridgePort, cancellationToken: cancellationToken);
            if (lanEndpoint != null)
            {
                // Avoid duplicate if same device fingerprint is already present via USB ADB
                bool duplicate = results.Any(r =>
                    !string.IsNullOrEmpty(r.Model) &&
                    !string.IsNullOrEmpty(lanEndpoint.Model) &&
                    string.Equals(r.Model.Replace("_", " "), lanEndpoint.Model.Replace("_", " "), StringComparison.OrdinalIgnoreCase));
                if (!duplicate)
                {
                    results.Add(lanEndpoint);
                }
            }
        }

        return results;
    }

    public async Task<DiscoveredEndpointResult?> ProbeLanCompanionAsync(
        string host,
        int port = ProtocolConstants.DefaultBridgePort,
        string? clientId = null,
        string? pairingToken = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var client = new ArcheionBridgeClient();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(2));

            if (!await client.ConnectAsync(host, port, timeoutCts.Token))
                return null;

            var hs = await client.HandshakeAsync("ArcheionDesktop", "1.0.0", clientId, pairingToken, timeoutCts.Token);
            if (!hs.Accepted)
            {
                return new DiscoveredEndpointResult(
                    EndpointIdentifier: $"lan:{host}:{port}",
                    Transport: TransportType.LocalNetwork,
                    State: hs.PairingRequired ? DeviceState.Unauthorized : DeviceState.Connected,
                    Serial: null,
                    Manufacturer: "Android",
                    Model: hs.ServerName,
                    StatusMessage: hs.PairingRequired ? "LAN Companion found — Pairing PIN approval required" : "Handshake rejected",
                    Host: host,
                    Port: port,
                    CompanionReachable: true
                );
            }

            var caps = await client.QueryCapabilitiesAsync(timeoutCts.Token);
            return new DiscoveredEndpointResult(
                EndpointIdentifier: $"lan:{host}:{port}",
                Transport: TransportType.LocalNetwork,
                State: DeviceState.Connected,
                Serial: caps.BuildFingerprint,
                Manufacturer: caps.Manufacturer,
                Model: caps.Model,
                StatusMessage: $"LAN Companion connected ({host}:{port})",
                Host: host,
                Port: port,
                CompanionReachable: true
            );
        }
        catch
        {
            return null;
        }
    }

    public async Task<List<string>> DiscoverMdnsHostsAsync(CancellationToken cancellationToken = default)
    {
        var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.EnableBroadcast = true;

            // Minimal mDNS PTR query for "_archeion._tcp.local"
            var query = BuildMdnsPtrQuery("_archeion._tcp.local");
            var multicastEp = new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353);
            await udp.SendAsync(query, query.Length, multicastEp);

            var deadline = DateTime.UtcNow.AddMilliseconds(450);
            while (DateTime.UtcNow < deadline && !cancellationToken.IsCancellationRequested)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero) break;

                var receiveTask = udp.ReceiveAsync(cancellationToken).AsTask();
                var delayTask = Task.Delay(remaining, cancellationToken);
                var completed = await Task.WhenAny(receiveTask, delayTask);
                if (completed != receiveTask) break;

                var result = await receiveTask;
                var text = Encoding.ASCII.GetString(result.Buffer);
                if (text.Contains("archeion", StringComparison.OrdinalIgnoreCase))
                {
                    hosts.Add(result.RemoteEndPoint.Address.ToString());
                }
            }
        }
        catch
        {
            // mDNS multicast may be blocked by firewall; safe fallback is manual LAN IP or ADB USB
        }
        return hosts.ToList();
    }

    public async Task<DeviceRecord> ResolveDeviceIdentityAsync(DiscoveredEndpointResult endpoint, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        if (endpoint.State == DeviceState.Unauthorized)
        {
            return new DeviceRecord
            {
                Id = DeriveDeterministicId($"unauthorized:{endpoint.Serial ?? endpoint.EndpointIdentifier}"),
                DisplayName = endpoint.Model ?? "Unauthorized Device",
                Model = endpoint.Model ?? "Unknown Android Device",
                State = DeviceState.Unauthorized,
                IdentityConfidence = "Low",
                Notes = endpoint.StatusMessage ?? "Device is connected but waiting for authorization."
            };
        }

        if (endpoint.State != DeviceState.Connected && endpoint.State != DeviceState.Identified)
        {
            return new DeviceRecord
            {
                Id = DeriveDeterministicId($"offline:{endpoint.Serial ?? endpoint.EndpointIdentifier}"),
                DisplayName = endpoint.Model ?? "Disconnected Device",
                Model = endpoint.Model ?? "Unknown Android Device",
                State = endpoint.State,
                IdentityConfidence = "Low"
            };
        }

        if (endpoint.Transport == TransportType.LocalNetwork && !string.IsNullOrEmpty(endpoint.Host))
        {
            using var bridge = new ArcheionBridgeClient();
            if (await bridge.ConnectAsync(endpoint.Host, endpoint.Port, cancellationToken))
            {
                var hs = await bridge.HandshakeAsync(cancellationToken: cancellationToken);
                if (hs.Accepted)
                {
                    var caps = await bridge.QueryCapabilitiesAsync(cancellationToken);
                    return new DeviceRecord
                    {
                        Id = DeriveDeterministicId(caps.BuildFingerprint),
                        DisplayName = $"{caps.Manufacturer} {caps.Model}",
                        Manufacturer = caps.Manufacturer,
                        Brand = caps.Manufacturer,
                        Model = caps.Model,
                        ModelCode = caps.Model,
                        Product = caps.Product,
                        Codename = caps.Product,
                        AndroidVersion = caps.AndroidVersion,
                        ApiLevel = caps.ApiLevel,
                        BuildFingerprint = caps.BuildFingerprint,
                        SecurityPatch = "Companion-LAN",
                        State = DeviceState.Identified,
                        IdentityConfidence = "High",
                        LastSeenUtc = DateTimeOffset.UtcNow
                    };
                }
            }
        }

        // Query real device properties via ADB
        var serial = endpoint.Serial ?? throw new InvalidOperationException("Serial cannot be null for connected endpoint.");
        var props = await _adbClient.GetAllPropertiesAsync(serial, cancellationToken);

        var manufacturer = props.GetValueOrDefault("ro.product.manufacturer", endpoint.Manufacturer ?? "Android");
        var brand = props.GetValueOrDefault("ro.product.brand", manufacturer);
        var model = props.GetValueOrDefault("ro.product.model", endpoint.Model ?? "Device");
        var modelCode = props.GetValueOrDefault("ro.product.modelcode", model);
        var product = props.GetValueOrDefault("ro.product.name", "generic");
        var codename = props.GetValueOrDefault("ro.product.device", product);
        var androidVersion = props.GetValueOrDefault("ro.build.version.release", "14");
        var apiLevelStr = props.GetValueOrDefault("ro.build.version.sdk", "34");
        var buildFingerprint = props.GetValueOrDefault("ro.build.fingerprint", $"{manufacturer}/{product}/{codename}:{androidVersion}");
        var securityPatch = props.GetValueOrDefault("ro.build.version.security_patch", "unknown");

        _ = int.TryParse(apiLevelStr, out var apiLevel);
        if (apiLevel == 0) apiLevel = 34;

        var deterministicId = DeriveDeterministicId(buildFingerprint);

        return new DeviceRecord
        {
            Id = deterministicId,
            DisplayName = $"{brand} {model}",
            Manufacturer = manufacturer,
            Brand = brand,
            Model = model,
            ModelCode = modelCode,
            Product = product,
            Codename = codename,
            AndroidVersion = androidVersion,
            ApiLevel = apiLevel,
            BuildFingerprint = buildFingerprint,
            SecurityPatch = securityPatch,
            State = DeviceState.Identified,
            IdentityConfidence = "High",
            LastSeenUtc = DateTimeOffset.UtcNow
        };
    }

    private static async Task<bool> CanHandshakeCompanionAsync(string host, int port, CancellationToken ct)
    {
        try
        {
            using var bridge = new ArcheionBridgeClient();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(1200);
            if (!await bridge.ConnectAsync(host, port, cts.Token)) return false;
            var hs = await bridge.HandshakeAsync("ArcheionProbe", "1.0.0", cts.Token);
            return hs.Accepted || hs.PairingRequired;
        }
        catch
        {
            return false;
        }
    }

    private static byte[] BuildMdnsPtrQuery(string serviceName)
    {
        using var ms = new MemoryStream();
        // Header: ID=0, Flags=0, QDCOUNT=1, ANCOUNT=0, NSCOUNT=0, ARCOUNT=0
        ms.Write(new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 });
        foreach (var label in serviceName.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            var bytes = Encoding.ASCII.GetBytes(label);
            ms.WriteByte((byte)bytes.Length);
            ms.Write(bytes);
        }
        ms.WriteByte(0x00); // root label
        ms.Write(new byte[] { 0x00, 0x0C, 0x00, 0x01 }); // QTYPE=PTR(12), QCLASS=IN(1)
        return ms.ToArray();
    }

    private static (DeviceState State, string Message) ParseState(string rawState) => rawState.ToLowerInvariant() switch
    {
        "device" => (DeviceState.Connected, "Connected and authorized"),
        "unauthorized" => (DeviceState.Unauthorized, "Unauthorized: Please unlock phone and tap 'Allow USB debugging'"),
        "offline" => (DeviceState.Disconnected, "Device is offline"),
        "recovery" => (DeviceState.Error, "Device is in recovery mode"),
        _ => (DeviceState.UnknownDevice, $"Device state: {rawState}")
    };

    private static Guid DeriveDeterministicId(string input)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        var guidBytes = new byte[16];
        Buffer.BlockCopy(hash, 0, guidBytes, 0, 16);
        return new Guid(guidBytes);
    }
}

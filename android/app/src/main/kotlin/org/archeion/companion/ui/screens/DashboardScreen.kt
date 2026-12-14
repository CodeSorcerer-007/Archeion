package org.archeion.companion.ui.screens

import androidx.compose.foundation.Image
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import org.archeion.companion.R
import org.archeion.companion.network.BridgeState
import org.archeion.companion.ui.MainViewModel
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

@Composable
fun DashboardScreen(
    viewModel: MainViewModel,
    onGoToPermissions: () -> Unit = {}
) {
    val bridgeState by viewModel.bridgeState.collectAsState()
    val capabilities by viewModel.capabilities.collectAsState()
    val inventory by viewModel.inventory.collectAsState()
    val welcomeDismissed by viewModel.welcomeDismissed.collectAsState()
    val activePin by viewModel.activePin.collectAsState()
    val trustedHosts by viewModel.trustedHosts.collectAsState()
    val requireUsbPairing by viewModel.requireUsbPairing.collectAsState()
    val lanIp by viewModel.lanIpAddress.collectAsState()
    val scrollState = rememberScrollState()

    var selectedCategoryInfo by remember { mutableStateOf<Pair<String, String>?>(null) }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .padding(16.dp)
            .verticalScroll(scrollState),
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        if (!welcomeDismissed) {
            ElevatedCard(
                modifier = Modifier.fillMaxWidth(),
                colors = CardDefaults.elevatedCardColors(containerColor = MaterialTheme.colorScheme.tertiaryContainer)
            ) {
                Column(modifier = Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Image(
                            painter = painterResource(id = R.drawable.archeion_brand_mark),
                            contentDescription = "ARCHEION Brand Mark",
                            modifier = Modifier
                                .size(28.dp)
                                .clip(RoundedCornerShape(6.dp))
                        )
                        Text("Welcome to ARCHEION Companion", style = MaterialTheme.typography.titleMedium)
                    }
                    Text(
                        "100% local, offline-first personal backup companion. Zero cloud, zero accounts, zero telemetry. Permissions are only requested when you choose a feature.",
                        style = MaterialTheme.typography.bodySmall
                    )
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        FilledTonalButton(onClick = onGoToPermissions) {
                            Text("Review Access")
                        }
                        TextButton(onClick = { viewModel.dismissWelcome() }) {
                            Text("Dismiss")
                        }
                    }
                }
            }
        }

        // Status Card
        ElevatedCard(
            modifier = Modifier.fillMaxWidth(),
            colors = CardDefaults.elevatedCardColors(
                containerColor = when (bridgeState) {
                    BridgeState.Transferring -> MaterialTheme.colorScheme.primaryContainer
                    BridgeState.Connected -> MaterialTheme.colorScheme.secondaryContainer
                    BridgeState.Listening -> MaterialTheme.colorScheme.surfaceVariant
                    BridgeState.Stopped -> MaterialTheme.colorScheme.errorContainer
                }
            )
        ) {
            Column(modifier = Modifier.padding(16.dp)) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    Icon(
                        imageVector = when (bridgeState) {
                            BridgeState.Transferring -> Icons.Default.Sync
                            BridgeState.Connected -> Icons.Default.Cable
                            BridgeState.Listening -> Icons.Default.Sensors
                            BridgeState.Stopped -> Icons.Default.CloudOff
                        },
                        contentDescription = null
                    )
                    Text(
                        text = "Desktop Bridge: ${bridgeState.name.uppercase()}",
                        style = MaterialTheme.typography.titleMedium
                    )
                }
                Spacer(modifier = Modifier.height(8.dp))
                Text(
                    text = when (bridgeState) {
                        BridgeState.Transferring -> "Actively streaming verified data chunks to ARCHEION Desktop."
                        BridgeState.Connected -> "Connected to ARCHEION Desktop on port 8742."
                        BridgeState.Listening -> "USB Loopback: 127.0.0.1:8742\nWi-Fi LAN: ${lanIp?.let { "$it:8742 (Pairing PIN required)" } ?: "Wi-Fi not connected"}"
                        BridgeState.Stopped -> "Bridge service is offline."
                    },
                    style = MaterialTheme.typography.bodyMedium
                )
                if (bridgeState == BridgeState.Listening || bridgeState == BridgeState.Connected) {
                    Spacer(modifier = Modifier.height(8.dp))
                    AssistChip(
                        onClick = {},
                        label = { Text("mDNS LAN Discovery: _archeion._tcp") },
                        leadingIcon = {
                            Icon(Icons.Default.Wifi, contentDescription = null, modifier = Modifier.size(16.dp))
                        }
                    )
                }
            }
        }

        // Pairing & Trusted Hosts Card
        OutlinedCard(modifier = Modifier.fillMaxWidth()) {
            Column(modifier = Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Icon(Icons.Default.Key, contentDescription = null, tint = MaterialTheme.colorScheme.primary)
                    Text("Desktop Pairing & Trust", style = MaterialTheme.typography.titleSmall)
                }
                Text(
                    "Wi-Fi LAN connections always require explicit 6-digit PIN pairing. USB ADB relies on Android USB debugging RSA trust unless toggled below.",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )

                activePin?.let { (pin, expiresAt) ->
                    val expStr = SimpleDateFormat("HH:mm:ss", Locale.getDefault()).format(Date(expiresAt))
                    Card(colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.primaryContainer)) {
                        Column(modifier = Modifier.fillMaxWidth().padding(12.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                            Text("Active Pairing PIN (expires $expStr)", style = MaterialTheme.typography.labelSmall)
                            Text(pin, style = MaterialTheme.typography.headlineMedium, fontWeight = FontWeight.Bold)
                        }
                    }
                }

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text("Require PIN on USB ADB", style = MaterialTheme.typography.bodySmall)
                    Switch(
                        checked = requireUsbPairing,
                        onCheckedChange = { viewModel.setRequireUsbPairing(it) }
                    )
                }

                FilledTonalButton(
                    onClick = { viewModel.generatePairingPin() },
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Icon(Icons.Default.Pin, contentDescription = null)
                    Spacer(Modifier.width(8.dp))
                    Text(if (activePin != null) "Regenerate 6-Digit Pairing PIN" else "Generate 6-Digit Pairing PIN")
                }

                if (trustedHosts.isNotEmpty()) {
                    HorizontalDivider()
                    Text("Paired Desktop Hosts (${trustedHosts.size})", style = MaterialTheme.typography.labelMedium)
                    trustedHosts.forEach { host ->
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Column(modifier = Modifier.weight(1f)) {
                                Text(host.clientName, style = MaterialTheme.typography.bodyMedium)
                                Text("ID: ${host.clientId.take(16)}...", style = MaterialTheme.typography.labelSmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
                            }
                            TextButton(onClick = { viewModel.revokeTrustedHost(host.clientId) }) {
                                Text("Revoke", color = MaterialTheme.colorScheme.error)
                            }
                        }
                    }
                }
            }
        }

        // Category Inventory Card
        Card(
            modifier = Modifier.fillMaxWidth(),
            colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surfaceVariant)
        ) {
            Column(modifier = Modifier.padding(16.dp)) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text("Preservable Storage Inventory", style = MaterialTheme.typography.titleSmall)
                    if (inventory.isScanning) {
                        CircularProgressIndicator(modifier = Modifier.size(16.dp), strokeWidth = 2.dp)
                    }
                }
                Spacer(modifier = Modifier.height(4.dp))
                Text("Tap any category to inspect preservation details", style = MaterialTheme.typography.labelSmall)
                Spacer(modifier = Modifier.height(12.dp))

                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                    InventoryStatItem("Photos", inventory.photosCount, Icons.Default.PhotoLibrary) {
                        selectedCategoryInfo = "Photos & Images" to "${inventory.photosCount} photos indexed via MediaStore (preserving relative paths & EXIF)."
                    }
                    InventoryStatItem("Videos", inventory.videosCount, Icons.Default.VideoLibrary) {
                        selectedCategoryInfo = "Videos" to "${inventory.videosCount} video recordings discovered via MediaStore (chunked streaming, zero transcoding)."
                    }
                    InventoryStatItem("Audio", inventory.audioCount, Icons.Default.Audiotrack) {
                        selectedCategoryInfo = "Audio & Music" to "${inventory.audioCount} audio files discovered."
                    }
                }
                Spacer(modifier = Modifier.height(12.dp))
                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                    InventoryStatItem("Contacts", inventory.contactsCount, Icons.Default.Contacts) {
                        selectedCategoryInfo = "Contacts" to "${inventory.contactsCount} contacts indexed for RFC 6350 vCard 3.0 export/restore."
                    }
                    InventoryStatItem("Calendar", inventory.calendarEventsCount, Icons.Default.CalendarMonth) {
                        selectedCategoryInfo = "Calendar Events" to "${inventory.calendarEventsCount} events indexed for RFC 5545 iCalendar 2.0 export/restore."
                    }
                    InventoryStatItem("Apps", inventory.installedAppsCount, Icons.Default.Apps) {
                        selectedCategoryInfo = "Installed Applications" to "${inventory.installedAppsCount} packages cataloged; non-system base APKs can be archived."
                    }
                }
                if (inventory.safFoldersCount > 0) {
                    Spacer(modifier = Modifier.height(10.dp))
                    Text(
                        "SAF Authorized Folders: ${inventory.safFoldersCount} (${inventory.safFilesCount} files indexed)",
                        style = MaterialTheme.typography.labelMedium,
                        color = MaterialTheme.colorScheme.primary
                    )
                }
            }
        }

        // Device Info Card
        OutlinedCard(modifier = Modifier.fillMaxWidth()) {
            Column(modifier = Modifier.padding(16.dp)) {
                Text("Device Identity", style = MaterialTheme.typography.titleSmall)
                Spacer(modifier = Modifier.height(8.dp))
                capabilities?.let { cap ->
                    Text("Model: ${cap.manufacturer} ${cap.model}")
                    Text("Android: ${cap.androidVersion} (API ${cap.apiLevel})")
                    Text("Root Status: ${if (cap.isRooted) "Rooted" else "Standard Non-Root (Sandbox Enforced)"}")
                    Text("Build: ${cap.buildFingerprint.take(40)}...")
                } ?: Text("Querying device hardware identity...")
            }
        }

        // Quick Controls
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            if (bridgeState == BridgeState.Stopped) {
                Button(
                    onClick = { viewModel.startServer() },
                    modifier = Modifier.weight(1f)
                ) {
                    Icon(Icons.Default.PlayArrow, contentDescription = null)
                    Spacer(Modifier.width(8.dp))
                    Text("Start Bridge")
                }
            } else {
                OutlinedButton(
                    onClick = { viewModel.stopServer() },
                    modifier = Modifier.weight(1f)
                ) {
                    Icon(Icons.Default.Stop, contentDescription = null)
                    Spacer(Modifier.width(8.dp))
                    Text("Stop Bridge")
                }
            }

            FilledTonalButton(
                onClick = { viewModel.refreshCapabilities() },
                modifier = Modifier.weight(1f)
            ) {
                Icon(Icons.Default.Refresh, contentDescription = null)
                Spacer(Modifier.width(8.dp))
                Text("Refresh Audit")
            }
        }
    }

    selectedCategoryInfo?.let { (title, description) ->
        AlertDialog(
            onDismissRequest = { selectedCategoryInfo = null },
            icon = { Icon(Icons.Default.Info, contentDescription = null) },
            title = { Text(title) },
            text = { Text(description) },
            confirmButton = {
                TextButton(onClick = { selectedCategoryInfo = null }) {
                    Text("Close")
                }
            }
        )
    }
}

@Composable
private fun InventoryStatItem(
    title: String,
    count: Int,
    icon: androidx.compose.ui.graphics.vector.ImageVector,
    onClick: () -> Unit = {}
) {
    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        modifier = Modifier
            .width(90.dp)
            .clickable { onClick() }
            .padding(vertical = 4.dp)
    ) {
        Icon(
            imageVector = icon,
            contentDescription = null,
            tint = MaterialTheme.colorScheme.primary,
            modifier = Modifier.size(24.dp)
        )
        Spacer(modifier = Modifier.height(4.dp))
        Text(text = count.toString(), style = MaterialTheme.typography.titleMedium)
        Text(
            text = title,
            style = MaterialTheme.typography.labelSmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant
        )
    }
}

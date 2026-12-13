package org.archeion.companion.ui.screens

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import org.archeion.companion.ui.MainViewModel
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

@Composable
fun TransferScreen(viewModel: MainViewModel) {
    val transferState by viewModel.transferState.collectAsState()
    val history by viewModel.sessionHistory.collectAsState()
    val lanIp by viewModel.lanIpAddress.collectAsState()
    val scrollState = rememberScrollState()

    Column(
        modifier = Modifier
            .fillMaxSize()
            .padding(16.dp)
            .verticalScroll(scrollState),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        if (transferState.isActive) {
            Spacer(modifier = Modifier.height(24.dp))
            Icon(
                imageVector = Icons.Default.Sync,
                contentDescription = null,
                modifier = Modifier.size(64.dp),
                tint = MaterialTheme.colorScheme.primary
            )
            Text("Streaming to ARCHEION Desktop", style = MaterialTheme.typography.titleLarge)
            Text("Category: ${transferState.currentCategory}", style = MaterialTheme.typography.bodyMedium)
            Text(
                "Item: ${transferState.currentItemName.takeLast(45)}",
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant
            )

            LinearProgressIndicator(
                progress = { transferState.progressPercent / 100f },
                modifier = Modifier.fillMaxWidth()
            )

            val rateText = if (transferState.bytesPerSecond > 0) " • ${formatBytes(transferState.bytesPerSecond)}/s" else ""
            Text(
                "${transferState.progressPercent}% (${transferState.processedItems}/${transferState.totalItems} items, ${formatBytes(transferState.processedBytes)}$rateText)",
                style = MaterialTheme.typography.bodyMedium
            )

            OutlinedButton(onClick = { viewModel.cancelTransfer() }) {
                Icon(Icons.Default.Stop, contentDescription = null)
                Spacer(Modifier.width(8.dp))
                Text("Cancel Transfer")
            }
        } else {
            transferState.lastSession?.let { session ->
                ElevatedCard(
                    modifier = Modifier.fillMaxWidth(),
                    colors = CardDefaults.elevatedCardColors(containerColor = MaterialTheme.colorScheme.primaryContainer)
                ) {
                    Column(modifier = Modifier.padding(16.dp)) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            Icon(Icons.Default.CheckCircle, contentDescription = null, tint = MaterialTheme.colorScheme.primary)
                            Text("Last Transfer Session", style = MaterialTheme.typography.titleMedium)
                        }
                        Spacer(modifier = Modifier.height(8.dp))

                        val formattedTime = transferState.lastCompletedTime?.let {
                            SimpleDateFormat("yyyy-MM-dd HH:mm:ss", Locale.getDefault()).format(Date(it))
                        } ?: "Just now"

                        Text("Status: ${transferState.lastStatusLabel}", style = MaterialTheme.typography.bodyMedium)
                        Text("Completed: $formattedTime", style = MaterialTheme.typography.bodyMedium)
                        Text("Items: ${session.successfulItems} / ${session.totalItems}", style = MaterialTheme.typography.bodyMedium)
                        Text("Total Volume: ${formatBytes(session.totalBytes)}", style = MaterialTheme.typography.bodyMedium)
                        Spacer(modifier = Modifier.height(6.dp))
                        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                            Icon(Icons.Default.VerifiedUser, contentDescription = null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(16.dp))
                            Text("Per-item SHA-256 chunk hashes verified", style = MaterialTheme.typography.labelSmall)
                        }
                    }
                }
            }

            OutlinedCard(modifier = Modifier.fillMaxWidth()) {
                Column(
                    modifier = Modifier.padding(20.dp),
                    horizontalAlignment = Alignment.CenterHorizontally
                ) {
                    Icon(
                        imageVector = Icons.Default.DesktopWindows,
                        contentDescription = null,
                        modifier = Modifier.size(48.dp),
                        tint = MaterialTheme.colorScheme.primary
                    )
                    Spacer(modifier = Modifier.height(10.dp))
                    Text("Desktop Bridge Ready", style = MaterialTheme.typography.titleMedium)
                    Spacer(modifier = Modifier.height(6.dp))
                    Text(
                        "Connect via USB ADB or Wi-Fi LAN, then initiate backup or restore from ARCHEION Desktop.",
                        style = MaterialTheme.typography.bodyMedium
                    )
                    Spacer(modifier = Modifier.height(10.dp))
                    SuggestionChip(onClick = {}, label = { Text("USB Loopback: 127.0.0.1:8742") })
                    lanIp?.let {
                        SuggestionChip(onClick = {}, label = { Text("Wi-Fi LAN: $it:8742") })
                    }
                }
            }

            if (history.isNotEmpty()) {
                Text("Session Activity History", style = MaterialTheme.typography.titleMedium, modifier = Modifier.fillMaxWidth())
                history.take(15).forEach { rec ->
                    val timeStr = SimpleDateFormat("yyyy-MM-dd HH:mm", Locale.getDefault()).format(Date(rec.timestampMs))
                    ElevatedCard(modifier = Modifier.fillMaxWidth()) {
                        Column(modifier = Modifier.padding(12.dp)) {
                            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                                Text(rec.status.uppercase(), style = MaterialTheme.typography.labelLarge, color = MaterialTheme.colorScheme.primary)
                                Text(timeStr, style = MaterialTheme.typography.labelSmall)
                            }
                            Text(rec.summary, style = MaterialTheme.typography.bodySmall)
                            Text("${rec.successfulItems}/${rec.totalItems} items • ${formatBytes(rec.totalBytes)}", style = MaterialTheme.typography.labelSmall)
                        }
                    }
                }
            }
        }
    }
}

private fun formatBytes(bytes: Long): String {
    if (bytes < 1024) return "$bytes B"
    val kb = bytes / 1024.0
    if (kb < 1024) return "%.1f KB".format(kb)
    val mb = kb / 1024.0
    if (mb < 1024) return "%.1f MB".format(mb)
    val gb = mb / 1024.0
    return "%.2f GB".format(gb)
}

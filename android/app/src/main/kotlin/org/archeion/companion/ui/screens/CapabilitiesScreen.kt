package org.archeion.companion.ui.screens

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material3.*
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import org.archeion.companion.ui.MainViewModel

@Composable
fun CapabilitiesScreen(viewModel: MainViewModel) {
    val capabilities by viewModel.capabilities.collectAsState()
    val scrollState = rememberScrollState()

    Column(
        modifier = Modifier
            .fillMaxSize()
            .padding(16.dp)
            .verticalScroll(scrollState),
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        Text("Capability & Storage Audit", style = MaterialTheme.typography.titleLarge)
        Text(
            "Truthful assessment of supported backup categories under Android sandbox policies.",
            style = MaterialTheme.typography.bodyMedium
        )

        capabilities?.let { cap ->
            Text("Preservable Categories", style = MaterialTheme.typography.titleMedium)
            for (cat in cap.supportedCategories) {
                ListItem(
                    headlineContent = { Text(cat) },
                    leadingContent = {
                        Icon(Icons.Default.CheckCircle, contentDescription = null, tint = MaterialTheme.colorScheme.primary)
                    },
                    supportingContent = {
                        Text(when {
                            cat == "DeviceIdentity" -> "Hardware fingerprint, OEM metadata, OS version"
                            cat == "Photos" -> "Images via MediaStore preserving relative folders"
                            cat == "Videos" -> "Recorded movies and saved video clips"
                            cat == "Audio" -> "Music, voice recordings, and podcasts"
                            cat.startsWith("Documents") -> "User-selected Documents via SAF folder grants"
                            cat == "Downloads" -> "MediaStore Downloads & SAF authorized folders"
                            cat.startsWith("UserFolders") -> "User-selected folders via SAF ACTION_OPEN_DOCUMENT_TREE"
                            cat == "Contacts" -> "Personal address book via standard vCard 3.0 (VCF)"
                            cat == "Calendar" -> "Scheduled events and recurring rules via iCalendar (ICS)"
                            cat == "AppInventory" -> "Installed package metadata JSON catalog"
                            cat == "Apks" -> "Extractable user-app base APKs (excluding private /data/data)"
                            else -> "Preservable storage category"
                        })
                    }
                )
            }

            HorizontalDivider()

            Text("Sandbox Restricted Categories", style = MaterialTheme.typography.titleMedium)
            for ((cat, reason) in cap.restrictedCategories) {
                ListItem(
                    headlineContent = { Text(cat) },
                    leadingContent = {
                        Icon(Icons.Default.Warning, contentDescription = null, tint = MaterialTheme.colorScheme.error)
                    },
                    supportingContent = { Text(reason) }
                )
            }
        } ?: CircularProgressIndicator()
    }
}

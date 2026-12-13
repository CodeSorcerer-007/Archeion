package org.archeion.companion.ui.screens

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Security
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material3.*
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import org.archeion.companion.ui.MainViewModel

@Composable
fun PermissionsScreen(
    viewModel: MainViewModel,
    onRequestReadPermissions: () -> Unit,
    onRequestRestorePermissions: () -> Unit,
    onRequestSinglePermission: (String) -> Unit
) {
    val capabilities by viewModel.capabilities.collectAsState()
    val scrollState = rememberScrollState()

    val permMap = capabilities?.grantedPermissions ?: emptyMap()
    val runtimePerms = permMap.filterKeys { it.startsWith("android.permission.") }
    val allRuntimeGranted = runtimePerms.isNotEmpty() && runtimePerms.values.all { it }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .padding(16.dp)
            .verticalScroll(scrollState),
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        Text("Permission Access", style = MaterialTheme.typography.titleLarge)
        Text(
            "ARCHEION operates offline without root. Read permissions are requested for backups; write permissions are needed only if restoring Contacts or Calendar back to this phone.",
            style = MaterialTheme.typography.bodyMedium
        )

        Card(
            modifier = Modifier.fillMaxWidth(),
            colors = CardDefaults.cardColors(
                containerColor = if (allRuntimeGranted) MaterialTheme.colorScheme.primaryContainer else MaterialTheme.colorScheme.tertiaryContainer
            )
        ) {
            Row(
                modifier = Modifier.padding(16.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                Icon(
                    imageVector = if (allRuntimeGranted) Icons.Default.CheckCircle else Icons.Default.Warning,
                    contentDescription = null,
                    tint = if (allRuntimeGranted) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.tertiary
                )
                Column {
                    Text(
                        text = if (allRuntimeGranted) "All Runtime Permissions Granted" else "Contextual Permissions Needed",
                        style = MaterialTheme.typography.titleSmall
                    )
                    Text(
                        text = if (allRuntimeGranted)
                            "Full non-root preservation and restore access active on Android ${capabilities?.androidVersion} (API ${capabilities?.apiLevel})."
                        else
                            "Grant only the permissions needed for the categories you want to preserve or restore.",
                        style = MaterialTheme.typography.bodySmall
                    )
                }
            }
        }

        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Button(
                onClick = onRequestReadPermissions,
                modifier = Modifier.weight(1f)
            ) {
                Icon(Icons.Default.Security, contentDescription = null, modifier = Modifier.size(18.dp))
                Spacer(Modifier.width(6.dp))
                Text("Grant Backup Read")
            }
            OutlinedButton(
                onClick = onRequestRestorePermissions,
                modifier = Modifier.weight(1f)
            ) {
                Text("Grant Restore Write")
            }
        }

        Text("Permission Ledger", style = MaterialTheme.typography.titleSmall)

        permMap.forEach { (perm, granted) ->
            val friendlyName = when {
                perm.contains("READ_MEDIA_IMAGES") -> "Photos & Images"
                perm.contains("READ_MEDIA_VIDEO") -> "Videos"
                perm.contains("READ_MEDIA_AUDIO") -> "Audio & Music"
                perm.contains("READ_MEDIA_VISUAL_USER_SELECTED") -> "Selected Media (Partial Photo Access)"
                perm.contains("READ_CONTACTS") -> "Contacts (Backup Read)"
                perm.contains("WRITE_CONTACTS") -> "Contacts (Device Restore)"
                perm.contains("READ_CALENDAR") -> "Calendar (Backup Read)"
                perm.contains("WRITE_CALENDAR") -> "Calendar (Device Restore)"
                perm.contains("POST_NOTIFICATIONS") -> "Foreground Transfer Notifications"
                perm.contains("READ_EXTERNAL_STORAGE") -> "Shared Storage (Photos/Videos/Audio)"
                perm == "SAF_USER_FOLDERS" -> "SAF Persisted Folders (Export Tab)"
                else -> perm.substringAfterLast('.')
            }

            ElevatedCard(modifier = Modifier.fillMaxWidth()) {
                ListItem(
                    headlineContent = { Text(friendlyName) },
                    supportingContent = { Text(perm) },
                    trailingContent = {
                        AssistChip(
                            onClick = {
                                if (!granted && perm.startsWith("android.permission.")) {
                                    onRequestSinglePermission(perm)
                                }
                            },
                            label = { Text(if (granted) "Granted" else "Grant") },
                            leadingIcon = {
                                Icon(
                                    imageVector = if (granted) Icons.Default.Check else Icons.Default.Close,
                                    contentDescription = null,
                                    tint = if (granted) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.error,
                                    modifier = Modifier.size(16.dp)
                                )
                            }
                        )
                    }
                )
            }
        }
    }
}

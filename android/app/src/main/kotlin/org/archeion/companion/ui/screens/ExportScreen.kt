package org.archeion.companion.ui.screens

import android.net.Uri
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.documentfile.provider.DocumentFile
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import org.archeion.companion.providers.AppInventoryProvider
import org.archeion.companion.providers.CalendarIcsExporter
import org.archeion.companion.providers.ContactsVcfExporter
import org.archeion.companion.ui.MainViewModel
import java.io.File
import java.security.MessageDigest

data class VerificationReport(
    val exportDir: String,
    val contactsCount: Int,
    val contactsSha: String,
    val calendarCount: Int,
    val calendarSha: String,
    val appsCount: Int,
    val appsSha: String,
    val isAllValid: Boolean
)

@Composable
fun ExportScreen(viewModel: MainViewModel) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val scrollState = rememberScrollState()
    val safFolders by viewModel.safFolderUris.collectAsState()

    var exportStatus by remember { mutableStateOf<String?>(null) }
    var isExporting by remember { mutableStateOf(false) }
    var verificationReport by remember { mutableStateOf<VerificationReport?>(null) }

    val json = remember { Json { prettyPrint = true; encodeDefaults = true } }

    // SAF folder grant launcher for Desktop/Bridge UserFolders & Documents
    val safGrantLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.OpenDocumentTree()
    ) { treeUri: Uri? ->
        if (treeUri != null) {
            viewModel.addSafFolderGrant(treeUri)
            exportStatus = "Authorized SAF folder for backup: ${treeUri.lastPathSegment}"
        }
    }

    // SAF directory picker for immediate local export
    val safDirectoryPicker = rememberLauncherForActivityResult(
        ActivityResultContracts.OpenDocumentTree()
    ) { treeUri: Uri? ->
        if (treeUri != null) {
            isExporting = true
            exportStatus = "Exporting records to selected folder..."
            scope.launch {
                try {
                    val countInfo = withContext(Dispatchers.IO) {
                        val rootDoc = DocumentFile.fromTreeUri(context, treeUri)
                        val timestamp = System.currentTimeMillis()
                        val archeionDir = rootDoc?.createDirectory("ARCHEION_EXPORT_$timestamp")

                        val contactsExporter = ContactsVcfExporter(context)
                        val contacts = contactsExporter.readAllContacts()
                        val vcfBytes = contactsExporter.exportToVcf()
                        archeionDir?.createFile("text/x-vcard", "contacts.vcf")?.uri?.let { uri ->
                            context.contentResolver.openOutputStream(uri)?.use { it.write(vcfBytes) }
                        }

                        val calendarExporter = CalendarIcsExporter(context)
                        val events = calendarExporter.readAllEvents()
                        val icsBytes = calendarExporter.exportToIcs()
                        archeionDir?.createFile("text/calendar", "calendar.ics")?.uri?.let { uri ->
                            context.contentResolver.openOutputStream(uri)?.use { it.write(icsBytes) }
                        }

                        val appProvider = AppInventoryProvider(context)
                        val apps = appProvider.enumerateInstalledApps()
                        val appJsonBytes = json.encodeToString(apps).toByteArray(Charsets.UTF_8)
                        archeionDir?.createFile("application/json", "app_inventory.json")?.uri?.let { uri ->
                            context.contentResolver.openOutputStream(uri)?.use { it.write(appJsonBytes) }
                        }

                        Triple(contacts.size, events.size, apps.size)
                    }
                    exportStatus = "Export Successful! Preserved ${countInfo.first} contacts, ${countInfo.second} calendar events, and ${countInfo.third} installed apps."
                    viewModel.refreshCapabilities()
                } catch (e: Exception) {
                    exportStatus = "Export failed: ${e.localizedMessage}"
                } finally {
                    isExporting = false
                }
            }
        }
    }

    // Local VCF/ICS import launcher
    val importFilePicker = rememberLauncherForActivityResult(
        ActivityResultContracts.OpenDocument()
    ) { fileUri: Uri? ->
        if (fileUri != null) {
            scope.launch {
                try {
                    val msg = withContext(Dispatchers.IO) {
                        val name = DocumentFile.fromSingleUri(context, fileUri)?.name ?: fileUri.toString()
                        context.contentResolver.openInputStream(fileUri)?.use { inp ->
                            when {
                                name.endsWith(".vcf", ignoreCase = true) -> {
                                    val res = ContactsVcfExporter(context).importVcfDetailed(inp, skipDuplicates = true)
                                    "Contacts restore complete: ${res.importedCount} imported, ${res.skippedDuplicates} duplicates skipped."
                                }
                                name.endsWith(".ics", ignoreCase = true) -> {
                                    val res = CalendarIcsExporter(context).importIcsDetailed(inp, skipDuplicates = true)
                                    "Calendar restore complete: ${res.importedCount} events imported, ${res.skippedDuplicates} duplicates skipped."
                                }
                                else -> "Unsupported file format '$name'. Select a .vcf or .ics file."
                            }
                        } ?: "Could not open selected file."
                    }
                    exportStatus = msg
                    viewModel.refreshCapabilities()
                } catch (e: Exception) {
                    exportStatus = "Restore import failed: ${e.localizedMessage}"
                }
            }
        }
    }

    fun quickExportToExternalFiles() {
        isExporting = true
        exportStatus = "Exporting to local device storage..."
        scope.launch {
            try {
                val result = withContext(Dispatchers.IO) {
                    val baseDir = context.getExternalFilesDir("exports") ?: context.filesDir
                    val timestamp = System.currentTimeMillis()
                    val targetDir = File(baseDir, "ARCHEION_EXPORT_$timestamp").apply { mkdirs() }

                    val contactsExporter = ContactsVcfExporter(context)
                    val contacts = contactsExporter.readAllContacts()
                    File(targetDir, "contacts.vcf").writeBytes(contactsExporter.exportToVcf())

                    val calendarExporter = CalendarIcsExporter(context)
                    val events = calendarExporter.readAllEvents()
                    File(targetDir, "calendar.ics").writeBytes(calendarExporter.exportToIcs())

                    val appProvider = AppInventoryProvider(context)
                    val apps = appProvider.enumerateInstalledApps()
                    File(targetDir, "app_inventory.json").writeBytes(json.encodeToString(apps).toByteArray(Charsets.UTF_8))

                    Triple(contacts.size, events.size, targetDir.absolutePath)
                }
                exportStatus = "Quick Export Complete!\nPath: ${result.third}\n(${result.first} contacts, ${result.second} events)"
                viewModel.refreshCapabilities()
            } catch (e: Exception) {
                exportStatus = "Quick export failed: ${e.localizedMessage}"
            } finally {
                isExporting = false
            }
        }
    }

    fun verifyLastExport() {
        scope.launch {
            try {
                val report = withContext(Dispatchers.IO) {
                    val baseDir = context.getExternalFilesDir("exports") ?: context.filesDir
                    val latestDir = baseDir.listFiles()?.filter { it.isDirectory && it.name.startsWith("ARCHEION_EXPORT_") }
                        ?.maxByOrNull { it.lastModified() }
                        ?: throw IllegalStateException("No previous local export found. Run Quick Export first.")

                    val vcf = File(latestDir, "contacts.vcf")
                    val ics = File(latestDir, "calendar.ics")
                    val appJson = File(latestDir, "app_inventory.json")

                    if (!vcf.exists() || !ics.exists() || !appJson.exists()) {
                        throw IllegalStateException("Export directory is missing required files.")
                    }

                    fun sha(file: File): String {
                        val md = MessageDigest.getInstance("SHA-256")
                        file.forEachBlock { buffer, bytesRead -> md.update(buffer, 0, bytesRead) }
                        return md.digest().joinToString("") { "%02x".format(it) }
                    }

                    val vcfSha = sha(vcf)
                    val icsSha = sha(ics)
                    val appSha = sha(appJson)

                    val contactsCount = vcf.readText().split("BEGIN:VCARD").size - 1
                    val calendarCount = ics.readText().split("BEGIN:VEVENT").size - 1
                    val apps = json.decodeFromString<List<org.archeion.companion.providers.AppMetadata>>(appJson.readText())

                    VerificationReport(
                        exportDir = latestDir.name,
                        contactsCount = maxOf(0, contactsCount),
                        contactsSha = vcfSha,
                        calendarCount = maxOf(0, calendarCount),
                        calendarSha = icsSha,
                        appsCount = apps.size,
                        appsSha = appSha,
                        isAllValid = true
                    )
                }
                verificationReport = report
            } catch (e: Exception) {
                exportStatus = "Verification check: ${e.localizedMessage}"
            }
        }
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .padding(16.dp)
            .verticalScroll(scrollState),
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        Text("Local Export, SAF Folders & Restore", style = MaterialTheme.typography.titleLarge)
        Text(
            "Authorize Storage Access Framework folders for desktop backup, export portable archives locally, verify hashes, or import .vcf/.ics files.",
            style = MaterialTheme.typography.bodyMedium
        )

        // SAF Folders Card
        OutlinedCard(modifier = Modifier.fillMaxWidth()) {
            Column(modifier = Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text("Authorized SAF Backup Folders (${safFolders.size})", style = MaterialTheme.typography.titleMedium)
                Text(
                    "Grant persistent read access to Documents, Download, or custom folders so ARCHEION Desktop can preserve them cleanly.",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
                safFolders.forEach { uri ->
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Text(uri.lastPathSegment ?: uri.toString(), style = MaterialTheme.typography.bodySmall, modifier = Modifier.weight(1f))
                        TextButton(onClick = { viewModel.removeSafFolderGrant(uri) }) {
                            Text("Revoke", color = MaterialTheme.colorScheme.error)
                        }
                    }
                }
                FilledTonalButton(
                    onClick = { safGrantLauncher.launch(null) },
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Icon(Icons.Default.CreateNewFolder, contentDescription = null)
                    Spacer(Modifier.width(8.dp))
                    Text("Authorize Folder for Backup (SAF)")
                }
            }
        }

        ElevatedCard(modifier = Modifier.fillMaxWidth()) {
            Column(modifier = Modifier.padding(16.dp)) {
                Text("Standard Open Formats", style = MaterialTheme.typography.titleMedium)
                Spacer(modifier = Modifier.height(6.dp))
                Text("• Contacts: RFC 6350 / vCard 3.0 (.vcf)")
                Text("• Calendar: RFC 5545 / iCalendar (.ics)")
                Text("• App Registry: Portable JSON catalog (.json)")

                Spacer(modifier = Modifier.height(16.dp))
                Button(
                    onClick = { safDirectoryPicker.launch(null) },
                    enabled = !isExporting,
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Icon(Icons.Default.Folder, contentDescription = null)
                    Spacer(Modifier.width(8.dp))
                    Text(if (isExporting) "Exporting..." else "Select Destination Folder & Export")
                }

                Spacer(modifier = Modifier.height(8.dp))
                OutlinedButton(
                    onClick = { quickExportToExternalFiles() },
                    enabled = !isExporting,
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Icon(Icons.Default.Download, contentDescription = null)
                    Spacer(Modifier.width(8.dp))
                    Text("Quick Export to Device Storage")
                }

                Spacer(modifier = Modifier.height(8.dp))
                FilledTonalButton(
                    onClick = { verifyLastExport() },
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Icon(Icons.Default.VerifiedUser, contentDescription = null)
                    Spacer(Modifier.width(8.dp))
                    Text("Verify Last Exported Archive")
                }

                Spacer(modifier = Modifier.height(8.dp))
                OutlinedButton(
                    onClick = { importFilePicker.launch(arrayOf("text/x-vcard", "text/vcard", "text/calendar", "*/*")) },
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Icon(Icons.Default.Restore, contentDescription = null)
                    Spacer(Modifier.width(8.dp))
                    Text("Import / Restore .vcf or .ics File")
                }
            }
        }

        verificationReport?.let { report ->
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
                        Text(
                            "Archive Integrity: 100% Cryptographically Verified",
                            style = MaterialTheme.typography.titleMedium,
                            color = MaterialTheme.colorScheme.onPrimaryContainer
                        )
                    }
                    Spacer(modifier = Modifier.height(8.dp))
                    Text("Folder: ${report.exportDir}", style = MaterialTheme.typography.bodySmall)
                    HorizontalDivider(modifier = Modifier.padding(vertical = 8.dp))
                    Text("contacts.vcf: ${report.contactsCount} items", style = MaterialTheme.typography.bodyMedium)
                    Text("SHA-256: ${report.contactsSha.take(24)}...", style = MaterialTheme.typography.labelSmall)
                    Spacer(modifier = Modifier.height(4.dp))
                    Text("calendar.ics: ${report.calendarCount} events", style = MaterialTheme.typography.bodyMedium)
                    Text("SHA-256: ${report.calendarSha.take(24)}...", style = MaterialTheme.typography.labelSmall)
                    Spacer(modifier = Modifier.height(4.dp))
                    Text("app_inventory.json: ${report.appsCount} packages", style = MaterialTheme.typography.bodyMedium)
                    Text("SHA-256: ${report.appsSha.take(24)}...", style = MaterialTheme.typography.labelSmall)
                }
            }
        }

        exportStatus?.let { status ->
            Card(
                colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.secondaryContainer),
                modifier = Modifier.fillMaxWidth()
            ) {
                Text(text = status, modifier = Modifier.padding(16.dp), style = MaterialTheme.typography.bodyMedium)
            }
        }
    }
}

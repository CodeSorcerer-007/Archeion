package org.archeion.companion.network

import android.content.Context
import android.content.pm.PackageManager
import android.os.Build
import android.util.Log
import androidx.core.content.ContextCompat
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import org.archeion.companion.protocol.*
import org.archeion.companion.providers.AppInventoryProvider
import org.archeion.companion.providers.CalendarIcsExporter
import org.archeion.companion.providers.ContactsVcfExporter
import org.archeion.companion.providers.MediaStoreProvider
import org.archeion.companion.providers.RestoreSaveOutcome
import org.archeion.companion.service.TransferForegroundService
import java.io.File
import java.io.FileOutputStream
import java.io.InputStream
import java.io.OutputStream
import java.net.Inet4Address
import java.net.NetworkInterface
import java.net.ServerSocket
import java.net.Socket
import java.security.MessageDigest
import java.util.UUID

enum class BridgeState {
    Stopped,
    Listening,
    Connected,
    Transferring
}

private data class StreamingTask(
    val logicalPath: String,
    val category: String,
    val expectedSizeBytes: Long,
    val openStream: () -> InputStream?
)

class DesktopBridgeServer(
    private val context: Context,
    private val trustManager: PairingAndTrustManager,
    private val port: Int = 8742
) {
    companion object {
        private const val TAG = "ArcheionBridge"
    }

    private val scope = CoroutineScope(Dispatchers.IO + Job())
    private var serverSocket: ServerSocket? = null
    private var serverJob: Job? = null

    private val json = Json { ignoreUnknownKeys = true; encodeDefaults = true }

    private val _bridgeState = MutableStateFlow(BridgeState.Stopped)
    val bridgeState: StateFlow<BridgeState> = _bridgeState.asStateFlow()

    @Volatile
    private var cancelRequested = false

    private val mediaProvider = MediaStoreProvider(context)
    private val contactsExporter = ContactsVcfExporter(context)
    private val calendarExporter = CalendarIcsExporter(context)
    private val appProvider = AppInventoryProvider(context)
    private val nsdManager = ArcheionNsdManager(context)

    fun start() {
        if (serverJob != null && serverJob?.isActive == true) return

        serverJob = scope.launch {
            try {
                serverSocket = ServerSocket(port)
                _bridgeState.value = BridgeState.Listening
                Log.i(TAG, "ARCHEION Bridge Server started listening on port $port")
                nsdManager.registerService(port)

                while (isActive) {
                    val clientSocket = serverSocket?.accept() ?: break
                    scope.launch {
                        handleClientConnection(clientSocket)
                    }
                }
            } catch (e: Exception) {
                Log.e(TAG, "Server socket exception: ${e.message}", e)
                _bridgeState.value = BridgeState.Stopped
            }
        }
    }

    fun stop() {
        cancelRequested = true
        try {
            nsdManager.unregisterService()
            serverSocket?.close()
            serverJob?.cancel()
            Log.i(TAG, "ARCHEION Bridge Server stopped")
        } catch (e: Exception) {
            Log.w(TAG, "Error while stopping bridge: ${e.message}")
        }
        _bridgeState.value = BridgeState.Stopped
    }

    fun cancelActiveTransfer() {
        cancelRequested = true
        TransferForegroundService.completeTransfer()
        TransferForegroundService.stopTransferService(context)
    }

    fun getLocalWifiIpAddress(): String? {
        return try {
            val interfaces = NetworkInterface.getNetworkInterfaces() ?: return null
            for (intf in interfaces) {
                if (!intf.isUp || intf.isLoopback) continue
                for (addr in intf.inetAddresses) {
                    if (addr is Inet4Address && !addr.isLoopbackAddress) {
                        return addr.hostAddress
                    }
                }
            }
            null
        } catch (_: Exception) {
            null
        }
    }

    private fun handleClientConnection(socket: Socket) {
        val isLoopback = socket.inetAddress?.isLoopbackAddress == true
        var sessionToken: String? = null
        var isAuthenticated = false

        _bridgeState.value = BridgeState.Connected
        Log.i(TAG, "Accepted connection from ${socket.inetAddress?.hostAddress} (loopback=$isLoopback)")

        socket.use { s ->
            val input = s.getInputStream()
            val output = s.getOutputStream()

            try {
                while (scope.isActive && !s.isClosed) {
                    val (header, payload) = ProtocolFraming.readPacket(input)
                    Log.d(TAG, "Received packet type: 0x${header.messageType.toString(16)} (seq=${header.sequenceNumber}, len=${header.payloadLength})")

                    when (header.messageType) {
                        MessageTypes.HANDSHAKE_REQUEST -> {
                            val req = runCatching {
                                json.decodeFromString<HandshakeRequest>(String(payload, Charsets.UTF_8))
                            }.getOrNull()

                            val mustPair = !isLoopback || trustManager.requirePairingOnUsb
                            val hasValidTrust = !mustPair || trustManager.isTrustedToken(req?.clientId, req?.pairingToken)

                            if (hasValidTrust) {
                                sessionToken = UUID.randomUUID().toString()
                                isAuthenticated = true
                                val response = HandshakeResponse(
                                    accepted = true,
                                    sessionToken = sessionToken!!,
                                    deviceFingerprint = Build.FINGERPRINT,
                                    pairingRequired = false
                                )
                                ProtocolFraming.writePacket(output, MessageTypes.HANDSHAKE_RESPONSE, json.encodeToString(response).toByteArray(Charsets.UTF_8), header.sequenceNumber)
                                Log.i(TAG, "Handshake accepted (authenticated=$isAuthenticated, loopback=$isLoopback).")
                            } else {
                                isAuthenticated = false
                                val response = HandshakeResponse(
                                    accepted = false,
                                    sessionToken = "",
                                    deviceFingerprint = "PAIRING_REQUIRED",
                                    pairingRequired = true
                                )
                                ProtocolFraming.writePacket(output, MessageTypes.HANDSHAKE_RESPONSE, json.encodeToString(response).toByteArray(Charsets.UTF_8), header.sequenceNumber)
                                Log.w(TAG, "Unpaired peer handshake declined pending PIN pairing.")
                            }
                        }

                        MessageTypes.PAIRING_REQUEST -> {
                            val req = json.decodeFromString<PairingRequest>(String(payload, Charsets.UTF_8))
                            val issuedToken = trustManager.verifyAndPair(req.clientId, req.clientName, req.pairingPin)
                            val resp = if (issuedToken != null) {
                                sessionToken = UUID.randomUUID().toString()
                                isAuthenticated = true
                                PairingResponse(accepted = true, pairingToken = issuedToken)
                            } else {
                                PairingResponse(accepted = false, errorMessage = "Invalid or expired pairing PIN.")
                            }
                            ProtocolFraming.writePacket(output, MessageTypes.PAIRING_RESPONSE, json.encodeToString(resp).toByteArray(Charsets.UTF_8), header.sequenceNumber)
                        }

                        MessageTypes.CAPABILITY_REPORT -> {
                            if (!isAuthenticated) {
                                sendError(output, "Authentication required before querying device capabilities.")
                                continue
                            }
                            val report = buildCapabilityReport()
                            ProtocolFraming.writePacket(output, MessageTypes.CAPABILITY_REPORT, json.encodeToString(report).toByteArray(Charsets.UTF_8), header.sequenceNumber)
                        }

                        MessageTypes.START_BACKUP -> {
                            val request = json.decodeFromString<StartBackupRequest>(String(payload, Charsets.UTF_8))
                            if (!isAuthenticated || sessionToken == null || request.sessionToken != sessionToken) {
                                sendError(output, "Invalid or unauthenticated session token for START_BACKUP.")
                                continue
                            }

                            cancelRequested = false
                            _bridgeState.value = BridgeState.Transferring
                            TransferForegroundService.startTransferService(context) {
                                cancelRequested = true
                            }

                            val ack = StartBackupAck(accepted = true, requestedCategories = request.requestedCategories)
                            ProtocolFraming.writePacket(output, MessageTypes.START_BACKUP_ACK, json.encodeToString(ack).toByteArray(Charsets.UTF_8), header.sequenceNumber)

                            executeBackupStreaming(output, input, request.requestedCategories)

                            TransferForegroundService.stopTransferService(context)
                            _bridgeState.value = BridgeState.Connected
                        }

                        MessageTypes.CANCEL_BACKUP -> {
                            cancelRequested = true
                            Log.i(TAG, "Backup cancellation requested by desktop.")
                        }

                        MessageTypes.RESTORE_START -> {
                            val req = json.decodeFromString<RestoreStartRequest>(String(payload, Charsets.UTF_8))
                            if (!isAuthenticated || sessionToken == null || req.sessionToken != sessionToken) {
                                sendError(output, "Invalid or unauthenticated session token for RESTORE_START.")
                                continue
                            }
                            _bridgeState.value = BridgeState.Transferring
                            TransferForegroundService.startTransferService(context) {
                                cancelRequested = true
                            }
                            ProtocolFraming.writePacket(output, MessageTypes.RESTORE_CHUNK_ACK, """{"accepted":true}""".toByteArray(Charsets.UTF_8), header.sequenceNumber)
                            executeRestoreReceiving(input, output, req)
                            TransferForegroundService.stopTransferService(context)
                            _bridgeState.value = BridgeState.Connected
                        }

                        MessageTypes.SESSION_COMPLETE -> {
                            Log.i(TAG, "Session completion acknowledged by client.")
                            TransferForegroundService.completeTransfer()
                            break
                        }

                        else -> {
                            Log.w(TAG, "Unknown message type received: ${header.messageType}")
                        }
                    }
                }
            } catch (e: Exception) {
                if (e is IllegalStateException && e.message?.contains("End of stream") == true) {
                    Log.i(TAG, "Bridge client disconnected normally.")
                } else {
                    Log.e(TAG, "Error during bridge session handling: ${e.message}", e)
                    sendError(output, e.message ?: "Bridge session error")
                }
                TransferForegroundService.completeTransfer()
                TransferForegroundService.stopTransferService(context)
            } finally {
                _bridgeState.value = if (serverSocket?.isClosed == false) BridgeState.Listening else BridgeState.Stopped
            }
        }
    }

    private fun executeBackupStreaming(output: OutputStream, input: InputStream, categories: List<String>) {
        val tasks = mutableListOf<StreamingTask>()

        if (categories.contains("DeviceIdentity")) {
            val reportJson = json.encodeToString(buildCapabilityReport()).toByteArray(Charsets.UTF_8)
            tasks.add(StreamingTask("device_identity.json", "DeviceIdentity", reportJson.size.toLong()) { reportJson.inputStream() })
        }

        if (categories.contains("Contacts")) {
            try {
                val vcfBytes = contactsExporter.exportToVcf()
                tasks.add(StreamingTask("contacts.vcf", "Contacts", vcfBytes.size.toLong()) { vcfBytes.inputStream() })
            } catch (e: Exception) {
                Log.w(TAG, "Contacts export skipped: ${e.message}")
            }
        }

        if (categories.contains("Calendar")) {
            try {
                val icsBytes = calendarExporter.exportToIcs()
                tasks.add(StreamingTask("calendar.ics", "Calendar", icsBytes.size.toLong()) { icsBytes.inputStream() })
            } catch (e: Exception) {
                Log.w(TAG, "Calendar export skipped: ${e.message}")
            }
        }

        if (categories.contains("Photos")) {
            for (item in mediaProvider.queryImages()) {
                tasks.add(StreamingTask(item.logicalPath, "Photos", item.sizeBytes) { mediaProvider.openInputStream(item) })
            }
        }

        if (categories.contains("Videos")) {
            for (item in mediaProvider.queryVideos()) {
                tasks.add(StreamingTask(item.logicalPath, "Videos", item.sizeBytes) { mediaProvider.openInputStream(item) })
            }
        }

        if (categories.contains("Audio")) {
            for (item in mediaProvider.queryAudio()) {
                tasks.add(StreamingTask(item.logicalPath, "Audio", item.sizeBytes) { mediaProvider.openInputStream(item) })
            }
        }

        if (categories.contains("Downloads") || categories.contains("Documents")) {
            for (item in mediaProvider.queryDocuments()) {
                val cat = if (categories.contains("Downloads")) "Downloads" else "Documents"
                tasks.add(StreamingTask(item.logicalPath, cat, item.sizeBytes) { mediaProvider.openInputStream(item) })
            }
        }

        if (categories.contains("UserFolders") || categories.contains("Documents") || categories.contains("Downloads")) {
            val safUris = trustManager.getSafFolderUris()
            if (safUris.isNotEmpty()) {
                for (item in mediaProvider.querySafFolderItems(safUris, "UserFolders")) {
                    tasks.add(StreamingTask(item.logicalPath, "UserFolders", item.sizeBytes) { mediaProvider.openInputStream(item) })
                }
            }
        }

        if (categories.contains("AppInventory")) {
            val apps = appProvider.enumerateInstalledApps()
            val appsJson = json.encodeToString(apps).toByteArray(Charsets.UTF_8)
            tasks.add(StreamingTask("app_inventory.json", "AppInventory", appsJson.size.toLong()) { appsJson.inputStream() })
        }

        if (categories.contains("Apks")) {
            val userApps = appProvider.enumerateInstalledApps().filter { !it.isSystemApp }
            for (app in userApps) {
                tasks.add(StreamingTask("${app.packageName}/base.apk", "Apks", app.baseApkSizeBytes) { appProvider.openApkStream(app) })
            }
        }

        val totalItems = tasks.size.toLong()
        val totalExpectedBytes = tasks.sumOf { it.expectedSizeBytes }
        var processedItems = 0L
        var failedItems = 0L
        var processedBytes = 0L
        val startMs = System.currentTimeMillis()
        val chunkBuffer = ByteArray(65536)

        for (task in tasks) {
            if (cancelRequested) {
                val summary = SessionSummary(totalItems, processedBytes, processedItems, failedItems)
                TransferForegroundService.recordCompletion(summary, "CANCELLED BY USER")
                trustManager.recordSession(
                    TransferSessionRecord(UUID.randomUUID().toString(), System.currentTimeMillis(), "Cancelled", totalItems, processedItems, failedItems, processedBytes, "Cancelled after $processedItems items")
                )
                sendError(output, "Transfer cancelled by user.")
                return
            }

            try {
                // Pass 1: Bounded streaming SHA-256 and exact byte length (0 large allocations)
                val digestResult = computeStreamDigestAndLength(task.openStream, chunkBuffer)
                if (digestResult == null) {
                    failedItems++
                    continue
                }
                val (exactSize, sha256) = digestResult

                val itemHeader = ItemMetadataHeader(
                    logicalPath = task.logicalPath,
                    category = task.category,
                    sizeBytes = exactSize,
                    sha256 = sha256,
                    lastModifiedUtc = System.currentTimeMillis()
                )
                ProtocolFraming.writePacket(output, MessageTypes.ITEM_HEADER, json.encodeToString(itemHeader).toByteArray(Charsets.UTF_8), processedItems)

                // Pass 2: Stream 64 KB chunks from disk/provider
                task.openStream()?.use { stream ->
                    var seq = 0L
                    var read: Int
                    while (stream.read(chunkBuffer).also { read = it } != -1) {
                        if (cancelRequested) {
                            throw IllegalStateException("Transfer cancelled by user")
                        }
                        val chunk = if (read == chunkBuffer.size) chunkBuffer else chunkBuffer.copyOfRange(0, read)
                        ProtocolFraming.writePacket(output, MessageTypes.CHUNK_DATA, chunk, seq)

                        val (ackHeader, _) = ProtocolFraming.readPacket(input)
                        if (ackHeader.messageType == MessageTypes.CANCEL_BACKUP) {
                            cancelRequested = true
                            throw IllegalStateException("Transfer cancelled by desktop")
                        }
                        if (ackHeader.messageType != MessageTypes.CHUNK_ACK) {
                            throw IllegalStateException("Expected CHUNK_ACK, received 0x${ackHeader.messageType.toString(16)}")
                        }

                        seq++
                        processedBytes += read
                        val elapsedSec = ((System.currentTimeMillis() - startMs).coerceAtLeast(100L)) / 1000.0
                        val bps = (processedBytes / elapsedSec).toLong()
                        TransferForegroundService.updateProgress(
                            itemName = task.logicalPath,
                            category = task.category,
                            processedBytes = processedBytes,
                            totalBytes = maxOf(totalExpectedBytes, processedBytes),
                            processedItems = processedItems,
                            totalItems = totalItems,
                            bytesPerSecond = bps
                        )
                    }
                }

                ProtocolFraming.writePacket(output, MessageTypes.ITEM_END, ByteArray(0), processedItems)
                processedItems++
            } catch (e: Exception) {
                if (cancelRequested) {
                    val summary = SessionSummary(totalItems, processedBytes, processedItems, failedItems)
                    TransferForegroundService.recordCompletion(summary, "CANCELLED BY USER")
                    trustManager.recordSession(
                        TransferSessionRecord(UUID.randomUUID().toString(), System.currentTimeMillis(), "Cancelled", totalItems, processedItems, failedItems, processedBytes, "Cancelled by user")
                    )
                    sendError(output, "Transfer cancelled by user.")
                    return
                }
                Log.w(TAG, "Failed streaming item ${task.logicalPath}: ${e.message}")
                failedItems++
            }
        }

        val summary = SessionSummary(totalItems, processedBytes, processedItems, failedItems)
        val label = if (failedItems == 0L) "COMPLETED SUCCESSFULLY" else "COMPLETED WITH WARNINGS"
        ProtocolFraming.writePacket(output, MessageTypes.SESSION_COMPLETE, json.encodeToString(summary).toByteArray(Charsets.UTF_8), 0)
        TransferForegroundService.recordCompletion(summary, label)
        trustManager.recordSession(
            TransferSessionRecord(
                id = UUID.randomUUID().toString(),
                timestampMs = System.currentTimeMillis(),
                status = if (failedItems == 0L) "Completed" else "Partial",
                totalItems = totalItems,
                successfulItems = processedItems,
                failedItems = failedItems,
                totalBytes = processedBytes,
                summary = "Streamed ${categories.joinToString(", ")}"
            )
        )
    }

    private fun executeRestoreReceiving(input: InputStream, output: OutputStream, req: RestoreStartRequest) {
        var restored = 0L
        var skipped = 0L
        var failed = 0L
        var currentTempFile: File? = null
        var currentFos: FileOutputStream? = null
        var currentHasher: MessageDigest? = null
        var currentHeader: ItemMetadataHeader? = null

        try {
            var remainingItems = req.totalItems
            while (remainingItems > 0 && !cancelRequested) {
                val (pktHeader, pktPayload) = ProtocolFraming.readPacket(input)
                when (pktHeader.messageType) {
                    MessageTypes.RESTORE_ITEM_HEADER -> {
                        currentHeader = json.decodeFromString<ItemMetadataHeader>(String(pktPayload, Charsets.UTF_8))
                        currentTempFile = File(context.cacheDir, "restore_${UUID.randomUUID()}.tmp")
                        currentFos = FileOutputStream(currentTempFile)
                        currentHasher = MessageDigest.getInstance("SHA-256")
                    }
                    MessageTypes.RESTORE_CHUNK_DATA -> {
                        currentFos?.write(pktPayload)
                        currentHasher?.update(pktPayload)
                        ProtocolFraming.writePacket(output, MessageTypes.RESTORE_CHUNK_ACK, """{"acknowledged":true}""".toByteArray(Charsets.UTF_8), pktHeader.sequenceNumber)
                    }
                    MessageTypes.RESTORE_ITEM_END -> {
                        currentFos?.flush()
                        currentFos?.close()
                        currentFos = null

                        val itemHdr = currentHeader
                        val tempFile = currentTempFile
                        val computedSha = currentHasher?.digest()?.joinToString("") { "%02x".format(it) } ?: ""

                        if (itemHdr != null && tempFile != null && tempFile.exists()) {
                            if (itemHdr.sha256.isNotBlank() && !itemHdr.sha256.equals(computedSha, ignoreCase = true)) {
                                failed++
                            } else {
                                val skipDup = !req.conflictPolicy.equals("Replace", ignoreCase = true)
                                when {
                                    itemHdr.category.equals("Contacts", ignoreCase = true) || itemHdr.logicalPath.endsWith(".vcf", ignoreCase = true) -> {
                                        val res = tempFile.inputStream().use { contactsExporter.importVcfDetailed(it, skipDuplicates = skipDup) }
                                        if (res.importedCount > 0) restored++ else if (res.skippedDuplicates > 0) skipped++ else failed++
                                    }
                                    itemHdr.category.equals("Calendar", ignoreCase = true) || itemHdr.logicalPath.endsWith(".ics", ignoreCase = true) -> {
                                        val res = tempFile.inputStream().use { calendarExporter.importIcsDetailed(it, skipDuplicates = skipDup) }
                                        if (res.importedCount > 0) restored++ else if (res.skippedDuplicates > 0) skipped++ else failed++
                                    }
                                    else -> {
                                        when (mediaProvider.saveRestoredFile(itemHdr.logicalPath, tempFile, req.conflictPolicy)) {
                                            RestoreSaveOutcome.Restored -> restored++
                                            RestoreSaveOutcome.Skipped -> skipped++
                                            RestoreSaveOutcome.Failed -> failed++
                                        }
                                    }
                                }
                            }
                            tempFile.delete()
                        } else {
                            failed++
                        }

                        currentTempFile = null
                        currentHeader = null
                        currentHasher = null
                        remainingItems--
                        TransferForegroundService.updateProgress(
                            itemName = itemHdr?.logicalPath ?: "item",
                            category = itemHdr?.category ?: "Restore",
                            processedBytes = restored,
                            totalBytes = req.totalItems,
                            processedItems = restored + skipped + failed,
                            totalItems = req.totalItems
                        )
                    }
                }
            }

            val summary = RestoreCompleteSummary(
                restoredItems = restored,
                skippedItems = skipped,
                failedItems = failed,
                message = "Restored $restored item(s), skipped $skipped duplicate(s), failed $failed."
            )
            ProtocolFraming.writePacket(output, MessageTypes.RESTORE_COMPLETE, json.encodeToString(summary).toByteArray(Charsets.UTF_8), 0)
            trustManager.recordSession(
                TransferSessionRecord(UUID.randomUUID().toString(), System.currentTimeMillis(), "Restore", req.totalItems, restored, failed, 0, summary.message)
            )
        } finally {
            try { currentFos?.close() } catch (_: Exception) {}
            try { currentTempFile?.delete() } catch (_: Exception) {}
        }
    }

    private fun computeStreamDigestAndLength(openStream: () -> InputStream?, buffer: ByteArray): Pair<Long, String>? {
        val stream = openStream() ?: return null
        val md = MessageDigest.getInstance("SHA-256")
        var total = 0L
        stream.use { inp ->
            var read: Int
            while (inp.read(buffer).also { read = it } != -1) {
                md.update(buffer, 0, read)
                total += read
            }
        }
        val hex = md.digest().joinToString("") { "%02x".format(it) }
        return total to hex
    }

    private fun sendError(output: OutputStream, message: String) {
        try {
            val safe = message.replace("\"", "\\\"")
            ProtocolFraming.writePacket(output, MessageTypes.ERROR, """{"error":"$safe"}""".toByteArray(Charsets.UTF_8))
        } catch (_: Exception) {}
    }

    fun buildCapabilityReport(): DeviceCapabilityReport {
        val permissions = mutableMapOf<String, Boolean>()
        val checkPerm = { perm: String ->
            ContextCompat.checkSelfPermission(context, perm) == PackageManager.PERMISSION_GRANTED
        }

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            permissions["android.permission.READ_MEDIA_IMAGES"] = checkPerm(android.Manifest.permission.READ_MEDIA_IMAGES)
            permissions["android.permission.READ_MEDIA_VIDEO"] = checkPerm(android.Manifest.permission.READ_MEDIA_VIDEO)
            permissions["android.permission.READ_MEDIA_AUDIO"] = checkPerm(android.Manifest.permission.READ_MEDIA_AUDIO)
            permissions["android.permission.POST_NOTIFICATIONS"] = checkPerm(android.Manifest.permission.POST_NOTIFICATIONS)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
                permissions["android.permission.READ_MEDIA_VISUAL_USER_SELECTED"] = checkPerm("android.permission.READ_MEDIA_VISUAL_USER_SELECTED")
            }
        } else {
            permissions["android.permission.READ_EXTERNAL_STORAGE"] = checkPerm(android.Manifest.permission.READ_EXTERNAL_STORAGE)
        }

        permissions["android.permission.READ_CONTACTS"] = checkPerm(android.Manifest.permission.READ_CONTACTS)
        permissions["android.permission.WRITE_CONTACTS"] = checkPerm(android.Manifest.permission.WRITE_CONTACTS)
        permissions["android.permission.READ_CALENDAR"] = checkPerm(android.Manifest.permission.READ_CALENDAR)
        permissions["android.permission.WRITE_CALENDAR"] = checkPerm(android.Manifest.permission.WRITE_CALENDAR)
        permissions["SAF_USER_FOLDERS"] = trustManager.getSafFolderUris().isNotEmpty()

        val supported = mutableListOf(
            "DeviceIdentity",
            "Photos",
            "Videos",
            "Audio",
            "Documents (SAF)",
            "Downloads",
            "UserFolders (SAF)",
            "Contacts",
            "Calendar",
            "AppInventory",
            "Apks"
        )

        val restricted = mapOf(
            "AppInternalData" to "Prohibited without root access by Android Linux UID sandbox and SELinux.",
            "SmsMessages" to "Requires default SMS handler role; blocked in standard non-root mode.",
            "CallLogs" to "Requires privileged dialer role; blocked in standard non-root mode.",
            "WifiPasswords" to "Stored in protected keystore/wpa_supplicant partition; inaccessible without root."
        )

        return DeviceCapabilityReport(
            deviceId = Build.MODEL,
            manufacturer = Build.MANUFACTURER,
            model = Build.MODEL,
            product = Build.PRODUCT,
            androidVersion = Build.VERSION.RELEASE,
            apiLevel = Build.VERSION.SDK_INT,
            buildFingerprint = Build.FINGERPRINT,
            isRooted = checkIsRooted(),
            grantedPermissions = permissions,
            supportedCategories = supported,
            restrictedCategories = restricted
        )
    }

    private fun checkIsRooted(): Boolean {
        val paths = arrayOf(
            "/system/app/Superuser.apk", "/sbin/su", "/system/bin/su", "/system/xbin/su",
            "/data/local/xbin/su", "/data/local/bin/su", "/system/sd/xbin/su",
            "/system/bin/failsafe/su", "/data/local/su"
        )
        return paths.any { File(it).exists() }
    }
}

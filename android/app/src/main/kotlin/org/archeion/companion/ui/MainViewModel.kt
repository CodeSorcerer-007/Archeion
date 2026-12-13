package org.archeion.companion.ui

import android.app.Application
import android.content.Intent
import android.net.Uri
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import org.archeion.companion.network.BridgeState
import org.archeion.companion.network.DesktopBridgeServer
import org.archeion.companion.network.PairingAndTrustManager
import org.archeion.companion.network.TransferSessionRecord
import org.archeion.companion.network.TrustedHostEntry
import org.archeion.companion.protocol.DeviceCapabilityReport
import org.archeion.companion.providers.AppInventoryProvider
import org.archeion.companion.providers.CalendarIcsExporter
import org.archeion.companion.providers.ContactsVcfExporter
import org.archeion.companion.providers.MediaStoreProvider
import org.archeion.companion.service.TransferForegroundService
import org.archeion.companion.service.TransferState

data class CategoryInventory(
    val photosCount: Int = 0,
    val videosCount: Int = 0,
    val audioCount: Int = 0,
    val contactsCount: Int = 0,
    val calendarEventsCount: Int = 0,
    val installedAppsCount: Int = 0,
    val safFoldersCount: Int = 0,
    val safFilesCount: Int = 0,
    val isScanning: Boolean = false
)

class MainViewModel(application: Application) : AndroidViewModel(application) {

    private val trustManager = PairingAndTrustManager(application)
    private val bridgeServer = DesktopBridgeServer(application, trustManager)
    private val mediaStoreProvider = MediaStoreProvider(application)
    private val contactsExporter = ContactsVcfExporter(application)
    private val calendarExporter = CalendarIcsExporter(application)
    private val appInventoryProvider = AppInventoryProvider(application)

    val bridgeState: StateFlow<BridgeState> = bridgeServer.bridgeState
    val transferState: StateFlow<TransferState> = TransferForegroundService.transferState

    private val _capabilities = MutableStateFlow<DeviceCapabilityReport?>(null)
    val capabilities: StateFlow<DeviceCapabilityReport?> = _capabilities.asStateFlow()

    private val _inventory = MutableStateFlow(CategoryInventory())
    val inventory: StateFlow<CategoryInventory> = _inventory.asStateFlow()

    private val _welcomeDismissed = MutableStateFlow(trustManager.welcomeDismissed)
    val welcomeDismissed: StateFlow<Boolean> = _welcomeDismissed.asStateFlow()

    private val _activePin = MutableStateFlow<Pair<String, Long>?>(trustManager.getActivePairingPin())
    val activePin: StateFlow<Pair<String, Long>?> = _activePin.asStateFlow()

    private val _trustedHosts = MutableStateFlow(trustManager.getTrustedHosts())
    val trustedHosts: StateFlow<List<TrustedHostEntry>> = _trustedHosts.asStateFlow()

    private val _requireUsbPairing = MutableStateFlow(trustManager.requirePairingOnUsb)
    val requireUsbPairing: StateFlow<Boolean> = _requireUsbPairing.asStateFlow()

    private val _safFolderUris = MutableStateFlow(trustManager.getSafFolderUris())
    val safFolderUris: StateFlow<List<Uri>> = _safFolderUris.asStateFlow()

    private val _sessionHistory = MutableStateFlow(trustManager.getSessionHistory())
    val sessionHistory: StateFlow<List<TransferSessionRecord>> = _sessionHistory.asStateFlow()

    private val _lanIpAddress = MutableStateFlow(bridgeServer.getLocalWifiIpAddress())
    val lanIpAddress: StateFlow<String?> = _lanIpAddress.asStateFlow()

    init {
        refreshCapabilities()
        startServer()
    }

    fun startServer() {
        bridgeServer.start()
        _lanIpAddress.value = bridgeServer.getLocalWifiIpAddress()
    }

    fun stopServer() {
        bridgeServer.stop()
    }

    fun cancelTransfer() {
        bridgeServer.cancelActiveTransfer()
        refreshHistory()
    }

    fun dismissWelcome() {
        trustManager.welcomeDismissed = true
        _welcomeDismissed.value = true
    }

    fun generatePairingPin() {
        _activePin.value = trustManager.generatePairingPin()
        _trustedHosts.value = trustManager.getTrustedHosts()
    }

    fun revokeTrustedHost(clientId: String) {
        trustManager.revokeHost(clientId)
        _trustedHosts.value = trustManager.getTrustedHosts()
    }

    fun setRequireUsbPairing(enabled: Boolean) {
        trustManager.requirePairingOnUsb = enabled
        _requireUsbPairing.value = enabled
    }

    fun addSafFolderGrant(uri: Uri) {
        try {
            val flags = Intent.FLAG_GRANT_READ_URI_PERMISSION
            getApplication<Application>().contentResolver.takePersistableUriPermission(uri, flags)
        } catch (_: Exception) {}
        trustManager.addSafFolderUri(uri)
        _safFolderUris.value = trustManager.getSafFolderUris()
        refreshCapabilities()
    }

    fun removeSafFolderGrant(uri: Uri) {
        try {
            getApplication<Application>().contentResolver.releasePersistableUriPermission(uri, Intent.FLAG_GRANT_READ_URI_PERMISSION)
        } catch (_: Exception) {}
        trustManager.removeSafFolderUri(uri)
        _safFolderUris.value = trustManager.getSafFolderUris()
        refreshCapabilities()
    }

    fun refreshHistory() {
        _sessionHistory.value = trustManager.getSessionHistory()
        _trustedHosts.value = trustManager.getTrustedHosts()
        _activePin.value = trustManager.getActivePairingPin()
    }

    fun refreshCapabilities() {
        viewModelScope.launch {
            _capabilities.value = bridgeServer.buildCapabilityReport()
            _lanIpAddress.value = bridgeServer.getLocalWifiIpAddress()
            refreshHistory()
            refreshInventory()
        }
    }

    fun refreshInventory() {
        viewModelScope.launch(Dispatchers.IO) {
            _inventory.value = _inventory.value.copy(isScanning = true)
            val photos = try { mediaStoreProvider.queryImages().size } catch (_: Exception) { 0 }
            val videos = try { mediaStoreProvider.queryVideos().size } catch (_: Exception) { 0 }
            val audio = try { mediaStoreProvider.queryAudio().size } catch (_: Exception) { 0 }
            val contacts = try { contactsExporter.readAllContacts().size } catch (_: Exception) { 0 }
            val calendar = try { calendarExporter.readAllEvents().size } catch (_: Exception) { 0 }
            val apps = try { appInventoryProvider.enumerateInstalledApps().size } catch (_: Exception) { 0 }
            val safUris = trustManager.getSafFolderUris()
            val safFiles = try {
                if (safUris.isNotEmpty()) mediaStoreProvider.querySafFolderItems(safUris, maxItems = 500).size else 0
            } catch (_: Exception) { 0 }

            _inventory.value = CategoryInventory(
                photosCount = photos,
                videosCount = videos,
                audioCount = audio,
                contactsCount = contacts,
                calendarEventsCount = calendar,
                installedAppsCount = apps,
                safFoldersCount = safUris.size,
                safFilesCount = safFiles,
                isScanning = false
            )
        }
    }

    override fun onCleared() {
        super.onCleared()
        bridgeServer.stop()
    }
}

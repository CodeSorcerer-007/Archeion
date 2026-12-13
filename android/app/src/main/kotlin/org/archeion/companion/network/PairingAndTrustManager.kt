package org.archeion.companion.network

import android.content.Context
import android.net.Uri
import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import java.security.SecureRandom
import java.util.UUID

@Serializable
data class TrustedHostEntry(
    val clientId: String,
    val clientName: String,
    val pairingToken: String,
    val pairedAtUtcMs: Long
)

@Serializable
data class TransferSessionRecord(
    val id: String,
    val timestampMs: Long,
    val status: String,
    val totalItems: Long,
    val successfulItems: Long,
    val failedItems: Long,
    val totalBytes: Long,
    val summary: String
)

class PairingAndTrustManager(context: Context) {

    private val prefs = context.getSharedPreferences("archeion_trust_store", Context.MODE_PRIVATE)
    private val json = Json { ignoreUnknownKeys = true; encodeDefaults = true }
    private val random = SecureRandom()

    @Volatile
    private var currentPin: String? = null

    @Volatile
    private var pinExpiresAtMs: Long = 0L

    var requirePairingOnUsb: Boolean
        get() = prefs.getBoolean("require_usb_pairing", false)
        set(value) = prefs.edit().putBoolean("require_usb_pairing", value).apply()

    var welcomeDismissed: Boolean
        get() = prefs.getBoolean("welcome_dismissed", false)
        set(value) = prefs.edit().putBoolean("welcome_dismissed", value).apply()

    fun generatePairingPin(ttlMs: Long = 180_000L): Pair<String, Long> {
        val code = (100000 + random.nextInt(900000)).toString()
        val expires = System.currentTimeMillis() + ttlMs
        currentPin = code
        pinExpiresAtMs = expires
        return code to expires
    }

    fun getActivePairingPin(): Pair<String, Long>? {
        val pin = currentPin ?: return null
        if (System.currentTimeMillis() > pinExpiresAtMs) {
            currentPin = null
            return null
        }
        return pin to pinExpiresAtMs
    }

    fun verifyAndPair(clientId: String, clientName: String, submittedPin: String): String? {
        val active = currentPin ?: return null
        if (System.currentTimeMillis() > pinExpiresAtMs) {
            currentPin = null
            return null
        }
        if (active != submittedPin.trim()) {
            return null
        }
        // Single-use PIN consumed upon successful pairing
        currentPin = null
        pinExpiresAtMs = 0L

        val token = UUID.randomUUID().toString().replace("-", "") + UUID.randomUUID().toString().replace("-", "")
        val hosts = getTrustedHosts().filterNot { it.clientId == clientId }.toMutableList()
        hosts.add(
            TrustedHostEntry(
                clientId = clientId,
                clientName = clientName.ifBlank { "ARCHEION Desktop" },
                pairingToken = token,
                pairedAtUtcMs = System.currentTimeMillis()
            )
        )
        saveTrustedHosts(hosts)
        return token
    }

    fun isTrustedToken(clientId: String?, pairingToken: String?): Boolean {
        if (clientId.isNullOrBlank() || pairingToken.isNullOrBlank()) return false
        return getTrustedHosts().any { it.clientId == clientId && it.pairingToken == pairingToken }
    }

    fun getTrustedHosts(): List<TrustedHostEntry> {
        val raw = prefs.getString("trusted_hosts_json", null) ?: return emptyList()
        return try {
            json.decodeFromString<List<TrustedHostEntry>>(raw)
        } catch (_: Exception) {
            emptyList()
        }
    }

    fun revokeHost(clientId: String) {
        val updated = getTrustedHosts().filterNot { it.clientId == clientId }
        saveTrustedHosts(updated)
    }

    private fun saveTrustedHosts(hosts: List<TrustedHostEntry>) {
        prefs.edit().putString("trusted_hosts_json", json.encodeToString(hosts)).apply()
    }

    // SAF Persisted Folder URIs
    fun addSafFolderUri(uri: Uri) {
        val list = getSafFolderUris().map { it.toString() }.toMutableSet()
        list.add(uri.toString())
        prefs.edit().putStringSet("saf_folder_uris", list).apply()
    }

    fun removeSafFolderUri(uri: Uri) {
        val list = getSafFolderUris().map { it.toString() }.filterNot { it == uri.toString() }.toSet()
        prefs.edit().putStringSet("saf_folder_uris", list).apply()
    }

    fun getSafFolderUris(): List<Uri> {
        val set = prefs.getStringSet("saf_folder_uris", emptySet()) ?: emptySet()
        return set.mapNotNull { runCatching { Uri.parse(it) }.getOrNull() }
    }

    // Persisted Session History
    fun recordSession(record: TransferSessionRecord) {
        val list = getSessionHistory().toMutableList()
        list.add(0, record)
        val trimmed = list.take(50)
        prefs.edit().putString("session_history_json", json.encodeToString(trimmed)).apply()
    }

    fun getSessionHistory(): List<TransferSessionRecord> {
        val raw = prefs.getString("session_history_json", null) ?: return emptyList()
        return try {
            json.decodeFromString<List<TransferSessionRecord>>(raw)
        } catch (_: Exception) {
            emptyList()
        }
    }
}

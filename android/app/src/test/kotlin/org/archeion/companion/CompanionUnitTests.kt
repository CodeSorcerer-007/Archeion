package org.archeion.companion

import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import org.archeion.companion.protocol.ArcheionHeader
import org.archeion.companion.protocol.HandshakeRequest
import org.archeion.companion.protocol.HandshakeResponse
import org.archeion.companion.protocol.MessageTypes
import org.archeion.companion.protocol.PairingRequest
import org.archeion.companion.protocol.PairingResponse
import org.archeion.companion.protocol.RestoreCompleteSummary
import org.archeion.companion.protocol.StartBackupAck
import org.archeion.companion.providers.CalendarIcsExporter
import org.archeion.companion.providers.ContactsVcfExporter
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test

class CompanionUnitTests {
    private val json = Json { ignoreUnknownKeys = true; encodeDefaults = true }

    @Test
    fun headerRoundtripPreservesFields() {
        val original = ArcheionHeader(
            version = 1,
            messageType = MessageTypes.START_BACKUP_ACK,
            payloadLength = 4096,
            sequenceNumber = 42L
        )
        val bytes = original.toBytes()
        assertEquals(ArcheionHeader.HEADER_SIZE, bytes.size)
        assertArrayEquals(ArcheionHeader.MAGIC_BYTES, bytes.sliceArray(0..3))

        val decoded = ArcheionHeader.fromBytes(bytes)
        assertEquals(original.version, decoded.version)
        assertEquals(original.messageType, decoded.messageType)
        assertEquals(original.payloadLength, decoded.payloadLength)
        assertEquals(original.sequenceNumber, decoded.sequenceNumber)
    }

    @Test
    fun headerRejectsInvalidMagic() {
        val invalid = ByteArray(16) { 0x00 }
        assertThrows(IllegalArgumentException::class.java) {
            ArcheionHeader.fromBytes(invalid)
        }
    }

    @Test
    fun protocolModelsSerializeAndDeserializeCleanly() {
        val hsReq = HandshakeRequest(
            clientName = "ArcheionDesktop",
            clientVersion = "1.0.0",
            clientId = "win-client-1",
            pairingToken = "tok-123"
        )
        val decodedReq = json.decodeFromString<HandshakeRequest>(json.encodeToString(hsReq))
        assertEquals("win-client-1", decodedReq.clientId)
        assertEquals("tok-123", decodedReq.pairingToken)

        val hsResp = HandshakeResponse(
            deviceFingerprint = "google/bonito",
            accepted = true,
            sessionToken = "sess-abc",
            pairingRequired = true
        )
        val decodedResp = json.decodeFromString<HandshakeResponse>(json.encodeToString(hsResp))
        assertTrue(decodedResp.accepted)
        assertTrue(decodedResp.pairingRequired)

        val pairReq = PairingRequest(clientId = "c1", clientName = "Desktop", pairingPin = "123456")
        val decodedPair = json.decodeFromString<PairingRequest>(json.encodeToString(pairReq))
        assertEquals("123456", decodedPair.pairingPin)

        val pairResp = PairingResponse(accepted = true, pairingToken = "ptok")
        assertTrue(json.decodeFromString<PairingResponse>(json.encodeToString(pairResp)).accepted)

        val ack = StartBackupAck(accepted = true, requestedCategories = listOf("Contacts", "Photos"))
        assertEquals(2, json.decodeFromString<StartBackupAck>(json.encodeToString(ack)).requestedCategories.size)

        val restoreSummary = RestoreCompleteSummary(
            restoredItems = 5,
            skippedItems = 1,
            failedItems = 0,
            message = "Restored cleanly"
        )
        assertEquals(5L, json.decodeFromString<RestoreCompleteSummary>(json.encodeToString(restoreSummary)).restoredItems)
    }

    @Test
    fun vcardAndIcsEscapingRoundtripsLosslessly() {
        val raw = "Acme; Corp, Dept\\Ops\nLine 2"
        val escapedVcf = ContactsVcfExporter.escapeVCard(raw)
        assertEquals("Acme\\; Corp\\, Dept\\\\Ops\\nLine 2", escapedVcf)
        assertEquals("Acme; Corp, Dept\\Ops\nLine 2", ContactsVcfExporter.unescapeVCard(escapedVcf))

        val escapedIcs = CalendarIcsExporter.escapeIcs(raw)
        assertEquals("Acme\\; Corp\\, Dept\\\\Ops\\nLine 2", escapedIcs)
        assertEquals("Acme; Corp, Dept\\Ops\nLine 2", CalendarIcsExporter.unescapeIcs(escapedIcs))
    }
}

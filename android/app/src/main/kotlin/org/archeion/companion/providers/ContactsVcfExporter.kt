package org.archeion.companion.providers

import android.content.ContentProviderOperation
import android.content.Context
import android.provider.ContactsContract
import java.io.ByteArrayOutputStream
import java.io.InputStream
import java.io.OutputStreamWriter
import java.nio.charset.StandardCharsets

data class ContactEntry(
    val id: String,
    val displayName: String,
    val phoneNumbers: List<String> = emptyList(),
    val emailAddresses: List<String> = emptyList(),
    val postalAddresses: List<String> = emptyList(),
    val organization: String? = null,
    val notes: String? = null
)

data class VcfImportResult(
    val importedCount: Int,
    val skippedDuplicates: Int
)

class ContactsVcfExporter(private val context: Context) {

    fun readAllContacts(): List<ContactEntry> {
        val contactsMap = mutableMapOf<String, ContactEntry>()
        val cr = context.contentResolver

        val cursor = try {
            cr.query(
                ContactsContract.Contacts.CONTENT_URI,
                arrayOf(ContactsContract.Contacts._ID, ContactsContract.Contacts.DISPLAY_NAME_PRIMARY),
                null,
                null,
                null
            )
        } catch (_: SecurityException) {
            return emptyList()
        } ?: return emptyList()

        cursor.use { c ->
            val idCol = c.getColumnIndex(ContactsContract.Contacts._ID)
            val nameCol = c.getColumnIndex(ContactsContract.Contacts.DISPLAY_NAME_PRIMARY)
            while (c.moveToNext()) {
                val id = c.getString(idCol)
                val name = c.getString(nameCol) ?: "Unnamed"
                contactsMap[id] = ContactEntry(id = id, displayName = name)
            }
        }

        // Phones
        cr.query(
            ContactsContract.CommonDataKinds.Phone.CONTENT_URI,
            arrayOf(ContactsContract.CommonDataKinds.Phone.CONTACT_ID, ContactsContract.CommonDataKinds.Phone.NUMBER),
            null, null, null
        )?.use { c ->
            val idCol = c.getColumnIndex(ContactsContract.CommonDataKinds.Phone.CONTACT_ID)
            val numCol = c.getColumnIndex(ContactsContract.CommonDataKinds.Phone.NUMBER)
            while (c.moveToNext()) {
                val id = c.getString(idCol)
                val num = c.getString(numCol)
                val existing = contactsMap[id]
                if (existing != null && !num.isNullOrBlank()) {
                    contactsMap[id] = existing.copy(phoneNumbers = (existing.phoneNumbers + num.trim()).distinct())
                }
            }
        }

        // Emails
        cr.query(
            ContactsContract.CommonDataKinds.Email.CONTENT_URI,
            arrayOf(ContactsContract.CommonDataKinds.Email.CONTACT_ID, ContactsContract.CommonDataKinds.Email.ADDRESS),
            null, null, null
        )?.use { c ->
            val idCol = c.getColumnIndex(ContactsContract.CommonDataKinds.Email.CONTACT_ID)
            val emailCol = c.getColumnIndex(ContactsContract.CommonDataKinds.Email.ADDRESS)
            while (c.moveToNext()) {
                val id = c.getString(idCol)
                val email = c.getString(emailCol)
                val existing = contactsMap[id]
                if (existing != null && !email.isNullOrBlank()) {
                    contactsMap[id] = existing.copy(emailAddresses = (existing.emailAddresses + email.trim()).distinct())
                }
            }
        }

        // Postal Addresses
        cr.query(
            ContactsContract.CommonDataKinds.StructuredPostal.CONTENT_URI,
            arrayOf(ContactsContract.CommonDataKinds.StructuredPostal.CONTACT_ID, ContactsContract.CommonDataKinds.StructuredPostal.FORMATTED_ADDRESS),
            null, null, null
        )?.use { c ->
            val idCol = c.getColumnIndex(ContactsContract.CommonDataKinds.StructuredPostal.CONTACT_ID)
            val addrCol = c.getColumnIndex(ContactsContract.CommonDataKinds.StructuredPostal.FORMATTED_ADDRESS)
            while (c.moveToNext()) {
                val id = c.getString(idCol)
                val addr = c.getString(addrCol)
                val existing = contactsMap[id]
                if (existing != null && !addr.isNullOrBlank()) {
                    contactsMap[id] = existing.copy(postalAddresses = (existing.postalAddresses + addr.trim()).distinct())
                }
            }
        }

        // Notes & Organizations from Data table
        cr.query(
            ContactsContract.Data.CONTENT_URI,
            arrayOf(
                ContactsContract.Data.CONTACT_ID,
                ContactsContract.Data.MIMETYPE,
                ContactsContract.Data.DATA1
            ),
            "${ContactsContract.Data.MIMETYPE} IN (?, ?)",
            arrayOf(
                ContactsContract.CommonDataKinds.Note.CONTENT_ITEM_TYPE,
                ContactsContract.CommonDataKinds.Organization.CONTENT_ITEM_TYPE
            ),
            null
        )?.use { c ->
            val idCol = c.getColumnIndex(ContactsContract.Data.CONTACT_ID)
            val mimeCol = c.getColumnIndex(ContactsContract.Data.MIMETYPE)
            val data1Col = c.getColumnIndex(ContactsContract.Data.DATA1)
            while (c.moveToNext()) {
                val id = c.getString(idCol)
                val mime = c.getString(mimeCol)
                val val1 = c.getString(data1Col)
                val existing = contactsMap[id] ?: continue
                if (!val1.isNullOrBlank()) {
                    when (mime) {
                        ContactsContract.CommonDataKinds.Note.CONTENT_ITEM_TYPE ->
                            contactsMap[id] = existing.copy(notes = val1.trim())
                        ContactsContract.CommonDataKinds.Organization.CONTENT_ITEM_TYPE ->
                            contactsMap[id] = existing.copy(organization = val1.trim())
                    }
                }
            }
        }

        return contactsMap.values.toList()
    }

    fun exportToVcf(): ByteArray {
        val contacts = readAllContacts()
        val bos = ByteArrayOutputStream()
        val writer = OutputStreamWriter(bos, StandardCharsets.UTF_8)

        for (contact in contacts) {
            writer.write("BEGIN:VCARD\r\n")
            writer.write("VERSION:3.0\r\n")
            writer.write("FN:${escapeVCard(contact.displayName)}\r\n")
            writer.write("N:;${escapeVCard(contact.displayName)};;;\r\n")

            if (!contact.organization.isNullOrBlank()) {
                writer.write("ORG:${escapeVCard(contact.organization)}\r\n")
            }
            for (phone in contact.phoneNumbers) {
                writer.write("TEL;TYPE=CELL:${phone.trim()}\r\n")
            }
            for (email in contact.emailAddresses) {
                writer.write("EMAIL;TYPE=INTERNET:${email.trim()}\r\n")
            }
            for (addr in contact.postalAddresses) {
                writer.write("ADR;TYPE=HOME:;;${escapeVCard(addr)};;;;\r\n")
            }
            if (!contact.notes.isNullOrBlank()) {
                writer.write("NOTE:${escapeVCard(contact.notes)}\r\n")
            }
            writer.write("END:VCARD\r\n")
        }

        writer.flush()
        return bos.toByteArray()
    }

    fun importVcf(inputStream: InputStream): Int = importVcfDetailed(inputStream, skipDuplicates = true).importedCount

    fun importVcfDetailed(inputStream: InputStream, skipDuplicates: Boolean = true): VcfImportResult {
        val existingContacts = if (skipDuplicates) readAllContacts() else emptyList()
        val existingSignatures = existingContacts.map { contactSignature(it.displayName, it.phoneNumbers.firstOrNull()) }.toMutableSet()

        val lines = inputStream.bufferedReader(StandardCharsets.UTF_8).readLines()
        var importedCount = 0
        var skippedCount = 0
        var currentName: String? = null
        var currentOrg: String? = null
        var currentNote: String? = null
        val currentPhones = mutableListOf<String>()
        val currentEmails = mutableListOf<String>()
        val currentAddrs = mutableListOf<String>()

        for (line in lines) {
            val trimmed = line.trim()
            when {
                trimmed.equals("BEGIN:VCARD", ignoreCase = true) -> {
                    currentName = null
                    currentOrg = null
                    currentNote = null
                    currentPhones.clear()
                    currentEmails.clear()
                    currentAddrs.clear()
                }
                trimmed.startsWith("FN:", ignoreCase = true) -> {
                    currentName = unescapeVCard(trimmed.substring(3))
                }
                trimmed.startsWith("ORG:", ignoreCase = true) -> {
                    currentOrg = unescapeVCard(trimmed.substring(4))
                }
                trimmed.startsWith("NOTE:", ignoreCase = true) -> {
                    currentNote = unescapeVCard(trimmed.substring(5))
                }
                trimmed.startsWith("TEL", ignoreCase = true) -> {
                    val idx = trimmed.indexOf(':')
                    if (idx != -1) currentPhones.add(trimmed.substring(idx + 1).trim())
                }
                trimmed.startsWith("EMAIL", ignoreCase = true) -> {
                    val idx = trimmed.indexOf(':')
                    if (idx != -1) currentEmails.add(trimmed.substring(idx + 1).trim())
                }
                trimmed.startsWith("ADR", ignoreCase = true) -> {
                    val idx = trimmed.indexOf(':')
                    if (idx != -1) {
                        val parts = trimmed.substring(idx + 1).split(';').filter { it.isNotBlank() }
                        if (parts.isNotEmpty()) currentAddrs.add(unescapeVCard(parts.joinToString(", ")))
                    }
                }
                trimmed.equals("END:VCARD", ignoreCase = true) -> {
                    if (!currentName.isNullOrBlank()) {
                        val sig = contactSignature(currentName, currentPhones.firstOrNull())
                        if (skipDuplicates && !existingSignatures.add(sig)) {
                            skippedCount++
                        } else if (saveRawContact(currentName, currentPhones, currentEmails, currentAddrs, currentOrg, currentNote)) {
                            importedCount++
                        }
                    }
                }
            }
        }
        return VcfImportResult(importedCount, skippedCount)
    }

    private fun contactSignature(name: String, phone: String?): String {
        val normPhone = phone?.replace("[^0-9+]".toRegex(), "") ?: ""
        return "${name.trim().lowercase()}|$normPhone"
    }

    private fun saveRawContact(
        name: String,
        phones: List<String>,
        emails: List<String>,
        addrs: List<String>,
        org: String?,
        note: String?
    ): Boolean {
        val ops = ArrayList<ContentProviderOperation>()
        val rawContactInsertIndex = ops.size
        ops.add(
            ContentProviderOperation.newInsert(ContactsContract.RawContacts.CONTENT_URI)
                .withValue(ContactsContract.RawContacts.ACCOUNT_TYPE, null)
                .withValue(ContactsContract.RawContacts.ACCOUNT_NAME, null)
                .build()
        )
        ops.add(
            ContentProviderOperation.newInsert(ContactsContract.Data.CONTENT_URI)
                .withValueBackReference(ContactsContract.Data.RAW_CONTACT_ID, rawContactInsertIndex)
                .withValue(ContactsContract.Data.MIMETYPE, ContactsContract.CommonDataKinds.StructuredName.CONTENT_ITEM_TYPE)
                .withValue(ContactsContract.CommonDataKinds.StructuredName.DISPLAY_NAME, name)
                .build()
        )
        for (phone in phones) {
            ops.add(
                ContentProviderOperation.newInsert(ContactsContract.Data.CONTENT_URI)
                    .withValueBackReference(ContactsContract.Data.RAW_CONTACT_ID, rawContactInsertIndex)
                    .withValue(ContactsContract.Data.MIMETYPE, ContactsContract.CommonDataKinds.Phone.CONTENT_ITEM_TYPE)
                    .withValue(ContactsContract.CommonDataKinds.Phone.NUMBER, phone)
                    .withValue(ContactsContract.CommonDataKinds.Phone.TYPE, ContactsContract.CommonDataKinds.Phone.TYPE_MOBILE)
                    .build()
            )
        }
        for (email in emails) {
            ops.add(
                ContentProviderOperation.newInsert(ContactsContract.Data.CONTENT_URI)
                    .withValueBackReference(ContactsContract.Data.RAW_CONTACT_ID, rawContactInsertIndex)
                    .withValue(ContactsContract.Data.MIMETYPE, ContactsContract.CommonDataKinds.Email.CONTENT_ITEM_TYPE)
                    .withValue(ContactsContract.CommonDataKinds.Email.ADDRESS, email)
                    .withValue(ContactsContract.CommonDataKinds.Email.TYPE, ContactsContract.CommonDataKinds.Email.TYPE_WORK)
                    .build()
            )
        }
        for (addr in addrs) {
            ops.add(
                ContentProviderOperation.newInsert(ContactsContract.Data.CONTENT_URI)
                    .withValueBackReference(ContactsContract.Data.RAW_CONTACT_ID, rawContactInsertIndex)
                    .withValue(ContactsContract.Data.MIMETYPE, ContactsContract.CommonDataKinds.StructuredPostal.CONTENT_ITEM_TYPE)
                    .withValue(ContactsContract.CommonDataKinds.StructuredPostal.FORMATTED_ADDRESS, addr)
                    .build()
            )
        }
        if (!org.isNullOrBlank()) {
            ops.add(
                ContentProviderOperation.newInsert(ContactsContract.Data.CONTENT_URI)
                    .withValueBackReference(ContactsContract.Data.RAW_CONTACT_ID, rawContactInsertIndex)
                    .withValue(ContactsContract.Data.MIMETYPE, ContactsContract.CommonDataKinds.Organization.CONTENT_ITEM_TYPE)
                    .withValue(ContactsContract.CommonDataKinds.Organization.COMPANY, org)
                    .build()
            )
        }
        if (!note.isNullOrBlank()) {
            ops.add(
                ContentProviderOperation.newInsert(ContactsContract.Data.CONTENT_URI)
                    .withValueBackReference(ContactsContract.Data.RAW_CONTACT_ID, rawContactInsertIndex)
                    .withValue(ContactsContract.Data.MIMETYPE, ContactsContract.CommonDataKinds.Note.CONTENT_ITEM_TYPE)
                    .withValue(ContactsContract.CommonDataKinds.Note.NOTE, note)
                    .build()
            )
        }

        return try {
            context.contentResolver.applyBatch(ContactsContract.AUTHORITY, ops)
            true
        } catch (_: Exception) {
            false
        }
    }

    companion object {
        fun escapeVCard(str: String): String =
            str.replace("\\", "\\\\").replace(";", "\\;").replace(",", "\\,").replace("\r\n", "\\n").replace("\n", "\\n")

        fun unescapeVCard(str: String): String =
            str.replace("\\n", "\n").replace("\\,", ",").replace("\\;", ";").replace("\\\\", "\\")
    }
}

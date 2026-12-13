package org.archeion.companion.providers

import android.content.ContentValues
import android.content.Context
import android.provider.CalendarContract
import java.io.ByteArrayOutputStream
import java.io.InputStream
import java.io.OutputStreamWriter
import java.nio.charset.StandardCharsets
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.TimeZone

data class CalendarEntry(
    val id: Long,
    val title: String,
    val description: String?,
    val eventLocation: String?,
    val dtStart: Long,
    val dtEnd: Long,
    val allDay: Boolean,
    val rRule: String?
)

data class IcsImportResult(
    val importedCount: Int,
    val skippedDuplicates: Int
)

class CalendarIcsExporter(private val context: Context) {

    private val icsDateTimeFormat = SimpleDateFormat("yyyyMMdd'T'HHmmss'Z'", Locale.US).apply {
        timeZone = TimeZone.getTimeZone("UTC")
    }
    private val icsDateOnlyFormat = SimpleDateFormat("yyyyMMdd", Locale.US).apply {
        timeZone = TimeZone.getTimeZone("UTC")
    }

    fun readAllEvents(): List<CalendarEntry> {
        val events = mutableListOf<CalendarEntry>()
        val cr = context.contentResolver

        val projection = arrayOf(
            CalendarContract.Events._ID,
            CalendarContract.Events.TITLE,
            CalendarContract.Events.DESCRIPTION,
            CalendarContract.Events.EVENT_LOCATION,
            CalendarContract.Events.DTSTART,
            CalendarContract.Events.DTEND,
            CalendarContract.Events.ALL_DAY,
            CalendarContract.Events.RRULE
        )

        val cursor = try {
            cr.query(
                CalendarContract.Events.CONTENT_URI,
                projection,
                null,
                null,
                "${CalendarContract.Events.DTSTART} ASC"
            )
        } catch (_: SecurityException) {
            return emptyList()
        } ?: return emptyList()

        cursor.use { c ->
            val idCol = c.getColumnIndex(CalendarContract.Events._ID)
            val titleCol = c.getColumnIndex(CalendarContract.Events.TITLE)
            val descCol = c.getColumnIndex(CalendarContract.Events.DESCRIPTION)
            val locCol = c.getColumnIndex(CalendarContract.Events.EVENT_LOCATION)
            val startCol = c.getColumnIndex(CalendarContract.Events.DTSTART)
            val endCol = c.getColumnIndex(CalendarContract.Events.DTEND)
            val allDayCol = c.getColumnIndex(CalendarContract.Events.ALL_DAY)
            val rruleCol = c.getColumnIndex(CalendarContract.Events.RRULE)

            while (c.moveToNext()) {
                events.add(
                    CalendarEntry(
                        id = c.getLong(idCol),
                        title = c.getString(titleCol) ?: "Untitled Event",
                        description = c.getString(descCol),
                        eventLocation = c.getString(locCol),
                        dtStart = c.getLong(startCol),
                        dtEnd = c.getLong(endCol),
                        allDay = c.getInt(allDayCol) == 1,
                        rRule = c.getString(rruleCol)
                    )
                )
            }
        }

        return events
    }

    fun findPrimaryWritableCalendarId(): Long? {
        return try {
            val cursor = context.contentResolver.query(
                CalendarContract.Calendars.CONTENT_URI,
                arrayOf(
                    CalendarContract.Calendars._ID,
                    CalendarContract.Calendars.CALENDAR_ACCESS_LEVEL,
                    CalendarContract.Calendars.IS_PRIMARY
                ),
                "${CalendarContract.Calendars.CALENDAR_ACCESS_LEVEL} >= ?",
                arrayOf(CalendarContract.Calendars.CAL_ACCESS_CONTRIBUTOR.toString()),
                "${CalendarContract.Calendars.IS_PRIMARY} DESC, ${CalendarContract.Calendars._ID} ASC"
            )
            cursor?.use { c ->
                if (c.moveToFirst()) c.getLong(0) else null
            }
        } catch (_: Exception) {
            null
        }
    }

    fun exportToIcs(): ByteArray {
        val events = readAllEvents()
        val bos = ByteArrayOutputStream()
        val writer = OutputStreamWriter(bos, StandardCharsets.UTF_8)

        writer.write("BEGIN:VCALENDAR\r\n")
        writer.write("VERSION:2.0\r\n")
        writer.write("PRODID:-//Archeion//Archeion Companion 1.0//EN\r\n")
        writer.write("CALSCALE:GREGORIAN\r\n")

        for (ev in events) {
            writer.write("BEGIN:VEVENT\r\n")
            writer.write("UID:archeion-${ev.id}@companion\r\n")
            writer.write("DTSTAMP:${icsDateTimeFormat.format(Date())}\r\n")
            if (ev.allDay) {
                writer.write("DTSTART;VALUE=DATE:${icsDateOnlyFormat.format(Date(ev.dtStart))}\r\n")
                if (ev.dtEnd > ev.dtStart) {
                    writer.write("DTEND;VALUE=DATE:${icsDateOnlyFormat.format(Date(ev.dtEnd))}\r\n")
                }
            } else {
                writer.write("DTSTART:${icsDateTimeFormat.format(Date(ev.dtStart))}\r\n")
                if (ev.dtEnd > ev.dtStart) {
                    writer.write("DTEND:${icsDateTimeFormat.format(Date(ev.dtEnd))}\r\n")
                }
            }
            writer.write("SUMMARY:${escapeIcs(ev.title)}\r\n")
            if (!ev.description.isNullOrBlank()) {
                writer.write("DESCRIPTION:${escapeIcs(ev.description)}\r\n")
            }
            if (!ev.eventLocation.isNullOrBlank()) {
                writer.write("LOCATION:${escapeIcs(ev.eventLocation)}\r\n")
            }
            if (!ev.rRule.isNullOrBlank()) {
                writer.write("RRULE:${ev.rRule}\r\n")
            }
            writer.write("END:VEVENT\r\n")
        }

        writer.write("END:VCALENDAR\r\n")
        writer.flush()
        return bos.toByteArray()
    }

    fun importIcs(inputStream: InputStream, targetCalendarId: Long? = null): Int =
        importIcsDetailed(inputStream, targetCalendarId, skipDuplicates = true).importedCount

    fun importIcsDetailed(inputStream: InputStream, targetCalendarId: Long? = null, skipDuplicates: Boolean = true): IcsImportResult {
        val calendarId = targetCalendarId ?: findPrimaryWritableCalendarId() ?: return IcsImportResult(0, 0)
        val existingSignatures = if (skipDuplicates) {
            readAllEvents().map { "${it.title.trim().lowercase()}|${it.dtStart}" }.toMutableSet()
        } else mutableSetOf()

        val lines = inputStream.bufferedReader(StandardCharsets.UTF_8).readLines()
        var imported = 0
        var skipped = 0
        var title: String? = null
        var desc: String? = null
        var loc: String? = null
        var rRule: String? = null
        var dtStart = 0L
        var dtEnd = 0L
        var allDay = false

        for (line in lines) {
            val trimmed = line.trim()
            when {
                trimmed == "BEGIN:VEVENT" -> {
                    title = null; desc = null; loc = null; rRule = null; dtStart = 0L; dtEnd = 0L; allDay = false
                }
                trimmed.startsWith("SUMMARY:") -> title = unescapeIcs(trimmed.removePrefix("SUMMARY:"))
                trimmed.startsWith("DESCRIPTION:") -> desc = unescapeIcs(trimmed.removePrefix("DESCRIPTION:"))
                trimmed.startsWith("LOCATION:") -> loc = unescapeIcs(trimmed.removePrefix("LOCATION:"))
                trimmed.startsWith("RRULE:") -> rRule = trimmed.removePrefix("RRULE:")
                trimmed.startsWith("DTSTART") -> {
                    val idx = trimmed.indexOf(':')
                    if (idx != -1) {
                        val raw = trimmed.substring(idx + 1).trim()
                        allDay = trimmed.contains("VALUE=DATE", ignoreCase = true) && !raw.contains('T')
                        dtStart = parseIcsDate(raw)
                    }
                }
                trimmed.startsWith("DTEND") -> {
                    val idx = trimmed.indexOf(':')
                    if (idx != -1) {
                        dtEnd = parseIcsDate(trimmed.substring(idx + 1).trim())
                    }
                }
                trimmed == "END:VEVENT" -> {
                    if (!title.isNullOrBlank() && dtStart > 0) {
                        val sig = "${title.trim().lowercase()}|$dtStart"
                        if (skipDuplicates && !existingSignatures.add(sig)) {
                            skipped++
                        } else {
                            val values = ContentValues().apply {
                                put(CalendarContract.Events.CALENDAR_ID, calendarId)
                                put(CalendarContract.Events.TITLE, title)
                                put(CalendarContract.Events.DESCRIPTION, desc)
                                put(CalendarContract.Events.EVENT_LOCATION, loc)
                                put(CalendarContract.Events.DTSTART, dtStart)
                                put(CalendarContract.Events.DTEND, if (dtEnd > dtStart) dtEnd else dtStart + if (allDay) 86_400_000L else 3_600_000L)
                                put(CalendarContract.Events.ALL_DAY, if (allDay) 1 else 0)
                                if (!rRule.isNullOrBlank()) put(CalendarContract.Events.RRULE, rRule)
                                put(CalendarContract.Events.EVENT_TIMEZONE, TimeZone.getDefault().id)
                            }
                            try {
                                if (context.contentResolver.insert(CalendarContract.Events.CONTENT_URI, values) != null) {
                                    imported++
                                }
                            } catch (_: Exception) {}
                        }
                    }
                }
            }
        }
        return IcsImportResult(imported, skipped)
    }

    private fun parseIcsDate(raw: String): Long {
        return try {
            if (raw.length == 8) {
                icsDateOnlyFormat.parse(raw)?.time ?: 0L
            } else {
                icsDateTimeFormat.parse(raw)?.time ?: 0L
            }
        } catch (_: Exception) {
            0L
        }
    }

    companion object {
        fun escapeIcs(str: String): String =
            str.replace("\\", "\\\\").replace(";", "\\;").replace(",", "\\,").replace("\r\n", "\\n").replace("\n", "\\n")

        fun unescapeIcs(str: String): String =
            str.replace("\\n", "\n").replace("\\,", ",").replace("\\;", ";").replace("\\\\", "\\")
    }
}

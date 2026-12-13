package org.archeion.companion.providers

import android.content.ContentUris
import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import androidx.documentfile.provider.DocumentFile
import java.io.File
import java.io.FileOutputStream
import java.io.InputStream
import java.security.MessageDigest

data class MediaItem(
    val uri: Uri,
    val logicalPath: String,
    val sizeBytes: Long,
    val lastModifiedUtc: Long,
    val category: String
)

class MediaStoreProvider(private val context: Context) {

    fun queryImages(): List<MediaItem> = queryCollection(
        collectionUri = MediaStore.Images.Media.EXTERNAL_CONTENT_URI,
        category = "Photos",
        fallbackSubfolder = "DCIM/Camera"
    )

    fun queryVideos(): List<MediaItem> = queryCollection(
        collectionUri = MediaStore.Video.Media.EXTERNAL_CONTENT_URI,
        category = "Videos",
        fallbackSubfolder = "Movies"
    )

    fun queryAudio(): List<MediaItem> = queryCollection(
        collectionUri = MediaStore.Audio.Media.EXTERNAL_CONTENT_URI,
        category = "Audio",
        fallbackSubfolder = "Music"
    )

    fun queryDocuments(): List<MediaItem> {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            return queryCollection(
                collectionUri = MediaStore.Downloads.EXTERNAL_CONTENT_URI,
                category = "Downloads",
                fallbackSubfolder = "Download"
            )
        }
        return emptyList()
    }

    fun querySafFolderItems(treeUris: List<Uri>, category: String = "UserFolders", maxItems: Int = 1000): List<MediaItem> {
        val items = mutableListOf<MediaItem>()
        val usedPaths = HashSet<String>(StringComparerHolder.hashSetInitialCapacity)

        fun walk(doc: DocumentFile, prefix: String) {
            if (items.size >= maxItems) return
            val children = try { doc.listFiles() } catch (_: Exception) { emptyArray() }
            for (child in children) {
                if (items.size >= maxItems) break
                val rawName = child.name ?: "item"
                val safeName = sanitizeSegment(rawName)
                val path = if (prefix.isEmpty()) safeName else "$prefix/$safeName"
                if (child.isDirectory) {
                    walk(child, path)
                } else if (child.isFile && child.canRead()) {
                    var uniquePath = path
                    var counter = 1
                    while (!usedPaths.add(uniquePath.lowercase())) {
                        uniquePath = "${path}_$counter"
                        counter++
                    }
                    items.add(
                        MediaItem(
                            uri = child.uri,
                            logicalPath = uniquePath,
                            sizeBytes = child.length().coerceAtLeast(0L),
                            lastModifiedUtc = child.lastModified(),
                            category = category
                        )
                    )
                }
            }
        }

        for (uri in treeUris) {
            val root = try { DocumentFile.fromTreeUri(context, uri) } catch (_: Exception) { null } ?: continue
            val rootName = sanitizeSegment(root.name ?: "SafFolder")
            walk(root, rootName)
        }
        return items
    }

    private fun queryCollection(
        collectionUri: Uri,
        category: String,
        fallbackSubfolder: String
    ): List<MediaItem> {
        val items = mutableListOf<MediaItem>()
        val usedPaths = HashSet<String>()
        val projection = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            arrayOf(
                MediaStore.MediaColumns._ID,
                MediaStore.MediaColumns.DISPLAY_NAME,
                MediaStore.MediaColumns.SIZE,
                MediaStore.MediaColumns.DATE_MODIFIED,
                MediaStore.MediaColumns.RELATIVE_PATH
            )
        } else {
            arrayOf(
                MediaStore.MediaColumns._ID,
                MediaStore.MediaColumns.DISPLAY_NAME,
                MediaStore.MediaColumns.SIZE,
                MediaStore.MediaColumns.DATE_MODIFIED
            )
        }

        val cursor = try {
            context.contentResolver.query(
                collectionUri,
                projection,
                null,
                null,
                "${MediaStore.MediaColumns.DATE_MODIFIED} DESC"
            )
        } catch (_: SecurityException) {
            return emptyList()
        } catch (_: Exception) {
            return emptyList()
        } ?: return emptyList()

        cursor.use { c ->
            val idColumn = c.getColumnIndexOrThrow(MediaStore.MediaColumns._ID)
            val nameColumn = c.getColumnIndexOrThrow(MediaStore.MediaColumns.DISPLAY_NAME)
            val sizeColumn = c.getColumnIndexOrThrow(MediaStore.MediaColumns.SIZE)
            val dateColumn = c.getColumnIndexOrThrow(MediaStore.MediaColumns.DATE_MODIFIED)
            val relPathColumn = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                c.getColumnIndex(MediaStore.MediaColumns.RELATIVE_PATH)
            } else -1

            while (c.moveToNext()) {
                val id = c.getLong(idColumn)
                val name = c.getString(nameColumn) ?: "unknown_$id"
                val size = c.getLong(sizeColumn).coerceAtLeast(0L)
                val dateSec = c.getLong(dateColumn)
                val itemUri = ContentUris.withAppendedId(collectionUri, id)

                val rawRel = if (relPathColumn >= 0) c.getString(relPathColumn) else null
                val cleanRel = rawRel?.replace('\\', '/')?.trim('/')?.split('/')
                    ?.filter { it.isNotBlank() && it != "." && it != ".." }
                    ?.joinToString("/") { sanitizeSegment(it) }
                    ?.takeIf { it.isNotBlank() }
                    ?: fallbackSubfolder

                val sanitizedName = sanitizeSegment(name)
                var logicalPath = "$cleanRel/$sanitizedName"
                if (!usedPaths.add(logicalPath.lowercase())) {
                    val dot = sanitizedName.lastIndexOf('.')
                    val base = if (dot > 0) sanitizedName.substring(0, dot) else sanitizedName
                    val ext = if (dot > 0) sanitizedName.substring(dot) else ""
                    logicalPath = "$cleanRel/${base}_$id$ext"
                    usedPaths.add(logicalPath.lowercase())
                }

                items.add(
                    MediaItem(
                        uri = itemUri,
                        logicalPath = logicalPath,
                        sizeBytes = size,
                        lastModifiedUtc = dateSec * 1000L,
                        category = category
                    )
                )
            }
        }
        return items
    }

    fun openInputStream(item: MediaItem): InputStream? {
        return try {
            context.contentResolver.openInputStream(item.uri)
        } catch (_: Exception) {
            null
        }
    }

    fun computeSha256(item: MediaItem): String? {
        val md = MessageDigest.getInstance("SHA-256")
        return try {
            context.contentResolver.openInputStream(item.uri)?.use { input ->
                val buffer = ByteArray(65536)
                var read: Int
                while (input.read(buffer).also { read = it } != -1) {
                    md.update(buffer, 0, read)
                }
                md.digest().joinToString("") { "%02x".format(it) }
            }
        } catch (_: Exception) {
            null
        }
    }

    fun saveRestoredFile(logicalPath: String, sourceFile: File, conflictPolicy: String): RestoreSaveOutcome {
        val cleanSegments = logicalPath.replace('\\', '/').trim('/').split('/')
            .filter { it.isNotBlank() && it != "." && it != ".." }
            .map { sanitizeSegment(it) }
        val fileName = cleanSegments.lastOrNull() ?: "restored_${System.currentTimeMillis()}.bin"
        val subDirs = if (cleanSegments.size > 1) cleanSegments.dropLast(1).joinToString("/") else ""

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            val relPath = if (subDirs.isEmpty()) "${Environment.DIRECTORY_DOWNLOADS}/Archeion_Restored"
            else "${Environment.DIRECTORY_DOWNLOADS}/Archeion_Restored/$subDirs"

            // Check existing via MediaStore.Downloads
            val existingUri = findExistingDownload(fileName, relPath)
            if (existingUri != null && conflictPolicy.equals("Skip", ignoreCase = true)) {
                return RestoreSaveOutcome.Skipped
            }

            val finalName = if (existingUri != null && conflictPolicy.equals("Rename", ignoreCase = true)) {
                val dot = fileName.lastIndexOf('.')
                val base = if (dot > 0) fileName.substring(0, dot) else fileName
                val ext = if (dot > 0) fileName.substring(dot) else ""
                "${base}_restored_${System.currentTimeMillis()}$ext"
            } else {
                fileName
            }

            if (existingUri != null && conflictPolicy.equals("Replace", ignoreCase = true)) {
                try { context.contentResolver.delete(existingUri, null, null) } catch (_: Exception) {}
            }

            val values = ContentValues().apply {
                put(MediaStore.Downloads.DISPLAY_NAME, finalName)
                put(MediaStore.Downloads.RELATIVE_PATH, relPath)
                put(MediaStore.Downloads.IS_PENDING, 1)
            }
            val destUri = context.contentResolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values)
                ?: return RestoreSaveOutcome.Failed

            return try {
                context.contentResolver.openOutputStream(destUri)?.use { out ->
                    sourceFile.inputStream().use { inp -> inp.copyTo(out) }
                } ?: return RestoreSaveOutcome.Failed
                values.clear()
                values.put(MediaStore.Downloads.IS_PENDING, 0)
                context.contentResolver.update(destUri, values, null, null)
                RestoreSaveOutcome.Restored
            } catch (_: Exception) {
                try { context.contentResolver.delete(destUri, null, null) } catch (_: Exception) {}
                RestoreSaveOutcome.Failed
            }
        } else {
            val baseDir = File(context.getExternalFilesDir("restored") ?: context.filesDir, subDirs)
            baseDir.mkdirs()
            var target = File(baseDir, fileName)
            if (target.exists()) {
                when {
                    conflictPolicy.equals("Skip", ignoreCase = true) -> return RestoreSaveOutcome.Skipped
                    conflictPolicy.equals("Rename", ignoreCase = true) -> {
                        val dot = fileName.lastIndexOf('.')
                        val base = if (dot > 0) fileName.substring(0, dot) else fileName
                        val ext = if (dot > 0) fileName.substring(dot) else ""
                        target = File(baseDir, "${base}_restored_${System.currentTimeMillis()}$ext")
                    }
                }
            }
            FileOutputStream(target).use { out ->
                sourceFile.inputStream().use { inp -> inp.copyTo(out) }
            }
            return RestoreSaveOutcome.Restored
        }
    }

    private fun findExistingDownload(displayName: String, relativePath: String): Uri? {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) return null
        return try {
            val cursor = context.contentResolver.query(
                MediaStore.Downloads.EXTERNAL_CONTENT_URI,
                arrayOf(MediaStore.MediaColumns._ID),
                "${MediaStore.MediaColumns.DISPLAY_NAME}=? AND ${MediaStore.MediaColumns.RELATIVE_PATH}=?",
                arrayOf(displayName, "$relativePath/"),
                null
            )
            cursor?.use { c ->
                if (c.moveToFirst()) {
                    val id = c.getLong(0)
                    ContentUris.withAppendedId(MediaStore.Downloads.EXTERNAL_CONTENT_URI, id)
                } else null
            }
        } catch (_: Exception) {
            null
        }
    }

    private fun sanitizeSegment(name: String): String {
        val cleaned = name.replace("[^a-zA-Z0-9._\\- ()]".toRegex(), "_").trim()
        return if (cleaned.isEmpty() || cleaned == "." || cleaned == "..") "item" else cleaned
    }

    private object StringComparerHolder {
        const val hashSetInitialCapacity = 256
    }
}

enum class RestoreSaveOutcome {
    Restored,
    Skipped,
    Failed
}

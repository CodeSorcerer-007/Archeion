using Archeion.Contracts;
using Archeion.Domain.Entities;

namespace Archeion.CapabilityEngine;

public interface ICapabilityEvaluator
{
    CapabilityAssessment Evaluate(DeviceRecord device, Dictionary<string, bool>? grantedPermissions = null);
}

public sealed class CapabilityEvaluator : ICapabilityEvaluator
{
    public CapabilityAssessment Evaluate(DeviceRecord device, Dictionary<string, bool>? grantedPermissions = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        var hasProbe = grantedPermissions != null && grantedPermissions.Count > 0;
        var permissions = grantedPermissions ?? new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        var report = new Dictionary<BackupCategory, CapabilityReportItem>();

        // 1. Device Identity
        report[BackupCategory.DeviceIdentity] = new CapabilityReportItem(
            Category: BackupCategory.DeviceIdentity,
            Status: CapabilityStatus.Available,
            Reason: "Device properties and build descriptors are readable via public platform APIs and ADB.",
            RequiredPermission: "None",
            EstimatedItemCount: 1,
            EstimatedSizeBytes: 1024
        );

        var hasPartialVisual = permissions.GetValueOrDefault("READ_MEDIA_VISUAL_USER_SELECTED", false)
            || permissions.GetValueOrDefault("android.permission.READ_MEDIA_VISUAL_USER_SELECTED", false);

        bool HasPerm(string shortName, string fullName) =>
            permissions.GetValueOrDefault(fullName, permissions.GetValueOrDefault(shortName, false));

        // 2. Photos
        var hasLegacyStorage = HasPerm("READ_EXTERNAL_STORAGE", "android.permission.READ_EXTERNAL_STORAGE");
        var hasPhotoPerm = device.ApiLevel >= 33
            ? HasPerm("READ_MEDIA_IMAGES", "android.permission.READ_MEDIA_IMAGES")
            : hasLegacyStorage;

        var photoStatus = !hasProbe
            ? CapabilityStatus.NotTested
            : hasPhotoPerm
                ? (device.ApiLevel >= 34 && hasPartialVisual ? CapabilityStatus.PartialAccess : CapabilityStatus.AvailableWithPermission)
                : (device.ApiLevel >= 34 && hasPartialVisual ? CapabilityStatus.PartialAccess : CapabilityStatus.PermissionDenied);

        report[BackupCategory.Photos] = new CapabilityReportItem(
            Category: BackupCategory.Photos,
            Status: photoStatus,
            Reason: !hasProbe
                ? "Not yet probed on device. Connect companion or run capability probe to verify permission."
                : photoStatus == CapabilityStatus.PartialAccess
                    ? "Android 14+ Partial Photo Access granted: only user-selected photos are visible."
                    : hasPhotoPerm
                        ? "MediaStore image collection accessible in full resolution."
                        : "Media read permission denied on device. Grant access in ARCHEION Companion.",
            RequiredPermission: device.ApiLevel >= 33 ? "READ_MEDIA_IMAGES" : "READ_EXTERNAL_STORAGE",
            EstimatedItemCount: 0,
            EstimatedSizeBytes: 0
        );

        // 3. Videos
        var hasVideoPerm = device.ApiLevel >= 33
            ? HasPerm("READ_MEDIA_VIDEO", "android.permission.READ_MEDIA_VIDEO")
            : hasLegacyStorage;

        var videoStatus = !hasProbe
            ? CapabilityStatus.NotTested
            : hasVideoPerm
                ? (device.ApiLevel >= 34 && hasPartialVisual ? CapabilityStatus.PartialAccess : CapabilityStatus.AvailableWithPermission)
                : (device.ApiLevel >= 34 && hasPartialVisual ? CapabilityStatus.PartialAccess : CapabilityStatus.PermissionDenied);

        report[BackupCategory.Videos] = new CapabilityReportItem(
            Category: BackupCategory.Videos,
            Status: videoStatus,
            Reason: !hasProbe
                ? "Not yet probed on device. Connect companion or run capability probe."
                : hasVideoPerm
                    ? "MediaStore video collection accessible."
                    : "Video read permission denied on device.",
            RequiredPermission: device.ApiLevel >= 33 ? "READ_MEDIA_VIDEO" : "READ_EXTERNAL_STORAGE",
            EstimatedItemCount: 0,
            EstimatedSizeBytes: 0
        );

        // 4. Audio
        var hasAudioPerm = device.ApiLevel >= 33
            ? HasPerm("READ_MEDIA_AUDIO", "android.permission.READ_MEDIA_AUDIO")
            : hasLegacyStorage;

        report[BackupCategory.Audio] = new CapabilityReportItem(
            Category: BackupCategory.Audio,
            Status: !hasProbe ? CapabilityStatus.NotTested : (hasAudioPerm ? CapabilityStatus.AvailableWithPermission : CapabilityStatus.PermissionDenied),
            Reason: !hasProbe
                ? "Not yet probed on device."
                : hasAudioPerm ? "MediaStore audio collection accessible." : "Audio read permission denied on device.",
            RequiredPermission: device.ApiLevel >= 33 ? "READ_MEDIA_AUDIO" : "READ_EXTERNAL_STORAGE",
            EstimatedItemCount: 0,
            EstimatedSizeBytes: 0
        );

        // 5. Documents & Downloads
        var hasSafGranted = permissions.GetValueOrDefault("SAF_USER_FOLDERS", false);
        report[BackupCategory.Documents] = new CapabilityReportItem(
            Category: BackupCategory.Documents,
            Status: hasSafGranted ? CapabilityStatus.Available : CapabilityStatus.AvailableWithUserAction,
            Reason: hasSafGranted
                ? "SAF directory grant active; user-selected Documents and folders can be streamed."
                : "Select Documents via Storage Access Framework (SAF) in Companion, or pull shared /sdcard/Documents over authorized ADB.",
            RequiredPermission: "User Action (SAF folder selection or ADB)",
            EstimatedItemCount: 0,
            EstimatedSizeBytes: 0
        );

        report[BackupCategory.Downloads] = new CapabilityReportItem(
            Category: BackupCategory.Downloads,
            Status: hasSafGranted ? CapabilityStatus.Available : CapabilityStatus.AvailableWithUserAction,
            Reason: "Select Download directory via SAF in Companion, or pull shared /sdcard/Download over authorized ADB.",
            RequiredPermission: "User Action (SAF folder selection or ADB)",
            EstimatedItemCount: 0,
            EstimatedSizeBytes: 0
        );

        // 6. User Folders
        report[BackupCategory.UserFolders] = new CapabilityReportItem(
            Category: BackupCategory.UserFolders,
            Status: hasSafGranted ? CapabilityStatus.Available : CapabilityStatus.AvailableWithUserAction,
            Reason: "SAF ACTION_OPEN_DOCUMENT_TREE enables selective user folder extraction. System roots and Android/data are restricted by OS.",
            RequiredPermission: "User Action (SAF folder selection)",
            EstimatedItemCount: 0,
            EstimatedSizeBytes: 0
        );

        // 7. Contacts
        var hasContactsPerm = HasPerm("READ_CONTACTS", "android.permission.READ_CONTACTS");
        report[BackupCategory.Contacts] = new CapabilityReportItem(
            Category: BackupCategory.Contacts,
            Status: !hasProbe ? CapabilityStatus.NotTested : (hasContactsPerm ? CapabilityStatus.AvailableWithPermission : CapabilityStatus.PermissionDenied),
            Reason: !hasProbe
                ? "Not yet probed on device."
                : hasContactsPerm ? "Contacts Provider export to standard vCard (.vcf) format ready." : "READ_CONTACTS permission denied.",
            RequiredPermission: "android.permission.READ_CONTACTS",
            EstimatedItemCount: 0,
            EstimatedSizeBytes: 0
        );

        // 8. Calendar
        var hasCalendarPerm = HasPerm("READ_CALENDAR", "android.permission.READ_CALENDAR");
        report[BackupCategory.Calendar] = new CapabilityReportItem(
            Category: BackupCategory.Calendar,
            Status: !hasProbe ? CapabilityStatus.NotTested : (hasCalendarPerm ? CapabilityStatus.AvailableWithPermission : CapabilityStatus.PermissionDenied),
            Reason: !hasProbe
                ? "Not yet probed on device."
                : hasCalendarPerm ? "Calendar Provider export to standard iCalendar (.ics) format ready." : "READ_CALENDAR permission denied.",
            RequiredPermission: "android.permission.READ_CALENDAR",
            EstimatedItemCount: 0,
            EstimatedSizeBytes: 0
        );

        // 9. App Inventory
        report[BackupCategory.AppInventory] = new CapabilityReportItem(
            Category: BackupCategory.AppInventory,
            Status: CapabilityStatus.Available,
            Reason: "Installed package names, versions, and installers enumerated via PackageManager or ADB.",
            RequiredPermission: "None (or QUERY_ALL_PACKAGES for full package names)",
            EstimatedItemCount: 0,
            EstimatedSizeBytes: 0
        );

        // 10. APK Binaries
        report[BackupCategory.Apks] = new CapabilityReportItem(
            Category: BackupCategory.Apks,
            Status: CapabilityStatus.Available,
            Reason: "Accessible base APK binaries and split bundles can be exported for archival and reinstall.",
            RequiredPermission: "None / ADB authorized",
            EstimatedItemCount: 0,
            EstimatedSizeBytes: 0
        );

        // 11. App-Private Data (Strict non-root boundary)
        report[BackupCategory.AppPrivateData] = new CapabilityReportItem(
            Category: BackupCategory.AppPrivateData,
            Status: CapabilityStatus.BlockedByOS,
            Reason: "Android Linux kernel UID sandbox restricts access to /data/data/<package>/ without root or custom app integration.",
            RequiredPermission: "Blocked by OS (Non-root baseline)",
            EstimatedItemCount: 0,
            EstimatedSizeBytes: 0
        );

        // 12. SMS & Call Logs
        report[BackupCategory.Sms] = new CapabilityReportItem(
            Category: BackupCategory.Sms,
            Status: CapabilityStatus.BlockedByOS,
            Reason: "SMS read access requires setting companion as default SMS role on modern Android.",
            RequiredPermission: "Default SMS App Role (Blocked in baseline mode)",
            EstimatedItemCount: 0,
            EstimatedSizeBytes: 0
        );

        report[BackupCategory.CallLogs] = new CapabilityReportItem(
            Category: BackupCategory.CallLogs,
            Status: CapabilityStatus.BlockedByOS,
            Reason: "Call log provider access requires privileged dialer role.",
            RequiredPermission: "Default Dialer Role (Blocked in baseline mode)",
            EstimatedItemCount: 0,
            EstimatedSizeBytes: 0
        );

        // 13. System Settings
        report[BackupCategory.SystemSettings] = new CapabilityReportItem(
            Category: BackupCategory.SystemSettings,
            Status: CapabilityStatus.Limited,
            Reason: "Only non-secure public system settings can be queried. Global system state is OEM-restricted.",
            RequiredPermission: "None",
            EstimatedItemCount: 0,
            EstimatedSizeBytes: 0
        );

        return new CapabilityAssessment
        {
            Id = Guid.NewGuid(),
            DeviceId = device.Id,
            ApiLevel = device.ApiLevel,
            AssessedAtUtc = DateTimeOffset.UtcNow,
            CategoryCapabilities = report
        };
    }
}

#if POS_LAN_SERVER
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.App;

// Least privilege: only the LAN Server build declares the foreground-service permissions.
[assembly: UsesPermission("android.permission.FOREGROUND_SERVICE")]
[assembly: UsesPermission("android.permission.FOREGROUND_SERVICE_SPECIAL_USE")]
[assembly: UsesPermission("android.permission.POST_NOTIFICATIONS")]

namespace Pos.App;

/// <summary>
/// Requests foreground priority for the Android LAN Server process. This does not guarantee
/// survival under Doze, OEM battery restrictions, force-stop or reboot. The notification is the
/// visible, user-controllable signal that this device is serving the shop network. It carries no
/// business data, address or pin.
/// </summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeSpecialUse)]
public sealed class LanServerForegroundService : Service
{
    private const string ChannelId = "pos-lan-server";
    private const int NotificationId = 7401;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        EnsureChannel();
        var notification = new NotificationCompat.Builder(this, ChannelId)
            .SetContentTitle("Dịch vụ máy chủ POS")
            .SetContentText("Kiểm tra Cài đặt để xem trạng thái kết nối máy chủ LAN.")
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
            .SetOngoing(true)
            .SetPriority(NotificationCompat.PriorityLow)
            .Build();
        if (OperatingSystem.IsAndroidVersionAtLeast(34))
            StartForeground(NotificationId, notification, ForegroundService.TypeSpecialUse);
        else if (OperatingSystem.IsAndroidVersionAtLeast(29))
            StartForeground(NotificationId, notification, ForegroundService.TypeNone);
        else
            StartForeground(NotificationId, notification);
        // Do not silently resurrect the process/listener after an OS kill without its UI lifecycle.
        // The operator explicitly reopens the app; retained identity is always reused.
        return StartCommandResult.NotSticky;
    }

    private void EnsureChannel()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;
        var manager = (NotificationManager?)GetSystemService(NotificationService);
        if (manager?.GetNotificationChannel(ChannelId) is not null) return;
        manager?.CreateNotificationChannel(new NotificationChannel(ChannelId, "Máy chủ POS", NotificationImportance.Low)
        {
            Description = "Hiển thị khi thiết bị này đang chạy máy chủ LAN của POS."
        });
    }
}
#endif

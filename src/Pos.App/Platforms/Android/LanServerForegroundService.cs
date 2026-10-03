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
/// Keeps the Android LAN Server process at foreground priority so the OS does not suspend the
/// HTTPS listener while the screen is off or another app is in front. The notification is the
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
            .SetContentTitle("Máy chủ POS đang chạy")
            .SetContentText("Thiết bị này đang phục vụ các máy bán hàng trong mạng LAN.")
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
            .SetOngoing(true)
            .SetPriority(NotificationCompat.PriorityLow)
            .Build();
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
            StartForeground(NotificationId, notification, ForegroundService.TypeSpecialUse);
        else
            StartForeground(NotificationId, notification);
        return StartCommandResult.Sticky;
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

#if __ANDROID__
using Android.Content;
using Android.Content.PM;
using Android.Database;
using Android.OS;
using Android.Provider;
using Pos.Core;

namespace Pos.Uno.Platforms.Android;

[ContentProvider(
    ["com.beansandbills.pos.updateprovider"],
    Exported = false,
    GrantUriPermissions = true)]
public sealed class PosUpdateFileProvider : ContentProvider
{
    public const string Authority = "com.beansandbills.pos.updateprovider";

    public override bool OnCreate() => true;

    public override string? GetType(global::Android.Net.Uri uri) => "application/vnd.android.package-archive";

    public override ParcelFileDescriptor? OpenFile(global::Android.Net.Uri uri, string mode)
    {
        var context = Context ?? throw new InvalidOperationException("Android Context is unavailable.");
        var cacheDir = context.CacheDir ?? throw new InvalidOperationException("Android CacheDir is unavailable.");
        var target = new Java.IO.File(Path.Combine(cacheDir.AbsolutePath, "updates", "orkoi-update.apk"));
        if (!target.Exists())
        {
            throw new Java.IO.FileNotFoundException("Không tìm thấy file APK cập nhật.");
        }
        return ParcelFileDescriptor.Open(target, ParcelFileMode.ReadOnly);
    }

    public override int Delete(global::Android.Net.Uri uri, string? selection, string[]? selectionArgs) => 0;
    public override global::Android.Net.Uri? Insert(global::Android.Net.Uri uri, ContentValues? values) => null;
    public override ICursor? Query(global::Android.Net.Uri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder) => null;
    public override int Update(global::Android.Net.Uri uri, ContentValues? values, string? selection, string[]? selectionArgs) => 0;
}

public sealed class AndroidAppUpdatePackageLauncher : IAppUpdatePackageLauncher
{
    public Task<string> LaunchInstallAsync(AppUpdateDownloadResult package, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(package);
        if (!File.Exists(package.FilePath))
        {
            throw new FileNotFoundException("Không tìm thấy file APK cập nhật đã tải.", package.FilePath);
        }

        var context = global::Android.App.Application.Context;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O && context.PackageManager is { } pm && !pm.CanRequestPackageInstalls())
        {
            var permissionIntent = new Intent(Settings.ActionManageUnknownAppSources,
                global::Android.Net.Uri.Parse($"package:{context.PackageName}"));
            permissionIntent.AddFlags(ActivityFlags.NewTask);
            context.StartActivity(permissionIntent);
            return Task.FromResult("Hãy bật cho phép 'Cài đặt ứng dụng không xác định' cho ORKOI POS rồi bấm Cập nhật lại.");
        }

        var cacheDir = context.CacheDir ?? throw new InvalidOperationException("Không truy cập được thư mục cache.");
        var updatesDir = Path.Combine(cacheDir.AbsolutePath, "updates");
        Directory.CreateDirectory(updatesDir);
        var stagedApk = Path.Combine(updatesDir, "orkoi-update.apk");
        File.Copy(package.FilePath, stagedApk, overwrite: true);

        var contentUri = global::Android.Net.Uri.Parse($"content://{PosUpdateFileProvider.Authority}/orkoi-update.apk")!;
        var installIntent = new Intent(Intent.ActionView);
        installIntent.SetDataAndType(contentUri, "application/vnd.android.package-archive");
        installIntent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.NewTask);
        context.StartActivity(installIntent);

        return Task.FromResult("Đã mở trình cài đặt Android. Bấm 'Cập nhật' để hoàn tất.");
    }
}
#endif

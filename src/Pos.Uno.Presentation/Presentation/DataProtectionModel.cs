using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public enum UnoBackupDestinationKind
{
    OneDrive,
    GoogleDrive,
    Other
}

public sealed record UnoCloudBackupDestination(
    UnoBackupDestinationKind Kind,
    string ProviderName,
    string RootDirectory)
{
    public string SuggestedBackupDirectory => Path.Combine(RootDirectory, "BeansAndBills", "Backups");
}

[ReactiveBindable]
public sealed partial class DataProtectionModel
{
    private readonly IDataProtectionService _protection;
    private readonly ISettingsStore _settings;

    private IReadOnlyList<UnoCloudBackupDestination> _cloudDestinations = [];
    private BackupValidation? _restoreValidation;

    public DataProtectionModel(IDataProtectionService protection, ISettingsStore settings)
    {
        _protection = protection ?? throw new ArgumentNullException(nameof(protection));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> FeatureEnabled => State<bool>.Value(this, () => true);
    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    public IState<string> LastSuccessText => State<string>.Value(this, () => "Chưa có");
    public IState<string> RestorePendingText => State<string>.Value(this, () => "Không có");
    public IState<string> LastErrorText => State<string>.Value(this, () => string.Empty);
    public IState<bool> BackupHealthNeedsAttention => State<bool>.Value(this, () => false);
    public IState<string> BackupHealthMessage => State<string>.Value(this, () => string.Empty);

    public IState<string> DestinationKindInput => State<string>.Value(this, () => nameof(UnoBackupDestinationKind.Other));
    public IState<string> CloudStatusTitle => State<string>.Value(this, () => string.Empty);
    public IState<string> CloudStatusDetail => State<string>.Value(this, () => string.Empty);
    public IState<bool> CloudStatusNeedsWarning => State<bool>.Value(this, () => false);
    public IState<bool> CloudDestinationMissing => State<bool>.Value(this, () => false);

    public IState<string> DestinationInput => State<string>.Value(this, () => string.Empty);
    public IState<bool> ScheduleEnabled => State<bool>.Value(this, () => false);
    public IState<string> IntervalHoursInput => State<string>.Value(this, () => "24");

    // Restore section
    public IState<string> RestoreFilePathInput => State<string>.Value(this, () => string.Empty);
    public IState<bool> HasRestoreValidation => State<bool>.Value(this, () => false);
    public IState<bool> RestoreIsValid => State<bool>.Value(this, () => false);
    public IState<string> RestorePreviewText => State<string>.Value(this, () => "Chưa kiểm tra file backup.");
    public IState<string> RestoreDeviceId => State<string>.Value(this, () => string.Empty);
    public IState<bool> RequiresDeviceIdentityConfirmation => State<bool>.Value(this, () => false);
    public IState<bool> DeviceIdentityConfirmed => State<bool>.Value(this, () => false);
    public IState<string> RestoreConfirmationInput => State<string>.Value(this, () => string.Empty);
    public IState<bool> RestorePending => State<bool>.Value(this, () => false);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        var toggles = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
        await FeatureEnabled.SetAsync(toggles.DataProtectionEnabled, ct);

        _cloudDestinations = DiscoverCloudDestinations();
        await _protection.RunScheduledBackupIfDueAsync(ct).ConfigureAwait(false);
        await LoadAsync(ct);
    }

    public async ValueTask LoadAsync(CancellationToken ct = default)
    {
        try
        {
            var status = await _protection.GetStatusAsync(ct).ConfigureAwait(false);
            var health = BackupHealthPolicy.Evaluate(status, DateTimeOffset.Now);

            await LastSuccessText.UpdateAsync(_ => status.LastSuccessfulAt is { } v ? v.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) : "Chưa có", ct);
            await RestorePending.SetAsync(status.RestorePending, ct);
            await RestorePendingText.UpdateAsync(_ => status.RestorePending ? "Chờ khởi động lại" : "Không có", ct);
            await LastErrorText.UpdateAsync(_ => status.LastError ?? string.Empty, ct);
            await BackupHealthNeedsAttention.SetAsync(health.NeedsAttention, ct);
            await BackupHealthMessage.UpdateAsync(_ => health.Message, ct);

            await DestinationInput.UpdateAsync(_ => status.Schedule.DestinationDirectory, ct);
            await ScheduleEnabled.SetAsync(status.Schedule.Enabled, ct);
            await IntervalHoursInput.UpdateAsync(_ => status.Schedule.IntervalHours.ToString(CultureInfo.InvariantCulture), ct);

            var kind = MatchKind(status.Schedule.DestinationDirectory, _cloudDestinations);
            await UpdateCloudDestinationStateAsync(kind, status.Schedule.DestinationDirectory, ct);
        }
        catch (Exception ex)
        {
            await SetFeedbackAsync(ex.Message, isError: true, ct);
        }
    }

    public async ValueTask SelectDestinationKindAsync(string kindText, CancellationToken ct = default)
    {
        if (!Enum.TryParse<UnoBackupDestinationKind>(kindText, out var kind))
            kind = UnoBackupDestinationKind.Other;

        var detected = _cloudDestinations.FirstOrDefault(x => x.Kind == kind);
        var nextDest = detected is not null
            ? detected.SuggestedBackupDirectory
            : kind is UnoBackupDestinationKind.OneDrive or UnoBackupDestinationKind.GoogleDrive
                ? string.Empty
                : (await DestinationInput ?? string.Empty);

        await DestinationInput.UpdateAsync(_ => nextDest, ct);
        await UpdateCloudDestinationStateAsync(kind, nextDest, ct);
    }

    private async Task UpdateCloudDestinationStateAsync(UnoBackupDestinationKind kind, string destination, CancellationToken ct)
    {
        await DestinationKindInput.UpdateAsync(_ => kind.ToString(), ct);
        var selectedCloud = _cloudDestinations.FirstOrDefault(x => x.Kind == kind);
        var isCloud = kind is UnoBackupDestinationKind.OneDrive or UnoBackupDestinationKind.GoogleDrive;
        var missing = isCloud && string.IsNullOrWhiteSpace(destination);
        await CloudDestinationMissing.SetAsync(missing, ct);

        if (!isCloud)
        {
            await CloudStatusTitle.UpdateAsync(_ => string.Empty, ct);
            await CloudStatusDetail.UpdateAsync(_ => string.Empty, ct);
            await CloudStatusNeedsWarning.SetAsync(false, ct);
            return;
        }

        if (selectedCloud is not null)
        {
            await CloudStatusNeedsWarning.SetAsync(false, ct);
            await CloudStatusTitle.UpdateAsync(_ => $"Đã tìm thấy {selectedCloud.ProviderName}", ct);
            await CloudStatusDetail.UpdateAsync(_ =>
                $"POS chỉ xác nhận file đã tạo trên máy. Sau lần backup đầu tiên, hãy kiểm tra trạng thái đồng bộ trong ứng dụng {selectedCloud.ProviderName}.", ct);
        }
        else
        {
            var provider = kind == UnoBackupDestinationKind.OneDrive ? "OneDrive" : "Google Drive";
            await CloudStatusNeedsWarning.SetAsync(true, ct);
            await CloudStatusTitle.UpdateAsync(_ => "Chưa tự tìm thấy thư mục đồng bộ", ct);
            await CloudStatusDetail.UpdateAsync(_ =>
                $"Hãy cài và đăng nhập ứng dụng {provider}, sau đó nhập thư mục đồng bộ bên dưới. POS vẫn hoạt động offline.", ct);
        }
    }

    public async ValueTask CreateBackupAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        await FeedbackMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var dest = await DestinationInput ?? string.Empty;
            var path = await _protection.CreateBackupAsync(dest, automatic: false, ct).ConfigureAwait(false);
            await SetFeedbackAsync($"Đã tạo backup: {path}", isError: false, ct);
            await LoadAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
        finally { await IsBusy.SetAsync(false, ct); }
    }

    public async ValueTask ExportBusinessDataAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        await FeedbackMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var dest = await DestinationInput ?? string.Empty;
            var path = await _protection.ExportBusinessDataAsync(dest, ct).ConfigureAwait(false);
            await SetFeedbackAsync($"Đã xuất dữ liệu: {path}", isError: false, ct);
            await LoadAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
        finally { await IsBusy.SetAsync(false, ct); }
    }

    public async ValueTask SaveScheduleAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        await FeedbackMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var hours = int.TryParse(await IntervalHoursInput, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
            var dest = await DestinationInput ?? string.Empty;
            await _protection.SetScheduleAsync(new BackupSchedule(await ScheduleEnabled, hours, dest), ct).ConfigureAwait(false);
            await SetFeedbackAsync("Đã lưu lịch backup.", isError: false, ct);
            await LoadAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
        finally { await IsBusy.SetAsync(false, ct); }
    }

    public async ValueTask ValidateRestoreFileAsync(CancellationToken ct = default)
    {
        await FeedbackMessage.UpdateAsync(_ => string.Empty, ct);
        await DeviceIdentityConfirmed.SetAsync(false, ct);
        var filePath = (await RestoreFilePathInput ?? string.Empty).Trim();
        try
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                throw new InvalidOperationException("Không tìm thấy file .bbbackup tại đường dẫn đã nhập.");

            await using var stream = File.OpenRead(filePath);
            _restoreValidation = await _protection.ValidateAsync(stream, ct).ConfigureAwait(false);
            await ApplyRestoreValidationAsync(_restoreValidation, ct);
        }
        catch (Exception ex)
        {
            _restoreValidation = new BackupValidation(false, Error: DescribeRestoreFailure(ex));
            await ApplyRestoreValidationAsync(_restoreValidation, ct);
        }
    }

    /// <summary>
    /// Operators must never read a raw archive/IO exception (e.g. "Central Directory corrupt.") in a
    /// Vietnamese store app; map the expected failure families to an actionable message.
    /// </summary>
    private static string DescribeRestoreFailure(Exception ex) => ex switch
    {
        InvalidOperationException or ArgumentException or NotSupportedException => ex.Message,
        _ => "File .bbbackup không hợp lệ hoặc đã hỏng. Hãy chọn lại file sao lưu đúng định dạng."
    };

    private async Task ApplyRestoreValidationAsync(BackupValidation validation, CancellationToken ct)
    {
        await HasRestoreValidation.SetAsync(true, ct);
        await RestoreIsValid.SetAsync(validation.IsValid, ct);
        var deviceId = validation.Manifest?.StoreIdentity?.DeviceId ?? string.Empty;
        await RestoreDeviceId.UpdateAsync(_ => deviceId, ct);
        await RequiresDeviceIdentityConfirmation.SetAsync(!string.IsNullOrWhiteSpace(deviceId), ct);

        var text = validation.Manifest is { } m
            ? $"Tạo lúc {m.CreatedAt.ToLocalTime():dd/MM/yyyy HH:mm}; phiên bản {m.ApplicationVersion}; chi nhánh {DisplayStoreIdentity(m.StoreIdentity)}."
            : validation.Error ?? "Chưa kiểm tra file backup.";
        await RestorePreviewText.UpdateAsync(_ => text, ct);
    }

    public async ValueTask QueueRestoreAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        await FeedbackMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            if (_restoreValidation?.IsValid != true)
                throw new InvalidOperationException("Hãy kiểm tra file .bbbackup hợp lệ trước khi khôi phục.");
            if (await RequiresDeviceIdentityConfirmation && !await DeviceIdentityConfirmed)
                throw new InvalidOperationException("Cần xác nhận thiết bị thay thế/bản sao trước khi khôi phục.");

            var filePath = (await RestoreFilePathInput ?? string.Empty).Trim();
            if (!File.Exists(filePath))
                throw new InvalidOperationException("Không tìm thấy file .bbbackup.");

            await using var stream = File.OpenRead(filePath);
            var confirmation = await RestoreConfirmationInput ?? string.Empty;
            var safety = await _protection.QueueRestoreAsync(stream, confirmation, ct).ConfigureAwait(false);
            await RestorePending.SetAsync(true, ct);
            await RestorePendingText.UpdateAsync(_ => "Chờ khởi động lại", ct);
            await SetFeedbackAsync($"Restore đã sẵn sàng. Safety backup: {safety}. Đóng và mở lại ứng dụng để hoàn tất.", isError: false, ct);
            await LoadAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
        finally { await IsBusy.SetAsync(false, ct); }
    }

    private static string DisplayStoreIdentity(LocalStoreIdentity? identity)
    {
        if (identity is null) return "chưa có metadata";
        var store = !string.IsNullOrWhiteSpace(identity.StoreName) ? identity.StoreName : identity.StoreCode;
        var org = !string.IsNullOrWhiteSpace(identity.OrganizationName) ? identity.OrganizationName : identity.OrganizationId;
        var dev = !string.IsNullOrWhiteSpace(identity.DeviceName) ? identity.DeviceName : identity.DeviceId;
        var parts = new[] { org, store, dev }.Where(x => !string.IsNullOrWhiteSpace(x));
        var label = string.Join(" / ", parts);
        return string.IsNullOrWhiteSpace(label) ? "chưa đặt tổ chức/chi nhánh/thiết bị" : label;
    }

    private static IReadOnlyList<UnoCloudBackupDestination> DiscoverCloudDestinations()
    {
        var destinations = new List<UnoCloudBackupDestination>();
        foreach (var variable in new[] { "OneDriveCommercial", "OneDriveConsumer", "OneDrive" })
        {
            var root = Environment.GetEnvironmentVariable(variable);
            if (TryAdd(destinations, UnoBackupDestinationKind.OneDrive, "OneDrive", root)) break;
        }
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var addedDrive = false;
        foreach (var candidate in new[] { Path.Combine(profile, "Google Drive"), Path.Combine(profile, "My Drive") })
        {
            if (TryAdd(destinations, UnoBackupDestinationKind.GoogleDrive, "Google Drive", candidate))
            {
                addedDrive = true;
                break;
            }
        }
        if (!addedDrive)
        {
            try
            {
                foreach (var drive in DriveInfo.GetDrives().Where(x => x.IsReady))
                {
                    foreach (var folder in new[] { "My Drive", "Google Drive" })
                        if (TryAdd(destinations, UnoBackupDestinationKind.GoogleDrive, "Google Drive", Path.Combine(drive.RootDirectory.FullName, folder)))
                            return destinations;
                }
            }
            catch { }
        }
        return destinations;

        static bool TryAdd(List<UnoCloudBackupDestination> list, UnoBackupDestinationKind kind, string name, string? root)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return false;
            list.Add(new(kind, name, Path.GetFullPath(root)));
            return true;
        }
    }

    internal static UnoBackupDestinationKind MatchKind(string? destination, IReadOnlyList<UnoCloudBackupDestination> discovered)
    {
        if (string.IsNullOrWhiteSpace(destination)) return UnoBackupDestinationKind.Other;
        foreach (var candidate in discovered)
        {
            try
            {
                var rel = Path.GetRelativePath(Path.GetFullPath(candidate.RootDirectory), Path.GetFullPath(destination));
                if (rel != ".." && !rel.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !Path.IsPathRooted(rel))
                    return candidate.Kind;
            }
            catch { }
        }
        try
        {
            var segments = Path.GetFullPath(destination).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (segments.Any(s => s.Contains("OneDrive", StringComparison.OrdinalIgnoreCase))) return UnoBackupDestinationKind.OneDrive;
            if (segments.Any(s => s.Equals("Google Drive", StringComparison.OrdinalIgnoreCase) || s.Equals("My Drive", StringComparison.OrdinalIgnoreCase)))
                return UnoBackupDestinationKind.GoogleDrive;
        }
        catch { }
        return UnoBackupDestinationKind.Other;
    }

    private async Task SetFeedbackAsync(string message, bool isError, CancellationToken ct)
    {
        await FeedbackIsError.SetAsync(isError, ct);
        await FeedbackMessage.UpdateAsync(_ => message, ct);
    }
}

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record OnboardingPreviewRow(
    int RowNumber,
    string StableKey,
    string ActionLabel,
    string Message);

public sealed partial record OnboardingCheckRow(
    string Code,
    string Label,
    string StateLabel,
    bool IsReady,
    string Detail,
    string ActionPath);

public sealed partial record OnboardingBatchRow(
    string Id,
    string CreatedAtFormatted,
    string ModuleLabel,
    string MetaText,
    string CountsText,
    string ActorName,
    string StatusLabel,
    string RollbackMessage,
    bool CanRollback);

[ReactiveBindable]
public sealed partial class DataOnboardingModel
{
    public const int SectionWizard = 0;
    public const int SectionImport = 1;
    public const int SectionChecklist = 2;
    public const int SectionHistory = 3;

    private readonly IDataOnboardingService _onboarding;
    private readonly ISettingsStore _settings;
    private readonly NavigationCoordinator _nav;

    private DataImportPreview? _preview;
    private OnboardingChecklist? _checklist;
    private OnboardingProgress? _progress;

    public DataOnboardingModel(IDataOnboardingService onboarding, ISettingsStore settings, NavigationCoordinator nav)
    {
        _onboarding = onboarding ?? throw new ArgumentNullException(nameof(onboarding));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _nav = nav ?? throw new ArgumentNullException(nameof(nav));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> FeatureEnabled => State<bool>.Value(this, () => true);
    public IState<int> SelectedSection => State<int>.Value(this, () => SectionImport);
    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    // Wizard
    public IState<string> WizardStepTitleText => State<string>.Value(this, () => string.Empty);
    public IState<string> WizardStepDescriptionText => State<string>.Value(this, () => string.Empty);
    public IState<string> WizardProgressText => State<string>.Value(this, () => "1 / 8");
    public IState<string> WizardCheckStateLabel => State<string>.Value(this, () => "Cần xử lý");
    public IState<string> WizardCheckDetail => State<string>.Value(this, () => string.Empty);
    public IState<string> WizardActionLabelText => State<string>.Value(this, () => "Mở cấu hình");
    public IState<bool> CanWizardPrev => State<bool>.Value(this, () => false);
    public IState<bool> CanWizardNext => State<bool>.Value(this, () => true);

    // CSV Import
    public IState<string> ModuleInput => State<string>.Value(this, () => nameof(DataImportModule.Category));
    public IState<string> PolicyInput => State<string>.Value(this, () => nameof(ImportDuplicatePolicy.Reject));
    public IState<string> CsvFilePathInput => State<string>.Value(this, () => string.Empty);
    public IState<string> CsvFileNameText => State<string>.Value(this, () => string.Empty);
    public IState<string> CsvContentInput => State<string>.Value(this, () => string.Empty);
    public IState<bool> HasPreview => State<bool>.Value(this, () => false);
    public IState<bool> CanCommit => State<bool>.Value(this, () => false);
    public IState<string> PreviewSummaryText => State<string>.Value(this, () => string.Empty);
    [Value] public IState<IImmutableList<OnboardingPreviewRow>> PreviewRows => State.Value(this, () => (IImmutableList<OnboardingPreviewRow>)ImmutableList<OnboardingPreviewRow>.Empty);
    [Value] public IState<IImmutableList<string>> PreviewGlobalErrors => State.Value(this, () => (IImmutableList<string>)ImmutableList<string>.Empty);

    // Checklist & History
    public IState<string> ConfirmationText => State<string>.Value(this, () => string.Empty);
    public IState<bool> CanGoLive => State<bool>.Value(this, () => false);
    [Value] public IState<IImmutableList<OnboardingCheckRow>> Checks => State.Value(this, () => (IImmutableList<OnboardingCheckRow>)ImmutableList<OnboardingCheckRow>.Empty);
    [Value] public IState<IImmutableList<OnboardingBatchRow>> Batches => State.Value(this, () => (IImmutableList<OnboardingBatchRow>)ImmutableList<OnboardingBatchRow>.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        var toggles = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
        await FeatureEnabled.SetAsync(toggles.DataOnboardingEnabled, ct);
        await ReloadAllAsync(ct);
    }

    public async ValueTask SelectSectionAsync(int section, CancellationToken ct = default)
        => await SelectedSection.SetAsync(Math.Clamp(section, SectionWizard, SectionHistory), ct);

    public async ValueTask ReloadAllAsync(CancellationToken ct = default)
    {
        try
        {
            await LoadBatchesCoreAsync(ct);
            await LoadChecklistCoreAsync(ct);
            _progress = await _onboarding.ProgressAsync(ct).ConfigureAwait(false);
            await RefreshWizardViewAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    private async Task LoadBatchesCoreAsync(CancellationToken ct)
    {
        var batches = await _onboarding.BatchesAsync(ct).ConfigureAwait(false);
        await Batches.UpdateAsync(_ => batches.Select(b => new OnboardingBatchRow(
            b.Id,
            b.CreatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
            ModuleLabel(b.Module),
            $"{b.FileName} · {b.Id[..Math.Min(8, b.Id.Length)]}",
            $"+{b.CreatedCount} · ↻{b.UpdatedCount} · −{b.SkippedCount}",
            b.ActorName,
            b.Status switch { ImportBatchStatus.Committed => "Đã commit", ImportBatchStatus.RolledBack => "Đã rollback", _ => "Rollback bị chặn" },
            b.RollbackMessage ?? string.Empty,
            b.Status != ImportBatchStatus.RolledBack)).ToImmutableList(), ct);
    }

    private async Task LoadChecklistCoreAsync(CancellationToken ct)
    {
        _checklist = await _onboarding.ChecklistAsync(ct).ConfigureAwait(false);
        await CanGoLive.SetAsync(_checklist.CanGoLive, ct);
        await ConfirmationText.UpdateAsync(_ => _checklist.ConfirmedAt is { } t
            ? $"Đã xác nhận bởi {_checklist.ConfirmedBy} lúc {t.ToLocalTime():dd/MM/yyyy HH:mm}."
            : _checklist.CanGoLive ? "Tất cả mục bắt buộc đã đạt." : "Chưa đủ điều kiện xác nhận go-live.", ct);

        await Checks.UpdateAsync(_ => _checklist.Checks.Select(c => new OnboardingCheckRow(
            c.Code,
            c.Label,
            CheckLabel(c.State),
            c.State == OnboardingCheckState.Ready,
            c.Detail,
            c.ActionPath)).ToImmutableList(), ct);
    }

    private async Task RefreshWizardViewAsync(CancellationToken ct)
    {
        var code = _progress?.CurrentStepCode ?? OnboardingWizardSteps.All[0];
        var index = Math.Max(0, Array.IndexOf([.. OnboardingWizardSteps.All], code));
        var currentCheck = _checklist?.Checks.FirstOrDefault(c => c.Code == code);

        await WizardStepTitleText.UpdateAsync(_ => WizardStepTitle(code), ct);
        await WizardStepDescriptionText.UpdateAsync(_ => WizardStepDescription(code), ct);
        await WizardProgressText.UpdateAsync(_ => $"Bước {index + 1} / {OnboardingWizardSteps.All.Count}", ct);
        await WizardCheckStateLabel.UpdateAsync(_ => currentCheck is null ? "Cần xử lý" : CheckLabel(currentCheck.State), ct);
        await WizardCheckDetail.UpdateAsync(_ => currentCheck?.Detail ?? string.Empty, ct);
        await WizardActionLabelText.UpdateAsync(_ => WizardActionLabel(code), ct);
        await CanWizardPrev.SetAsync(index > 0, ct);
        await CanWizardNext.SetAsync(index < OnboardingWizardSteps.All.Count - 1, ct);
    }

    public ValueTask MoveStepPrevAsync(CancellationToken ct = default) => MoveStepAsync(-1, ct);
    public ValueTask MoveStepNextAsync(CancellationToken ct = default) => MoveStepAsync(1, ct);

    private async ValueTask MoveStepAsync(int offset, CancellationToken ct)
    {
        var code = _progress?.CurrentStepCode ?? OnboardingWizardSteps.All[0];
        var index = Math.Max(0, Array.IndexOf([.. OnboardingWizardSteps.All], code));
        var target = Math.Clamp(index + offset, 0, OnboardingWizardSteps.All.Count - 1);
        try
        {
            _progress = await _onboarding.SetCurrentStepAsync(OnboardingWizardSteps.All[target], ct).ConfigureAwait(false);
            await RefreshWizardViewAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask OpenStepActionAsync(CancellationToken ct = default)
    {
        var code = _progress?.CurrentStepCode ?? OnboardingWizardSteps.All[0];
        var check = _checklist?.Checks.FirstOrDefault(c => c.Code == code);
        if (check is null || string.IsNullOrWhiteSpace(check.ActionPath)) return;
        if (check.ActionPath.Contains("import", StringComparison.OrdinalIgnoreCase)
            || check.ActionPath == "/data-onboarding")
        {
            await SelectSectionAsync(SectionImport, ct);
            return;
        }
        await _nav.ResolveAndNavigateAsync(check.ActionPath).ConfigureAwait(false);
    }

    public async ValueTask ExitWizardAsync(CancellationToken ct = default)
    {
        if (_progress?.StartedAt is null)
            _progress = await _onboarding.SetCurrentStepAsync(_progress?.CurrentStepCode ?? OnboardingWizardSteps.All[0], ct).ConfigureAwait(false);
        await _nav.ResolveAndNavigateAsync("/").ConfigureAwait(false);
    }

    public async ValueTask OpenCheckPathAsync(OnboardingCheckRow row, CancellationToken ct = default)
        => await _nav.ResolveAndNavigateAsync(row.ActionPath).ConfigureAwait(false);

    // CSV Import
    public async ValueTask LoadCsvFromPathAsync(CancellationToken ct = default)
    {
        await ResetPreviewAsync(ct);
        var path = (await CsvFilePathInput ?? string.Empty).Trim();
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new InvalidOperationException("Không tìm thấy file CSV tại đường dẫn đã nhập.");

            var info = new FileInfo(path);
            if (info.Length > 10 * 1024 * 1024)
                throw new InvalidOperationException("File CSV vượt quá giới hạn 10 MB.");

            var content = await File.ReadAllTextAsync(path, Encoding.UTF8, ct).ConfigureAwait(false);
            await CsvFileNameText.UpdateAsync(_ => Path.GetFileName(path), ct);
            await CsvContentInput.UpdateAsync(_ => content, ct);
            await SetFeedbackAsync("Đã đọc file. Chạy preview để kiểm tra từng dòng.", isError: false, ct);
        }
        catch (Exception ex)
        {
            await CsvContentInput.UpdateAsync(_ => string.Empty, ct);
            await SetFeedbackAsync(ex.Message, isError: true, ct);
        }
    }

    public async ValueTask PreviewAsync(CancellationToken ct = default)
    {
        var csv = await CsvContentInput ?? string.Empty;
        if (string.IsNullOrWhiteSpace(csv)) return;
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        try
        {
            var module = Enum.TryParse<DataImportModule>(await ModuleInput, out var m) ? m : DataImportModule.Category;
            var policy = Enum.TryParse<ImportDuplicatePolicy>(await PolicyInput, out var p) ? p : ImportDuplicatePolicy.Reject;
            _preview = await _onboarding.PreviewAsync(module, policy, csv, ct).ConfigureAwait(false);

            await HasPreview.SetAsync(true, ct);
            await CanCommit.SetAsync(_preview.CanCommit, ct);
            await PreviewSummaryText.UpdateAsync(_ =>
                $"Tạo {_preview.CreateCount} · Cập nhật {_preview.UpdateCount} · Bỏ qua {_preview.SkipCount} · Lỗi {_preview.ErrorCount}", ct);
            await PreviewGlobalErrors.UpdateAsync(_ => _preview.GlobalErrors.ToImmutableList(), ct);
            await PreviewRows.UpdateAsync(_ => _preview.Rows.Take(200).Select(r => new OnboardingPreviewRow(
                r.RowNumber,
                r.StableKey,
                r.Action switch { ImportRowAction.Create => "Tạo", ImportRowAction.Update => "Cập nhật", ImportRowAction.Skip => "Bỏ qua", _ => "Lỗi" },
                r.Message)).ToImmutableList(), ct);

            await SetFeedbackAsync(_preview.CanCommit ? "Preview hợp lệ. Chưa có dữ liệu nào được ghi." : "Preview còn lỗi; toàn bộ commit đang bị chặn.", isError: !_preview.CanCommit, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
        finally { await IsBusy.SetAsync(false, ct); }
    }

    public async ValueTask CommitAsync(CancellationToken ct = default)
    {
        var csv = await CsvContentInput ?? string.Empty;
        if (string.IsNullOrWhiteSpace(csv) || _preview is null) return;
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        try
        {
            var module = Enum.TryParse<DataImportModule>(await ModuleInput, out var m) ? m : DataImportModule.Category;
            var policy = Enum.TryParse<ImportDuplicatePolicy>(await PolicyInput, out var p) ? p : ImportDuplicatePolicy.Reject;
            var fileName = await CsvFileNameText;
            var batch = await _onboarding.CommitAsync(
                module,
                policy,
                string.IsNullOrWhiteSpace(fileName) ? "import.csv" : fileName,
                csv,
                _preview.Fingerprint,
                ct).ConfigureAwait(false);

            await SetFeedbackAsync($"Đã commit batch {batch.Id[..Math.Min(8, batch.Id.Length)]}: tạo {batch.CreatedCount}, cập nhật {batch.UpdatedCount}, bỏ qua {batch.SkippedCount}.", isError: false, ct);
            _preview = null;
            await HasPreview.SetAsync(false, ct);
            await CanCommit.SetAsync(false, ct);
            await LoadBatchesCoreAsync(ct);
            await LoadChecklistCoreAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
        finally { await IsBusy.SetAsync(false, ct); }
    }

    public async ValueTask RollbackBatchAsync(OnboardingBatchRow row, CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        try
        {
            var result = await _onboarding.RollbackAsync(row.Id, ct).ConfigureAwait(false);
            await SetFeedbackAsync(result.Message, isError: !result.Success, ct);
            await LoadBatchesCoreAsync(ct);
            await LoadChecklistCoreAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
        finally { await IsBusy.SetAsync(false, ct); }
    }

    public async ValueTask ConfirmGoLiveAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        try
        {
            await _onboarding.ConfirmGoLiveAsync(ct).ConfigureAwait(false);
            await LoadChecklistCoreAsync(ct);
            await SetFeedbackAsync("Đã lưu xác nhận checklist go-live.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
        finally { await IsBusy.SetAsync(false, ct); }
    }

    public async Task<(string FileName, string Content)> BuildTemplateExportAsync()
    {
        var module = Enum.TryParse<DataImportModule>(await ModuleInput, out var m) ? m : DataImportModule.Category;
        return ($"beans-bills-{module.ToString().ToLowerInvariant()}-v1.csv", _onboarding.Template(module));
    }

    public async ValueTask ResetPreviewAsync(CancellationToken ct = default)
    {
        _preview = null;
        await HasPreview.SetAsync(false, ct);
        await CanCommit.SetAsync(false, ct);
        await PreviewSummaryText.UpdateAsync(_ => string.Empty, ct);
        await PreviewGlobalErrors.UpdateAsync(_ => ImmutableList<string>.Empty, ct);
        await PreviewRows.UpdateAsync(_ => ImmutableList<OnboardingPreviewRow>.Empty, ct);
    }

    private static string ModuleLabel(DataImportModule m) => m switch
    {
        DataImportModule.Category => "Danh mục",
        DataImportModule.Product => "Món",
        DataImportModule.Option => "Option",
        DataImportModule.Customer => "Khách hàng",
        DataImportModule.Ingredient => "Nguyên liệu",
        DataImportModule.OpeningStock => "Tồn đầu kỳ",
        DataImportModule.Supplier => "Nhà cung cấp",
        _ => m.ToString()
    };

    private static string CheckLabel(OnboardingCheckState state) => state switch
    {
        OnboardingCheckState.Ready => "Đạt",
        OnboardingCheckState.Optional => "Không bắt buộc",
        _ => "Cần xử lý"
    };

    private static string WizardStepTitle(string code) => code switch
    {
        "seller-vat" => "Thông tin cửa hàng và thuế",
        "users" => "Quản trị viên và phân quyền",
        "payment" => "Phương thức thanh toán",
        "printer" => "Máy in hóa đơn",
        "backup" => "Sao lưu dữ liệu",
        "catalog" => "Menu bán hàng",
        "inventory" => "Kho và tồn đầu kỳ",
        _ => "Tổng kết go-live"
    };

    private static string WizardStepDescription(string code) => code switch
    {
        "seller-vat" => "Kiểm tra tên người bán, mã số thuế và VAT.",
        "users" => "Đảm bảo có quản trị viên hoạt động và phân quyền phù hợp.",
        "payment" => "Bật ít nhất một phương thức thanh toán phù hợp với cửa hàng.",
        "printer" => "Cấu hình và test máy in thật trước khi vận hành.",
        "backup" => "Chọn điểm đến và tạo một bản backup thành công.",
        "catalog" => "Tạo thủ công hoặc import ít nhất một danh mục và một món đang bán.",
        "inventory" => "Nếu bật kho, nhập nguyên liệu và tồn đầu kỳ trước khi bán.",
        _ => "Kiểm tra toàn bộ cấu hình và xác nhận sẵn sàng."
    };

    private static string WizardActionLabel(string code) => code switch
    {
        "catalog" or "inventory" => "Mở công cụ import",
        "users" => "Mở tài khoản và vai trò",
        "printer" => "Mở kiểm tra thiết bị",
        "backup" => "Mở sao lưu dữ liệu",
        _ => "Mở cấu hình"
    };

    private async Task SetFeedbackAsync(string message, bool isError, CancellationToken ct)
    {
        await FeedbackIsError.SetAsync(isError, ct);
        await FeedbackMessage.UpdateAsync(_ => message, ct);
    }
}

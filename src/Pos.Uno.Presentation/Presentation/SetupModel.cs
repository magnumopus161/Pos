using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

[ReactiveBindable]
public sealed partial class SetupModel
{
    private readonly IPosSession _auth;
    private readonly IDataOnboardingService _onboarding;
    private readonly NavigationCoordinator _navigation;

    public SetupModel(
        IPosSession auth,
        IDataOnboardingService onboarding,
        NavigationCoordinator navigation)
    {
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _onboarding = onboarding ?? throw new ArgumentNullException(nameof(onboarding));
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
    }

    public IState<string> DisplayName => State.Value(this, () => string.Empty);
    public IState<string> Username => State.Value(this, () => string.Empty);
    public IState<string> Password => State.Value(this, () => string.Empty);
    public IState<string> ConfirmPassword => State.Value(this, () => string.Empty);

    public IState<string?> DisplayNameError => State.Value(this, () => (string?)null);
    public IState<string?> UsernameError => State.Value(this, () => (string?)null);
    public IState<string?> PasswordError => State.Value(this, () => (string?)null);
    public IState<string?> ConfirmPasswordError => State.Value(this, () => (string?)null);
    public IState<string?> FormError => State.Value(this, () => (string?)null);
    public IState<bool> IsBusy => State.Value(this, () => false);

    public async ValueTask CreateAdminAsync(CancellationToken ct = default)
    {
        if (await IsBusy.Value(ct)) return;

        var displayName = (await DisplayName.Value(ct)) ?? string.Empty;
        var username = (await Username.Value(ct)) ?? string.Empty;
        var password = (await Password.Value(ct)) ?? string.Empty;
        var confirm = (await ConfirmPassword.Value(ct)) ?? string.Empty;

        var displayError = string.IsNullOrWhiteSpace(displayName)
            ? "Vui lòng nhập tên hiển thị."
            : null;
        var userError = AccessPolicy.CleanUsername(username).Length < 3
            ? "Tên đăng nhập phải có ít nhất 3 ký tự."
            : null;
        var passError = string.IsNullOrWhiteSpace(password)
            ? "Vui lòng nhập mật khẩu."
            : null;
        var confirmError = !string.Equals(password, confirm, StringComparison.Ordinal)
            ? "Mật khẩu nhập lại không khớp."
            : null;

        await DisplayNameError.SetAsync(displayError, ct);
        await UsernameError.SetAsync(userError, ct);
        await PasswordError.SetAsync(passError, ct);
        await ConfirmPasswordError.SetAsync(confirmError, ct);
        await FormError.SetAsync(null, ct);

        if (displayError is not null || userError is not null || passError is not null || confirmError is not null)
        {
            return;
        }

        await IsBusy.SetAsync(true, ct);
        try
        {
            var result = await _auth.SetupAdministratorAsync(displayName, username, password);
            await Password.SetAsync(string.Empty, ct);
            await ConfirmPassword.SetAsync(string.Empty, ct);

            if (!result.Success)
            {
                await FormError.SetAsync(result.Error ?? "Không thể khởi tạo quản trị viên.", ct);
                return;
            }

            await _onboarding.BeginFirstRunAsync(ct);
            await _navigation.ResolveAndNavigateAsync();
        }
        finally
        {
            await IsBusy.SetAsync(false, ct);
        }
    }
}

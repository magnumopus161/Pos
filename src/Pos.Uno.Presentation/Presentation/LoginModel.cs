using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

[ReactiveBindable]
public sealed partial class LoginModel
{
    private readonly IPosSession _auth;
    private readonly IDataOnboardingService? _onboarding;
    private readonly NavigationCoordinator _navigation;
    private readonly IUnoLanClientEnrollment? _lanEnrollment;
    private readonly PosAppRole _role;

    public LoginModel(
        IPosSession auth,
        NavigationCoordinator navigation,
        IDataOnboardingService? onboarding = null,
        IUnoLanClientEnrollment? lanEnrollment = null,
        IPosAppRuntime? runtime = null)
    {
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _onboarding = onboarding;
        _lanEnrollment = lanEnrollment;
        _role = runtime?.Role ?? PosAppRole.Local;
    }

    // Only a LAN Client terminal that has not been enrolled yet needs the pairing entry on the login page.
    public IState<bool> ShowConnectServer => State.Value(this, () => false);
    public IState<string> ConnectServerHint => State.Value(this, () => string.Empty);

    public async ValueTask RefreshEnrollmentAsync(CancellationToken ct = default)
    {
        if (_role != PosAppRole.LanClient || _lanEnrollment is null)
        {
            await ShowConnectServer.UpdateAsync(_ => false, ct);
            await ConnectServerHint.UpdateAsync(_ => string.Empty, ct);
            return;
        }

        var configured = await _lanEnrollment.IsConfiguredAsync(ct);
        await ShowConnectServer.UpdateAsync(_ => !configured, ct);
        await ConnectServerHint.UpdateAsync(
            _ => configured
                ? string.Empty
                : "Thiết bị chưa ghép máy chủ LAN. Máy thu ngân phụ cần ghép nối trước khi đăng nhập.",
            ct);
    }

    public async ValueTask OpenConnectServerAsync(CancellationToken ct = default)
    {
        await _navigation.ResolveAndNavigateAsync("/connect-server");
    }

    public IState<string> Username => State.Value(this, () => string.Empty);
    public IState<string> Password => State.Value(this, () => string.Empty);
    public IState<string?> UsernameError => State.Value(this, () => (string?)null);
    public IState<string?> PasswordError => State.Value(this, () => (string?)null);
    public IState<string?> FormError => State.Value(this, () => (string?)null);
    public IState<bool> IsBusy => State.Value(this, () => false);

    public async ValueTask SignInAsync(CancellationToken ct = default)
    {
        if (await IsBusy.Value(ct)) return;

        var username = (await Username.Value(ct)) ?? string.Empty;
        var password = (await Password.Value(ct)) ?? string.Empty;

        var usernameError = string.IsNullOrWhiteSpace(username)
            ? "Vui lòng nhập tên đăng nhập."
            : AccessPolicy.CleanUsername(username).Length < 3
                ? "Tên đăng nhập phải có ít nhất 3 ký tự."
                : null;
        var passwordError = string.IsNullOrWhiteSpace(password)
            ? "Vui lòng nhập mật khẩu."
            : null;

        await UsernameError.SetAsync(usernameError, ct);
        await PasswordError.SetAsync(passwordError, ct);
        await FormError.SetAsync(null, ct);

        if (usernameError is not null || passwordError is not null)
        {
            return;
        }

        await IsBusy.SetAsync(true, ct);
        try
        {
            var result = await _auth.LoginAsync(username, password);
            await Password.SetAsync(string.Empty, ct);

            if (!result.Success)
            {
                await FormError.SetAsync(result.Error ?? AuthSession.GenericLoginFailure, ct);
                return;
            }

            if (_onboarding is not null && _auth.HasPermission(PosPermission.DataImportManage))
            {
                try
                {
                    if (await _onboarding.FirstRunPendingAsync(ct))
                    {
                        _auth.RememberRequestedPath("/");
                    }
                }
                catch
                {
                    // First-run probe must never block sign-in.
                }
            }

            await _navigation.ResolveAndNavigateAsync();
        }
        finally
        {
            await IsBusy.SetAsync(false, ct);
        }
    }
}

namespace Pos.App.Tests;

public sealed class LanServerStartupStateTests
{
    private sealed class FakeHost : ILanServerBootstrap
    {
        public bool IsRunning { get; set; } = true;
        public string? Endpoint => "https://192.168.1.5:8443";
        public string? CertificateSha256 => new string('A', 64);
        public bool IdentityRequiresRotation { get; set; }
        public int Starts { get; private set; }
        public int Rotations { get; private set; }
        public Exception? StartFailure { get; set; }
        public Func<Task>? BeforeStart { get; set; }

        public async Task StartAsync(CancellationToken cancellationToken = default)
        {
            Starts++;
            if (BeforeStart is not null) await BeforeStart();
            if (StartFailure is not null) throw StartFailure;
            IsRunning = true;
        }

        public Task RotateIdentityAsync(CancellationToken cancellationToken = default)
        {
            Rotations++;
            IdentityRequiresRotation = false;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Concurrent_start_calls_share_one_attempt()
    {
        var calls = 0;
        var host = new FakeHost { BeforeStart = () => { Interlocked.Increment(ref calls); return Task.CompletedTask; } };
        var state = new LanServerStartupState(() => host, () => Task.FromResult(true));
        var attempts = Enumerable.Range(0, 12).Select(_ => state.StartAsync()).ToArray();
        await Task.WhenAll(attempts);
        Assert.All(attempts, attempt => Assert.Same(attempts[0], attempt));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Endpoint_is_hidden_until_listener_is_ready()
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var host = new FakeHost { IsRunning = false, BeforeStart = () => ready.Task };
        var state = new LanServerStartupState(() => host, () => Task.FromResult(true));
        var attempt = state.StartAsync();
        Assert.False(state.IsRunning);
        Assert.Null(state.Endpoint);
        Assert.Null(state.CertificateSha256);
        ready.SetResult();
        await attempt;
        Assert.True(state.IsRunning);
        Assert.NotNull(state.Endpoint);
        Assert.NotNull(state.CertificateSha256);
        Assert.Null(state.StartupError);
        Assert.False(state.RotationOffered);
    }

    [Fact]
    public async Task Failed_network_or_key_initialization_does_not_throw_into_app_bootstrap()
    {
        var calls = 0;
        var state = new LanServerStartupState(() =>
        {
            Interlocked.Increment(ref calls);
            throw new InvalidOperationException("private-key-file-secret");
        });
        await state.StartAsync();
        await state.StartAsync();
        Assert.Equal(1, calls);
        Assert.False(state.IsRunning);
        Assert.Null(state.Endpoint);
        Assert.Null(state.CertificateSha256);
        Assert.Contains("Không thể mở máy chủ LAN", state.StartupError);
        Assert.DoesNotContain("private-key-file-secret", state.StartupError);
        Assert.False(state.RotationOffered);
    }

    [Fact]
    public async Task Nonrunning_host_cannot_publish_a_pin()
    {
        var host = new FakeHost { IsRunning = false, StartFailure = new InvalidOperationException("not ready") };
        var state = new LanServerStartupState(() => host, () => Task.FromResult(true));
        await state.StartAsync();
        Assert.False(state.IsRunning);
        Assert.Null(state.CertificateSha256);
        Assert.NotNull(state.StartupError);
    }

    [Fact]
    public async Task Lost_listener_hides_previously_published_values()
    {
        var host = new FakeHost();
        var state = new LanServerStartupState(() => host, () => Task.FromResult(true));
        await state.StartAsync();
        host.IsRunning = false;
        Assert.False(state.IsRunning);
        Assert.Null(state.Endpoint);
        Assert.Null(state.CertificateSha256);
    }

    [Fact]
    public async Task Address_mismatch_offers_rotation_instead_of_only_failing()
    {
        var host = new FakeHost { IsRunning = false, IdentityRequiresRotation = true, StartFailure = new InvalidOperationException("certificate address mismatch") };
        var state = new LanServerStartupState(() => host, () => Task.FromResult(true));
        await state.StartAsync();

        Assert.False(state.IsRunning);
        Assert.True(state.RotationOffered);
        Assert.Contains("đã thay đổi", state.StartupError);
    }

    [Fact]
    public async Task Explicit_rotation_regenerates_identity_then_starts_and_clears_the_offer()
    {
        var host = new FakeHost { IsRunning = false, IdentityRequiresRotation = true, StartFailure = new InvalidOperationException("mismatch") };
        var state = new LanServerStartupState(() => host, () => Task.FromResult(true));
        await state.StartAsync();
        host.StartFailure = null;

        await state.RotateIdentityAsync();

        Assert.Equal(1, host.Rotations);
        Assert.True(state.IsRunning);
        Assert.False(state.RotationOffered);
        Assert.Null(state.StartupError);
        Assert.NotNull(state.CertificateSha256);
    }

    [Fact]
    public async Task Rotation_clears_the_address_offer_because_the_new_identity_already_matches()
    {
        var host = new FakeHost { IsRunning = false, IdentityRequiresRotation = true, StartFailure = new InvalidOperationException("mismatch") };
        var state = new LanServerStartupState(() => host, () => Task.FromResult(true));
        await state.StartAsync();

        // A failure AFTER rotation is no longer an address problem, so it must not keep offering rotation
        // and must not invite the operator to delete a now-valid identity.
        await state.RotateIdentityAsync();

        Assert.Equal(1, host.Rotations);
        Assert.False(state.IsRunning);
        Assert.False(state.RotationOffered);
        Assert.Contains("Không thể mở máy chủ LAN", state.StartupError);
    }

    [Fact]
    public async Task Missing_authorization_fails_closed_without_touching_identity()
    {
        var host = new FakeHost { IsRunning = false, IdentityRequiresRotation = true, StartFailure = new InvalidOperationException("mismatch") };
        var state = new LanServerStartupState(() => host);
        await state.StartAsync();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => state.RotateIdentityAsync());
        Assert.Equal(0, host.Rotations);
        Assert.True(state.RotationOffered);
    }

    [Fact]
    public async Task Revoked_permission_is_checked_at_execution_and_preserves_identity()
    {
        var host = new FakeHost { IsRunning = false, IdentityRequiresRotation = true, StartFailure = new InvalidOperationException("mismatch") };
        var state = new LanServerStartupState(() => host, () => Task.FromResult(false));
        await state.StartAsync();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => state.RotateIdentityAsync());
        Assert.Equal(0, host.Rotations);
        Assert.True(state.RotationOffered);
    }

    [Fact]
    public async Task Rotation_before_startup_does_not_construct_or_touch_a_host()
    {
        var resolves = 0;
        var state = new LanServerStartupState(() => { resolves++; return new FakeHost(); }, () => Task.FromResult(true));
        await Assert.ThrowsAsync<InvalidOperationException>(() => state.RotateIdentityAsync());
        Assert.Equal(0, resolves);
    }

    [Fact]
    public async Task Rotation_of_a_live_listener_is_rejected_without_hiding_its_endpoint()
    {
        var host = new FakeHost();
        var state = new LanServerStartupState(() => host, () => Task.FromResult(true));
        await state.StartAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => state.RotateIdentityAsync());
        Assert.Equal(0, host.Rotations);
        Assert.True(state.IsRunning);
        Assert.NotNull(state.Endpoint);
    }

    [Fact]
    public async Task Simultaneous_confirmations_share_one_authorized_rotation()
    {
        var authorization = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var host = new FakeHost { IsRunning = false, IdentityRequiresRotation = true, StartFailure = new InvalidOperationException("mismatch") };
        var state = new LanServerStartupState(() => host, () => authorization.Task);
        await state.StartAsync();
        host.StartFailure = null;
        var first = state.RotateIdentityAsync();
        var second = state.RotateIdentityAsync();
        Assert.Same(first, second);
        authorization.SetResult(true);
        await Task.WhenAll(first, second);
        Assert.Equal(1, host.Rotations);
        await Assert.ThrowsAsync<InvalidOperationException>(() => state.RotateIdentityAsync());
        Assert.True(state.IsRunning);
    }

    [Fact]
    public async Task Rotation_never_runs_without_an_explicit_operator_request()
    {
        var host = new FakeHost { IsRunning = false, IdentityRequiresRotation = true, StartFailure = new InvalidOperationException("mismatch") };
        var state = new LanServerStartupState(() => host, () => Task.FromResult(true));
        await state.StartAsync();
        await state.StartAsync();

        Assert.Equal(0, host.Rotations);
    }
}

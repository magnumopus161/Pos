using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Pos.App.Components;

namespace Pos.App.Tests;

public sealed class LanServerConnectionCardTests : BunitContext
{
    private const string Pin = "A1B2C3D4E5F60718293A4B5C6D7E8F90A1B2C3D4E5F60718293A4B5C6D7E8F90";

    private sealed class FakeInfo(bool running, string? endpoint, string? pin, string? error = null) : ILanServerInfo
    {
        public bool IsRunning => running;
        public string? Endpoint => endpoint;
        public string? CertificateSha256 => pin;
        public string? StartupError => error;
    }

    [Fact]
    public void Local_and_client_builds_render_nothing()
    {
        var cut = Render<LanServerConnectionCard>();

        Assert.Empty(cut.Markup.Trim());
    }

    [Fact]
    public void Running_server_shows_endpoint_and_public_pin_for_client_enrolment()
    {
        Services.AddSingleton<ILanServerInfo>(new FakeInfo(true, "https://192.168.1.20:8443", Pin));
        var cut = Render<LanServerConnectionCard>();

        Assert.Equal("https://192.168.1.20:8443", cut.Find("#lan-server-endpoint").GetAttribute("value"));
        Assert.Equal(Pin, cut.Find("#lan-server-pin").GetAttribute("value"));
        Assert.NotNull(cut.Find("#lan-server-endpoint").GetAttribute("readonly"));
        Assert.NotNull(cut.Find("#lan-server-pin").GetAttribute("readonly"));
        Assert.Contains("Đang chạy", cut.Markup);
        // The pin is a public fingerprint; the card never needs or exposes any private material.
        Assert.DoesNotContain("PRIVATE", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Stopped_server_explains_the_failure_and_hides_stale_values()
    {
        Services.AddSingleton<ILanServerInfo>(new FakeInfo(false, null, null));
        var cut = Render<LanServerConnectionCard>();

        Assert.Contains("Máy chủ LAN chưa chạy", cut.Markup);
        Assert.Empty(cut.FindAll("#lan-server-endpoint"));
        Assert.Empty(cut.FindAll("#lan-server-pin"));
    }

    [Fact]
    public void Startup_failure_message_is_shown_instead_of_the_generic_hint()
    {
        Services.AddSingleton<ILanServerInfo>(new FakeInfo(false, null, null, "Không thể mở máy chủ LAN. Kiểm tra Wi-Fi/LAN."));
        var cut = Render<LanServerConnectionCard>();

        Assert.Contains("Không thể mở máy chủ LAN", cut.Find("#lan-server-not-running").TextContent);
        Assert.DoesNotContain("Máy chủ LAN chưa chạy", cut.Markup);
    }

    [Fact]
    public void Copy_buttons_have_accessible_names_and_report_clipboard_denial()
    {
        Services.AddSingleton<ILanServerInfo>(new FakeInfo(true, "https://10.0.0.5:8443", Pin));
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupVoid("navigator.clipboard.writeText", _ => true).SetException(new Microsoft.JSInterop.JSException("denied"));
        var cut = Render<LanServerConnectionCard>();

        Assert.NotNull(cut.Find("button[aria-label='Sao chép địa chỉ máy chủ']"));
        cut.Find("button[aria-label='Sao chép mã chứng chỉ']").Click();

        cut.WaitForAssertion(() => Assert.Contains("Không thể sao chép tự động", cut.Markup));
    }
}

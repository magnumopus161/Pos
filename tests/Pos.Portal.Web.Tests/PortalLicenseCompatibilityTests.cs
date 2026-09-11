using System.Security.Cryptography;
using System.Text.Json;
using Pos.Core;
using Pos.Portal.Web;

namespace Pos.Portal.Web.Tests;

/// <summary>
/// The website owns a copy of the licence payload because it must not reference the POS domain projects.
/// These tests are the guard: a licence issued here is handed to the real desktop verifier
/// (<see cref="SignedEnvelopeVerifier"/>) and the real policy (<see cref="LicensePolicy"/>), so the two
/// definitions can never drift apart in property names, serialization or signature algorithm.
/// </summary>
public sealed class PortalLicenseCompatibilityTests
{
    [Fact]
    public async Task Licence_issued_for_a_paid_order_is_accepted_by_the_desktop_verifier()
    {
        using var host = new PortalTestHost();
        var order = await host.CreatePaidOrderAsync("pro-fnb");
        var plan = PortalPlanCatalog.Find("pro-fnb")!;

        var file = host.Signer.IssueLicenseFile(order, order.PaidAtUtc!.Value);

        // Exactly how SupportDiagnostics.razor reads the file the buyer imports.
        var envelope = JsonSerializer.Deserialize<SignedEnvelope>(file);
        Assert.NotNull(envelope);
        Assert.Equal("ECDSA-P256-SHA256", envelope!.Algorithm);

        var entitlement = SignedEnvelopeVerifier.Verify<LicenseEntitlement>(envelope, host.PublicKeyPem);
        Assert.Equal($"lic-{order.Reference}", entitlement.LicenseId);
        Assert.Equal(plan.Code, entitlement.Edition);
        Assert.Equal(plan.IncludedModules, entitlement.Modules);
        Assert.Equal(plan.IncludedStores, entitlement.StoreLimit);
        Assert.Equal(plan.IncludedDevices, entitlement.DeviceLimit);
        Assert.Equal(order.OrganizationName, entitlement.OrganizationName);
        Assert.True(entitlement.Perpetual);
        Assert.Equal(order.PaidAtUtc!.Value.AddYears(1), entitlement.SupportUntil);
        Assert.True(entitlement.ExpiresAt > entitlement.IssuedAt);
        Assert.True(entitlement.OfflineGraceDays >= 0);
    }

    [Fact]
    public async Task Issued_licence_evaluates_as_active_and_keeps_selling()
    {
        using var host = new PortalTestHost();
        var order = await host.CreatePaidOrderAsync("lite");
        var file = host.Signer.IssueLicenseFile(order, DateTimeOffset.UtcNow);

        var entitlement = SignedEnvelopeVerifier.Verify<LicenseEntitlement>(
            JsonSerializer.Deserialize<SignedEnvelope>(file)!, host.PublicKeyPem);

        // Two years later: the one-time purchase must still start a sale, with support/update expired.
        var now = DateTimeOffset.UtcNow.AddYears(2);
        var status = LicensePolicy.Evaluate(entitlement, DateTimeOffset.UtcNow, null, now, now);

        Assert.Equal(LicenseState.Active, status.State);
        Assert.True(status.CanStartSale);
        Assert.True(status.Perpetual);
        Assert.Contains("vẫn sử dụng được", status.Message);
    }

    [Fact]
    public void Entitlement_payload_names_match_the_desktop_record()
    {
        var desktop = typeof(LicenseEntitlement).GetProperties().Select(property => property.Name).OrderBy(name => name);
        var portal = typeof(PortalLicenseEntitlement).GetProperties().Select(property => property.Name).OrderBy(name => name);

        // A renamed or added field would silently produce licences the app cannot read.
        Assert.Equal(desktop, portal);
    }

    [Fact]
    public async Task Tampered_payload_and_foreign_key_are_both_rejected()
    {
        using var host = new PortalTestHost();
        var order = await host.CreatePaidOrderAsync("mini");
        var envelope = host.Signer.Sign(host.Signer.BuildEntitlement(order, PortalPlanCatalog.Find("mini")!, DateTimeOffset.UtcNow));

        var payload = Convert.FromBase64String(envelope.Payload);
        payload[^2] ^= 0x01;
        var tampered = envelope with { Payload = Convert.ToBase64String(payload) };
        Assert.Throws<InvalidDataException>(() =>
            SignedEnvelopeVerifier.Verify<LicenseEntitlement>(ToEnvelope(tampered), host.PublicKeyPem));

        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Throws<InvalidDataException>(() =>
            SignedEnvelopeVerifier.Verify<LicenseEntitlement>(ToEnvelope(envelope), otherKey.ExportSubjectPublicKeyInfoPem()));
    }

    [Fact]
    public void Signer_refuses_a_non_p256_key_and_a_mismatched_public_key()
    {
        using var rsaHost = new PortalTestHost();
        var mismatched = rsaHost.Options with { LicensePublicKeyPem = "" };
        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var wrongPair = rsaHost.Options with { LicensePublicKeyPem = otherKey.ExportSubjectPublicKeyInfoPem() };

        Assert.False(new PortalLicenseSigner(wrongPair).VerifyKeyPair());

        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var notP256 = mismatched with { LicensePrivateKeyPem = p384.ExportECPrivateKeyPem(), LicensePublicKeyPem = "" };
        var signer = new PortalLicenseSigner(notP256);
        var exception = Assert.Throws<InvalidOperationException>(() => signer.Sign(
            new PortalLicenseEntitlement("lic-x", "mini", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1))));
        Assert.Contains("P-256", exception.Message);
    }

    static SignedEnvelope ToEnvelope(PortalSignedEnvelope envelope) =>
        JsonSerializer.Deserialize<SignedEnvelope>(JsonSerializer.Serialize(envelope))!;
}

using System.Text.Json;
using Org.BouncyCastle.Crypto.Agreement.Srp;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class LanPairingTests
{
    private const string Endpoint = "https://192.168.1.5:8443";
    private static readonly string Pin = new('A', 64);
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 10, 3, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private static LanPairingEvidenceRequest Evidence(LanPairingServer server, LanPairingClient client)
        => Assert.IsType<LanPairingEvidenceRequest>(client.ComputeEvidence(Assert.IsType<LanPairingBeginReply>(server.Begin(client.BeginRequest))));

    [Fact]
    public void Correct_otp_mutual_proof_accepts_pin_only_after_M2_and_consumes_entire_generation()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint + "/", Pin);
        using var client = new LanPairingClient(issued.Hint, issued.Otp6);
        Assert.Null(client.VerifyServerEvidence(new(Guid.NewGuid(), new string('0', 64))));
        var evidence = Evidence(server, client);
        var proof = Assert.IsType<LanPairingEvidenceReply>(server.VerifyEvidenceMessage(evidence));
        Assert.Equal(new LanPairingEnrollment(Endpoint, Pin), client.VerifyServerEvidence(proof));
        Assert.Null(client.VerifyServerEvidence(proof));
        Assert.Null(server.GetHint());
        Assert.Null(server.Begin(client.BeginRequest));
        Assert.Null(server.VerifyEvidenceMessage(evidence));
        Assert.Null(server.ConsumeQr(issued.ToQrPayload()));
    }

    [Fact]
    public void Wrong_otp_fails_and_challenge_cannot_be_retried_with_correct_proof()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        var wrong = issued.Otp6 == "000000" ? "000001" : "000000";
        using var client = new LanPairingClient(issued.Hint, wrong);
        var evidence = Evidence(server, client);
        Assert.Null(server.VerifyEvidenceMessage(evidence));
        Assert.Null(server.VerifyEvidenceMessage(evidence));
        using var correct = new LanPairingClient(issued.Hint, issued.Otp6);
        Assert.NotNull(server.VerifyEvidenceMessage(Evidence(server, correct)));
    }

    [Fact]
    public void Malformed_evidence_consumes_challenge_before_parsing()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        using var client = new LanPairingClient(issued.Hint, issued.Otp6);
        var evidence = Evidence(server, client);
        Assert.Null(server.VerifyEvidenceMessage(evidence with { ClientEvidenceM1Hex = new string('F', 100_000) }));
        Assert.Null(server.VerifyEvidenceMessage(evidence));
    }

    [Fact]
    public void Tampered_server_evidence_is_never_accepted_and_client_is_single_attempt()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        using var client = new LanPairingClient(issued.Hint, issued.Otp6);
        var proof = Assert.IsType<LanPairingEvidenceReply>(server.VerifyEvidenceMessage(Evidence(server, client)));
        Assert.Null(client.VerifyServerEvidence(proof with { ServerEvidenceM2Hex = new string('0', 64) }));
        Assert.Null(client.VerifyServerEvidence(proof));
    }

    [Fact]
    public void Evidence_challenge_id_must_match_on_client()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        using var client = new LanPairingClient(issued.Hint, issued.Otp6);
        var proof = Assert.IsType<LanPairingEvidenceReply>(server.VerifyEvidenceMessage(Evidence(server, client)));
        Assert.Null(client.VerifyServerEvidence(proof with { ChallengeId = Guid.NewGuid() }));
    }

    [Theory]
    [InlineData("pin")]
    [InlineData("endpoint")]
    [InlineData("generation")]
    public void SRP_identity_cryptographically_binds_generation_endpoint_and_certificate(string changed)
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        var tampered = changed switch
        {
            "pin" => issued.Hint with { CertificateSha256 = new string('B', 64) },
            "endpoint" => issued.Hint with { Endpoint = "https://192.168.1.6:8443" },
            _ => issued.Hint with { GenerationId = Guid.NewGuid() }
        };
        using var client = new LanPairingClient(tampered, issued.Otp6);
        // A is password/identity independent; emulate MITM changing the public hint consistently.
        var begin = Assert.IsType<LanPairingBeginReply>(server.Begin(client.BeginRequest with { GenerationId = issued.GenerationId }));
        var evidence = Assert.IsType<LanPairingEvidenceRequest>(client.ComputeEvidence(begin with { Hint = tampered }));
        Assert.Null(server.VerifyEvidenceMessage(evidence with { GenerationId = issued.GenerationId }));
    }

    [Fact]
    public void Changed_pin_in_begin_reply_is_rejected_before_proof()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        using var client = new LanPairingClient(issued.Hint, issued.Otp6);
        var begin = Assert.IsType<LanPairingBeginReply>(server.Begin(client.BeginRequest));
        Assert.Null(client.ComputeEvidence(begin with { Hint = begin.Hint with { CertificateSha256 = new string('B', 64) } }));
        Assert.Null(client.ComputeEvidence(begin));
    }

    [Fact]
    public void Expiry_at_exact_two_minute_boundary_invalidates_pending_otp_and_qr()
    {
        var clock = new Clock();
        using var server = new LanPairingServer(clock);
        var issued = server.Issue(Endpoint, Pin);
        Assert.Equal(clock.Now + TimeSpan.FromMinutes(2), issued.ExpiresAt);
        using var client = new LanPairingClient(issued.Hint, issued.Otp6, clock);
        var evidence = Evidence(server, client);
        clock.Now += TimeSpan.FromMinutes(2);
        Assert.Null(server.VerifyEvidenceMessage(evidence));
        Assert.Null(server.ConsumeQr(issued.ToQrPayload()));
        Assert.Null(server.Begin(client.BeginRequest));
        Assert.Null(server.GetHint());
    }

    [Fact]
    public void Client_also_refuses_proof_after_expiry()
    {
        var clock = new Clock();
        using var server = new LanPairingServer(clock);
        var issued = server.Issue(Endpoint, Pin);
        using var client = new LanPairingClient(issued.Hint, issued.Otp6, clock);
        var proof = server.VerifyEvidenceMessage(Evidence(server, client));
        clock.Now = issued.ExpiresAt;
        Assert.Null(client.VerifyServerEvidence(proof));
    }

    [Fact]
    public void Supersession_and_cancel_invalidate_all_previous_credentials()
    {
        using var server = new LanPairingServer();
        var first = server.Issue(Endpoint, Pin);
        using var oldClient = new LanPairingClient(first.Hint, first.Otp6);
        var evidence = Evidence(server, oldClient);
        var next = server.Issue(Endpoint, Pin);
        Assert.NotEqual(first.GenerationId, next.GenerationId);
        Assert.Null(server.VerifyEvidenceMessage(evidence));
        Assert.Null(server.Begin(oldClient.BeginRequest));
        Assert.Null(server.ConsumeQr(first.ToQrPayload()));
        Assert.Equal(next.Hint, server.GetHint());
        server.Cancel();
        Assert.Null(server.GetHint());
        Assert.Null(server.ConsumeQr(next.ToQrPayload()));
    }

    [Fact]
    public async Task Concurrent_correct_proofs_have_exactly_one_winner()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        var clients = Enumerable.Range(0, 5).Select(_ => new LanPairingClient(issued.Hint, issued.Otp6)).ToArray();
        try
        {
            var proofs = clients.Select(client => Evidence(server, client)).ToArray();
            var results = await Task.WhenAll(proofs.Select(proof => Task.Run(() => server.VerifyEvidenceMessage(proof))));
            Assert.Single(results.Where(result => result is not null));
            Assert.Null(server.GetHint());
        }
        finally { foreach (var client in clients) client.Dispose(); }
    }

    [Fact]
    public void Global_begin_budget_prevents_more_than_five_offline_guess_candidates_even_after_consumption()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        for (var i = 0; i < 5; i++)
        {
            using var client = new LanPairingClient(issued.Hint, issued.Otp6);
            var evidence = Evidence(server, client);
            Assert.Null(server.VerifyEvidenceMessage(evidence with { ClientEvidenceM1Hex = new string('0', 64) }));
        }
        using var sixth = new LanPairingClient(issued.Hint, issued.Otp6);
        Assert.Null(server.Begin(sixth.BeginRequest));
    }

    [Fact]
    public void Pending_challenges_are_globally_bounded_at_five()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        for (var i = 0; i < 5; i++)
        {
            using var client = new LanPairingClient(issued.Hint, issued.Otp6);
            Assert.NotNull(server.Begin(client.BeginRequest));
        }
        using var sixth = new LanPairingClient(issued.Hint, issued.Otp6);
        Assert.Null(server.Begin(sixth.BeginRequest));
    }

    [Fact]
    public void Zero_and_N_public_A_are_rejected_by_BC_and_invalid_input_spends_begin_budget()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        var n = Convert.ToHexString(Srp6StandardGroups.rfc5054_3072.N.ToByteArrayUnsigned()).PadLeft(768, '0');
        foreach (var invalid in new[] { new string('0', 768), n, "GG", new string('F', 769), "" })
            Assert.Null(server.Begin(new(issued.GenerationId, invalid)));
        using var valid = new LanPairingClient(issued.Hint, issued.Otp6);
        Assert.Null(server.Begin(valid.BeginRequest));
    }

    [Fact]
    public void Invalid_B_and_salt_fail_closed_without_restarting_client()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        using var client = new LanPairingClient(issued.Hint, issued.Otp6);
        var begin = Assert.IsType<LanPairingBeginReply>(server.Begin(client.BeginRequest));
        Assert.Null(client.ComputeEvidence(begin with { ServerPublicBHex = new string('0', 768) }));
        Assert.Null(client.ComputeEvidence(begin));
        using var second = new LanPairingClient(issued.Hint, issued.Otp6);
        var reply = Assert.IsType<LanPairingBeginReply>(server.Begin(second.BeginRequest));
        Assert.Null(second.ComputeEvidence(reply with { SaltHex = new string('F', 100_000) }));
    }

    [Fact]
    public void QR_is_high_entropy_single_use_and_invalidates_pending_otp()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        Assert.Equal(64, issued.QrTokenHex.Length); // 256 random bits, not a hash of OTP.
        using var client = new LanPairingClient(issued.Hint, issued.Otp6);
        var evidence = Evidence(server, client);
        Assert.Equal(new LanPairingEnrollment(Endpoint, Pin), server.ConsumeQr(issued.ToQrPayload()));
        Assert.Null(server.ConsumeQr(issued.ToQrPayload()));
        Assert.Null(server.VerifyEvidenceMessage(evidence));
    }

    [Fact]
    public void QR_wrong_token_and_pin_fail_and_share_the_five_attempt_cap_with_SRP()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        using var client = new LanPairingClient(issued.Hint, issued.Otp6);
        var evidence = Evidence(server, client);
        Assert.Null(server.ConsumeQr(issued.ToQrPayload() with { CertificateSha256 = new string('B', 64) }));
        for (var i = 0; i < 4; i++)
            Assert.Null(server.ConsumeQr(issued.ToQrPayload() with { QrTokenHex = new string('0', 64) }));
        Assert.Null(server.VerifyEvidenceMessage(evidence));
        Assert.Null(server.ConsumeQr(issued.ToQrPayload()));
    }

    [Fact]
    public async Task QR_and_OTP_compete_for_same_single_use_generation()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        using var client = new LanPairingClient(issued.Hint, issued.Otp6);
        var evidence = Evidence(server, client);
        var otp = Task.Run(() => server.VerifyEvidenceMessage(evidence) is not null);
        var qr = Task.Run(() => server.ConsumeQr(issued.ToQrPayload()) is not null);
        var results = await Task.WhenAll(otp, qr);
        Assert.Single(results.Where(success => success));
    }

    [Fact]
    public void QR_parser_bounds_and_validates_every_field()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        var command = issued.ToQrPayload();
        Assert.True(LanPairingQrCommand.TryParseQrPayload(command.ToPayload(), out var parsed));
        Assert.Equal(command, parsed);
        foreach (var payload in new[] { "null", "{}", new string('a', 1025),
            command.ToPayload().Replace("\"GenerationId\":", "\"Unknown\":"),
            command.ToPayload().Replace("{", "{\"Endpoint\":\"https://evil.invalid\","),
            (command with { QrTokenHex = "a" }).ToPayload(),
            (command with { GenerationId = Guid.Empty }).ToPayload(),
            (command with { Endpoint = "http://192.168.1.5" }).ToPayload(),
            (command with { CertificateSha256 = new string('G', 64) }).ToPayload() })
            Assert.False(LanPairingQrCommand.TryParseQrPayload(payload, out _));
    }

    [Theory]
    [InlineData("http://192.168.1.5")]
    [InlineData("https://user:password@192.168.1.5")]
    [InlineData("https://192.168.1.5/api")]
    [InlineData("https://192.168.1.5/?token=secret")]
    [InlineData("https://192.168.1.5/#fragment")]
    public void Issue_rejects_non_origin_or_non_https_endpoint(string endpoint)
    {
        using var server = new LanPairingServer();
        Assert.Throws<ArgumentException>(() => server.Issue(endpoint, Pin));
    }

    [Fact]
    public void DTO_transport_has_no_otp_or_verifier_and_secret_ToString_is_redacted()
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        using var client = new LanPairingClient(issued.Hint, issued.Otp6);
        var begin = Assert.IsType<LanPairingBeginReply>(server.Begin(client.BeginRequest));
        foreach (var dto in new object[] { server.GetHint()!, client.BeginRequest, begin })
        {
            var json = JsonSerializer.Serialize(dto, dto.GetType());
            Assert.DoesNotContain("Otp6", json);
            Assert.DoesNotContain("QrToken", json);
            Assert.DoesNotContain("Verifier", json);
        }
        Assert.DoesNotContain(issued.Otp6, issued.ToString());
        Assert.DoesNotContain(issued.QrTokenHex, issued.ToQrPayload().ToString());
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("１２３４５６")]
    [InlineData("12345a")]
    public void Client_enforces_exact_ASCII_OTP6(string otp)
    {
        using var server = new LanPairingServer();
        var issued = server.Issue(Endpoint, Pin);
        Assert.Throws<ArgumentException>(() => new LanPairingClient(issued.Hint, otp));
    }
}

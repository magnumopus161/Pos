using System.Text.Json;
using Org.BouncyCastle.Crypto.Agreement.Srp;
using Pos.Core;

namespace Pos.Uno.Tests.Migrated;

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

    // ---- one-tap enrolment (a joining device raises the operator's prompt; nobody types a code) ----

    private static LanPairingServer Configured(TimeProvider? clock = null)
    {
        var server = new LanPairingServer(clock);
        server.Configure(Endpoint, Pin);
        return server;
    }

    [Fact]
    public void Join_prompts_by_default_and_is_refused_when_the_shop_switches_pairing_off()
    {
        using var server = Configured();
        Assert.True(server.PairingEnabled);
        var ticket = Assert.IsType<LanJoinTicket>(server.RequestJoin("Quầy 2"));
        Assert.Equal("Quầy 2", server.PendingJoin()!.DeviceName);
        Assert.Equal(LanJoinState.Pending, server.PendingJoin()!.State);
        // The shop-level switch is authoritative: turning it off drops the pending prompt entirely.
        server.PairingEnabled = false;
        Assert.Null(server.PendingJoin());
        Assert.False(server.ApproveJoin(ticket.RequestId));
        Assert.Null(server.TakeApproval(ticket.RequestId));

        var clock = new Clock();
        using var other = Configured(clock);
        clock.Now = clock.Now.AddSeconds(5);
        Assert.Null(server.RequestJoin("Quầy 3"));
        Assert.IsType<LanJoinTicket>(other.RequestJoin("Quầy 3"));
    }

    [Fact]
    public void Approved_join_hands_the_secret_once_and_completes_the_same_SRP_proof()
    {
        using var server = Configured();
        var ticket = Assert.IsType<LanJoinTicket>(server.RequestJoin("Quầy 2"));
        // Pending: nothing is handed over before the operator decides.
        Assert.Null(server.TakeApproval(ticket.RequestId));
        Assert.True(server.ApproveJoin(ticket.RequestId));
        Assert.Equal(LanJoinState.Approved, server.PendingJoin()!.State);
        var approval = Assert.IsType<LanJoinApproval>(server.TakeApproval(ticket.RequestId));
        Assert.Equal(ticket.RequestId, approval.RequestId);
        // Single hand-over: the server keeps no second copy of the secret.
        Assert.Null(server.TakeApproval(ticket.RequestId));
        var hint = Assert.IsType<LanPairingHint>(server.GetHint());
        using var client = new LanPairingClient(hint, approval.Otp6);
        var evidence = Evidence(server, client);
        var proof = Assert.IsType<LanPairingEvidenceReply>(server.VerifyEvidenceMessage(evidence));
        Assert.Equal(new LanPairingEnrollment(Endpoint, Pin), client.VerifyServerEvidence(proof));
        Assert.False(server.ApproveJoin(ticket.RequestId));
        Assert.Null(server.GetHint());
        Assert.Null(server.TakeApproval(ticket.RequestId));
    }

    [Fact]
    public void Approval_requires_the_matching_request_and_a_denied_request_never_yields_a_secret()
    {
        using var server = Configured();
        var ticket = Assert.IsType<LanJoinTicket>(server.RequestJoin("Quầy 2"));
        Assert.False(server.ApproveJoin(Guid.NewGuid()));
        Assert.True(server.DenyJoin(ticket.RequestId));
        Assert.False(server.ApproveJoin(ticket.RequestId));
        Assert.Null(server.TakeApproval(ticket.RequestId));
        Assert.Equal(LanJoinState.Denied, server.PendingJoin()!.State);
        Assert.Null(server.GetHint());
    }

    [Fact]
    public void Join_expires_on_its_own_clock_and_an_expired_request_cannot_be_approved()
    {
        var clock = new Clock();
        using var server = Configured(clock);
        var ticket = Assert.IsType<LanJoinTicket>(server.RequestJoin("Quầy 2"));
        clock.Now = clock.Now.AddMinutes(2);
        Assert.Null(server.PendingJoin());
        Assert.False(server.ApproveJoin(ticket.RequestId));
        Assert.Null(server.TakeApproval(ticket.RequestId));
    }

    [Fact]
    public void Prompt_cannot_be_spammed_by_a_repeating_device()
    {
        var clock = new Clock();
        using var server = Configured(clock);
        var accepted = 0;
        // Four seconds apart is above the debounce, so only the per-minute ceiling can stop these.
        for (var attempt = 0; attempt < 15; attempt++)
        {
            clock.Now = clock.Now.AddSeconds(4);
            if (server.RequestJoin("Máy lạ") is not null) accepted++;
        }
        Assert.Equal(LanPairingServer.MaximumJoinRequestsPerMinute, accepted);
        // Once the oldest request leaves the rolling minute the shop may be prompted again.
        clock.Now = clock.Now.AddSeconds(4);
        Assert.NotNull(server.RequestJoin("Máy lạ"));

        var clock2 = new Clock();
        using var tight = Configured(clock2);
        Assert.NotNull(tight.RequestJoin("Máy lạ"));
        clock2.Now = clock2.Now.AddSeconds(1);
        Assert.Null(tight.RequestJoin("Máy lạ"));
    }

    [Fact]
    public void Joining_validates_the_device_name_and_the_newest_request_wins()
    {
        var clock = new Clock();
        using var server = Configured(clock);
        Assert.Null(server.RequestJoin("   "));
        Assert.Null(server.RequestJoin(new string('x', LanPairingServer.MaximumDeviceNameLength + 1)));
        Assert.Null(server.RequestJoin("bad\u0001name"));
        Assert.Null(server.RequestJoin(null));
        var first = Assert.IsType<LanJoinTicket>(server.RequestJoin("Quầy 2"));
        // The newest request replaces the stalled one so a single device cannot hold the prompt.
        clock.Now = clock.Now.AddSeconds(5);
        var second = Assert.IsType<LanJoinTicket>(server.RequestJoin("  Máy thu ngân 3  "));
        Assert.NotEqual(first.RequestId, second.RequestId);
        Assert.Equal("Máy thu ngân 3", server.PendingJoin()!.DeviceName);
        Assert.False(server.ApproveJoin(first.RequestId));
        Assert.True(server.ApproveJoin(second.RequestId));
    }

    [Fact]
    public void Issuing_a_typed_code_clears_a_pending_prompt_and_a_join_needs_the_server_identity()
    {
        using var server = Configured();
        Assert.IsType<LanJoinTicket>(server.RequestJoin("Quầy 2"));
        server.Issue(Endpoint, Pin);
        Assert.Null(server.PendingJoin());

        // Without a configured identity there is nothing to approve against, so no prompt is ever accepted.
        using var unconfigured = new LanPairingServer();
        Assert.Null(unconfigured.RequestJoin("Quầy 2"));
    }

    [Fact]
    public void Approval_secret_is_never_serialised_and_disposal_clears_every_pending_credential()
    {
        var server = Configured();
        var ticket = Assert.IsType<LanJoinTicket>(server.RequestJoin("Quầy 2"));
        Assert.DoesNotContain("Otp", JsonSerializer.Serialize(ticket, typeof(LanJoinTicket)));
        Assert.DoesNotContain("Otp", JsonSerializer.Serialize(server.PendingJoin()!, typeof(LanJoinRequestView)));
        Assert.True(server.ApproveJoin(ticket.RequestId));
        var approval = Assert.IsType<LanJoinApproval>(server.TakeApproval(ticket.RequestId));
        // The hand-over DTO carries the secret by design; what must never leak is a log line or a string dump.
        Assert.DoesNotContain(approval.Otp6, approval.ToString());
        var approvalJson = JsonSerializer.Serialize(approval, typeof(LanJoinApproval));
        Assert.Contains(nameof(LanJoinApproval.Otp6), approvalJson);
        Assert.Equal(1, approvalJson.Split(nameof(LanJoinApproval.Otp6)).Length - 1);
        server.Dispose();
        Assert.Null(server.PendingJoin());
        Assert.Null(server.GetHint());
        Assert.Null(server.TakeApproval(ticket.RequestId));
    }
}
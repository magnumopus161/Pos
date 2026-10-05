using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using Pos.App;
using Pos.Core;
using Pos.Data;

namespace Pos.App.Tests;

public sealed class LanServerHostTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Payment_capabilities_match_mounted_store_and_never_advertise_provider_verification(int mode)
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-lan-capabilities-" + Guid.NewGuid().ToString("N"));
        var database = Path.Combine(root, "pos.db3");
        var registry = new LanSessionRegistry(new SqliteUserStore(database), new SqliteWorkSessionStore(database), new Pbkdf2PasswordHasher());
        var now = DateTimeOffset.UtcNow;
        ILanCashPaymentStore? store = mode switch { 1 => new CashOnlyCapabilityStore(), 2 => new SqliteOrderStore(database), _ => null };
        using var host = new LanServerHost(registry, new FixedLicenseSource(ActiveLicense(now)), root,
            ["--lan-listen=127.0.0.1"], cashPayments: store);
        var capabilities = (LanWorkspaceCapabilities)typeof(LanServerHost).GetMethod("Capabilities",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(host, null)!;
        Assert.Equal(mode != 2, capabilities.CashOnlyPayments);
        Assert.Equal(mode != 0, capabilities.Actions.Contains("payment.cash"));
        Assert.Equal(mode == 2, capabilities.Actions.Contains("payment.checkout"));
        Assert.Equal(mode == 2, capabilities.Flags.Contains("independent-edc-staff-confirmation"));
        Assert.Equal(mode == 0, capabilities.UnsupportedWorkflows.Contains("cash-payment"));
        Assert.Equal(mode != 2, capabilities.UnsupportedWorkflows.Contains("edc-payment"));
        Assert.Equal(mode != 2, capabilities.UnsupportedWorkflows.Contains("split-payment"));
        Assert.Contains("qr-payment", capabilities.UnsupportedWorkflows);
        Assert.Contains("provider-payment", capabilities.UnsupportedWorkflows);
        Assert.Contains("edc-terminal-control", capabilities.UnsupportedWorkflows);
        Assert.DoesNotContain("payment.qr", capabilities.Actions);
        Assert.DoesNotContain("provider-verified", capabilities.Flags);
    }

    private sealed class CashOnlyCapabilityStore : ILanCashPaymentStore
    {
        public Task<LanCashPaymentResult> PayCashAsync(LanCashPaymentCommand command, string actorId, string actorName, string shiftId) => throw new NotSupportedException();
        public Task<LanCashPaymentResult?> FindCashPaymentAsync(LanCashPaymentCommand command, string actorId, string shiftId) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Cross_platform_host_uses_stable_pinned_identity_and_revocable_server_session()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-lan-host-" + Guid.NewGuid().ToString("N"));
        var database = Path.Combine(root, "pos.db3");
        Directory.CreateDirectory(root);
        try
        {
            var users = new SqliteUserStore(database);
            var shifts = new SqliteWorkSessionStore(database);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            await shifts.SaveAsync(new WorkSession("shift", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            var port = FreePort();
            var arguments = new[] { "app", "--lan-listen=127.0.0.1", $"--lan-port={port}" };
            var status = new LicenseStatus(LicenseState.Active, now, now.AddDays(30), 30, "active",
                LicensedModules: [LicenseModules.Sales, LicenseModules.Tables]);
            var registry = new LanSessionRegistry(users, shifts, hasher);
            var tables = new SqliteDiningTableStore(database);
            await tables.SaveAreaAsync(new DiningArea("area", "Sảnh"));
            await tables.SaveTableAsync(new DiningTable("table", "area", "Bàn 1"));
            var products = new SqliteProductStore(database);
            await products.SaveAsync(new Product("tea", "Trà", 20_000m, "Trà"));
            var bills = new SqliteOpenBillStore(database);
            var tableCommands = new SqliteLanTableCommandStore(database);
            var tableReservations = new SqliteLanTableReservationStore(database);

            string firstPin;
            await using (var lifetime = new AsyncDisposeAdapter(new LanServerHost(registry,
                new FixedLicenseSource(status), root, arguments, tables, products, bills,
                new SqliteLanBillEventJournal(database), bills, bills, bills, new SqliteOrderStore(database), tableCommands,
                new SqliteLanWorkspaceStore(database), new SqliteLanWorkspaceStore(database), bills, tableReservations)))
            {
                await lifetime.Host.StartAsync();
                firstPin = Assert.IsType<string>(lifetime.Host.CertificateSha256);
                using var client = new LanPinnedClient(lifetime.Host.Origin, firstPin);
                Assert.True(await client.HealthAsync());
                Assert.True(await client.LoginAsync("admin", "password"));
                Assert.Equal("admin", (await client.SessionAsync())?.UserId);
                Assert.Equal(LicenseState.Active, (await client.LicenseAsync())?.State);
                var capabilities = (await client.WorkspaceSnapshotAsync())!.Capabilities;
                Assert.False(capabilities.CashOnlyPayments);
                Assert.Contains("payment.cash", capabilities.Actions);
                Assert.Contains("payment.checkout", capabilities.Actions);
                Assert.Contains("independent-edc-staff-confirmation", capabilities.Flags);
                Assert.DoesNotContain("edc-payment", capabilities.UnsupportedWorkflows);
                Assert.DoesNotContain("split-payment", capabilities.UnsupportedWorkflows);
                foreach (var unsupported in new[] { "qr-payment", "provider-payment", "edc-terminal-control", "refund", "deposit-payment", "receipt-printing", "cash-drawer" })
                    Assert.Contains(unsupported, capabilities.UnsupportedWorkflows);
                Assert.Single((await client.TablesAsync())!.Tables);
                Assert.Contains((await client.MenuAsync())!.Items, item => item.Id == "tea" && item.DisplayPrice == 20_000m);
                var revision = (await tables.TablesAsync()).Single().UpdatedAt!.Value.ToString("O");
                var reservationId = Guid.NewGuid();
                var reservation = Assert.IsType<LanTableReservationResult>(await client.ReserveTableAsync(
                    new(reservationId, "table", revision)));
                Assert.Equal(LanTableReservationOutcome.Applied, reservation.Outcome);
                Assert.Equal(reservation with { Outcome = LanTableReservationOutcome.Replayed },
                    await client.FindTableReservationAsync(reservationId));
                Assert.Equal(LanTableReservationOutcome.Conflict,
                    (await client.ReserveTableAsync(new(Guid.NewGuid(), "table", reservation.TableRevision!)))?.Outcome);
                var create = new LanCreatePlainBillCommand(Guid.NewGuid(), "table", reservation.TableRevision!,
                    [new("tea", 1)], reservationId);
                var created = Assert.IsType<LanCreateBillResult>(await client.CreatePlainBillAsync(create));
                Assert.Equal(LanCreateBillOutcome.Applied, created.Outcome);
                var changed = Assert.IsType<LanBillEditResult>(await client.ChangeBillQuantityAsync(
                    new LanChangeBillQuantityCommand(Guid.NewGuid(), created.BillId!, created.Revision!.Value, "tea", 1)));
                Assert.Equal(LanBillEditOutcome.Applied, changed.Outcome);
                var locked = Assert.IsType<LanLockBillResult>(await client.LockBillAsync(
                    new LanLockBillCommand(Guid.NewGuid(), created.BillId!, changed.Revision!.Value)));
                Assert.Equal(LanBillLockOutcome.Applied, locked.Outcome);
                var lockedTableRevision = (await tables.TablesAsync()).Single().UpdatedAt!.Value.ToString("O");
                var releaseIntent = new LanReleasePaymentCommand(Guid.NewGuid(), created.BillId!, locked.Revision!.Value,
                    "table", lockedTableRevision);
                var released = Assert.IsType<LanReleasePaymentResult>(await client.ReleasePaymentAsync(releaseIntent));
                Assert.Equal(LanReleasePaymentOutcome.Applied, released.Outcome);
                Assert.Equal(OpenBillState.Open, released.BillState);
                Assert.Equal(DiningTableStatus.Occupied, released.TableStatus);
                Assert.Equal(released with { Outcome = LanReleasePaymentOutcome.Replayed },
                    await client.FindCommittedReleasePaymentAsync(releaseIntent));
                Assert.Null(await client.FindCommittedReleasePaymentAsync(
                    releaseIntent with { ExpectedBillRevision = changed.Revision.Value }));
                locked = Assert.IsType<LanLockBillResult>(await client.LockBillAsync(
                    new LanLockBillCommand(Guid.NewGuid(), created.BillId!, released.BillRevision!.Value)));
                Assert.Equal(LanBillLockOutcome.Applied, locked.Outcome);
                var cashIntent = new LanCashPaymentCommand(Guid.NewGuid(), created.BillId!, locked.Revision!.Value, 50_000m);
                var paid = Assert.IsType<LanCashPaymentResult>(await client.PayCashAsync(cashIntent));
                Assert.Equal(LanCashPaymentOutcome.Applied, paid.Outcome);
                Assert.Equal(43_200m, paid.Total);
                Assert.Equal(6_800m, paid.Change);
                Assert.Equal(DiningTableStatus.NeedsCleaning, (await tables.TablesAsync()).Single().Status);
                var cashMovements = await new SqliteCashLedgerStore(database).BySessionAsync("shift");
                Assert.Single(cashMovements, item => item.Type == CashMovementType.CashSale && item.Amount == 50_000m);
                Assert.Single(cashMovements, item => item.Type == CashMovementType.Change && item.Amount == 6_800m);
                Assert.Equal(paid with { Outcome = LanCashPaymentOutcome.Replayed },
                    await client.FindCommittedCashPaymentAsync(cashIntent));
                await tables.SaveTableAsync(new DiningTable("edc-table", "area", "EDC"));
                var edcTable = (await tables.TablesAsync()).Single(t => t.Id == "edc-table");
                var reservation2 = Guid.NewGuid();
                var reserved2 = (await client.ReserveTableAsync(new(reservation2, "edc-table", edcTable.UpdatedAt!.Value.ToString("O"))))!;
                var bill2 = (await client.CreatePlainBillAsync(new(Guid.NewGuid(), "edc-table", reserved2.TableRevision!, [new("tea", 1)], reservation2)))!;
                var lock2 = (await client.LockBillAsync(new(Guid.NewGuid(), bill2.BillId!, bill2.Revision!.Value)))!;
                var checkout = new LanCheckoutPaymentCommand(Guid.NewGuid(), bill2.BillId!, lock2.Revision!.Value,
                    new(10000, 15000, 11600, "EDC-HOST"), ConfirmedIndependentEdc: true);
                using (var anonymous = new LanPinnedClient(lifetime.Host.Origin, firstPin))
                    Assert.Null(await anonymous.PayCheckoutAsync(checkout));
                Assert.Null(await client.PayCheckoutAsync(checkout with { ConfirmedIndependentEdc = false }));
                Assert.Null(await client.FindCommittedCheckoutPaymentAsync(checkout));
                var checkoutPaid = Assert.IsType<LanCashPaymentResult>(await client.PayCheckoutAsync(checkout));
                Assert.Equal(LanCashPaymentOutcome.Applied, checkoutPaid.Outcome);
                Assert.Equal(5000m, checkoutPaid.Change);
                Assert.Equal(checkoutPaid with { Outcome = LanCashPaymentOutcome.Replayed }, await client.FindCommittedCheckoutPaymentAsync(checkout));
                var changedCheckout = checkout with { Tender = checkout.Tender with { CardReference = "OTHER" } };
                Assert.Equal(LanCashPaymentOutcome.ChangedIntent, (await client.PayCheckoutAsync(changedCheckout))!.Outcome);
                Assert.Null(await client.FindCommittedCheckoutPaymentAsync(changedCheckout));
                var edcSession = await new SqliteOrderStore(database).FindPaymentSessionAsync(checkoutPaid.OrderCode!);
                Assert.Equal(PaymentSessionStatus.Paid, edcSession!.Status);
                Assert.Equal(PaymentConfirmationSource.Manual, Assert.Single(edcSession.Lines, l => l.Method == PaymentMethod.Card).ConfirmationSource);
                var user = (await ((IUserStore)users).FindByIdAsync("admin"))!;
                await users.SaveAsync(user with { IsActive = false });
                Assert.Null(await client.SessionAsync());
            }

            using var restarted = new LanServerHost(new LanSessionRegistry(users, shifts, hasher),
                new FixedLicenseSource(status), root, arguments, tables, products, bills,
                new SqliteLanBillEventJournal(database), bills, bills, bills, new SqliteOrderStore(database), tableCommands,
                new SqliteLanWorkspaceStore(database), new SqliteLanWorkspaceStore(database), tableReservations: tableReservations);
            await restarted.StartAsync();
            Assert.Equal(firstPin, restarted.CertificateSha256);
            using var pinnedAfterRestart = new LanPinnedClient(restarted.Origin, firstPin);
            Assert.True(await pinnedAfterRestart.HealthAsync());
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (IOException) { }
        }
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("0.0.0.0")]
    [InlineData("example.test")]
    public void Server_rejects_public_wildcard_and_dns_bindings(string address)
    {
        Assert.Throws<InvalidOperationException>(() => new LanServerHost(null!, null!, Path.GetTempPath(),
            ["app", $"--lan-listen={address}", "--lan-port=8443"]));
    }

    [Fact]
    public async Task Two_clients_on_one_revision_yield_one_commit_and_one_conflict_carrying_latest_state()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-lan-conflict-" + Guid.NewGuid().ToString("N"));
        var database = Path.Combine(root, "pos.db3");
        Directory.CreateDirectory(root);
        try
        {
            var users = new SqliteUserStore(database);
            var shifts = new SqliteWorkSessionStore(database);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            await shifts.SaveAsync(new WorkSession("shift", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));

            var tables = new SqliteDiningTableStore(database);
            await tables.SaveAreaAsync(new DiningArea("area", "Sảnh"));
            await tables.SaveTableAsync(new DiningTable("table", "area", "Bàn 1"));
            var products = new SqliteProductStore(database);
            await products.SaveAsync(new Product("tea", "Trà", 20_000m, "Trà"));
            var bills = new SqliteOpenBillStore(database);
            var port = FreePort();
            var arguments = new[] { "app", "--lan-listen=127.0.0.1", $"--lan-port={port}" };
            var host = new LanServerHost(new LanSessionRegistry(users, shifts, hasher),
                new FixedLicenseSource(ActiveLicense(now)), root, arguments, tables, products, bills,
                new SqliteLanBillEventJournal(database), bills, bills, bills, null, new SqliteLanTableCommandStore(database), new SqliteLanWorkspaceStore(database), new SqliteLanWorkspaceStore(database));
            using (host)
            {
                await host.StartAsync();
                using var first = new LanPinnedClient(host.Origin, host.CertificateSha256!);
                using var second = new LanPinnedClient(host.Origin, host.CertificateSha256!);
                Assert.True(await first.LoginAsync("admin", "password"));
                Assert.True(await second.LoginAsync("admin", "password"));

                // Client 1 owns the observed table revision and creates the bill.
                var revision = (await tables.TablesAsync()).Single().UpdatedAt!.Value.ToString("O");
                var created = Assert.IsType<LanCreateBillResult>(await first.CreatePlainBillAsync(
                    new LanCreatePlainBillCommand(Guid.NewGuid(), "table", revision, [new("tea", 1)])));
                Assert.Equal(LanCreateBillOutcome.Applied, created.Outcome);
                var observed = created.Revision!.Value;

                // Both clients now submit against the same bill revision. The server database is the
                // single writer: exactly one command commits and the other must be a 409 conflict that
                // carries the latest authoritative state, never a silent last-write-wins overwrite.
                var firstIntent = new LanChangeBillQuantityCommand(Guid.NewGuid(), created.BillId!, observed, "tea", 2);
                var secondIntent = new LanChangeBillQuantityCommand(Guid.NewGuid(), created.BillId!, observed, "tea", 5);
                var firstEdit = await first.ChangeBillQuantityAsync(firstIntent);
                var secondEdit = await second.ChangeBillQuantityAsync(secondIntent);
                var outcomes = new[] { firstEdit, secondEdit }
                    .OfType<LanBillEditResult>()
                    .Select(result => result.Outcome)
                    .ToArray();
                Assert.Contains(LanBillEditOutcome.Applied, outcomes);
                var conflict = new[] { firstEdit, secondEdit }.OfType<LanBillEditResult>()
                    .Single(result => result.Outcome == LanBillEditOutcome.Conflict);
                var authoritative = await bills.FindAsync(created.BillId!);
                Assert.NotNull(authoritative);
                Assert.Equal(observed + 1, authoritative.Revision);
                // Exactly one command committed, so only its delta may be visible on the server.
                var firstWon = firstEdit!.Outcome is LanBillEditOutcome.Applied or LanBillEditOutcome.Replayed;
                var winner = firstWon ? first : second;
                var loser = firstWon ? second : first;
                var winnerIntent = firstWon ? firstIntent : secondIntent;
                var loserIntent = firstWon ? secondIntent : firstIntent;
                Assert.Equal(1 + (firstWon ? 2 : 5), authoritative.RestoreCart().Lines.Single().Quantity);
                // The 409 is delivered together with the latest authoritative revision so the client can
                // reconcile explicitly instead of silently retrying a last-write-wins edit.
                Assert.Equal(authoritative.Revision, conflict.Revision);

                // Timeout recovery over the same pinned HTTPS host: the loser may only prove that its
                // own intent never committed. It must not receive the winner's result for its command ID.
                Assert.Null(await loser.FindCommittedBillQuantityAsync(loserIntent));
                Assert.Equal(LanBillEditOutcome.Applied,
                    (await winner.FindCommittedBillQuantityAsync(winnerIntent))!.Outcome);
                Assert.Equal(authoritative.Revision, (await winner.FindCommittedBillQuantityAsync(winnerIntent))!.Revision);
                // Replaying the loser's exact intent must stay a conflict and must not write a receipt.
                Assert.Equal(LanBillEditOutcome.Conflict,
                    (await loser.ChangeBillQuantityAsync(loserIntent))!.Outcome);
                Assert.Null(await loser.FindCommittedBillQuantityAsync(loserIntent));
                Assert.Null(await loser.FindCommittedBillQuantityAsync(loserIntent with { Delta = 1 }));

                // Locking a bill another client already advanced must conflict with the latest revision,
                // and the rejected lock must leave no committed receipt behind.
                var loserLock = new LanLockBillCommand(Guid.NewGuid(), created.BillId!, observed);
                var rejectedLock = await loser.LockBillAsync(loserLock);
                Assert.Equal(LanBillLockOutcome.Conflict, rejectedLock!.Outcome);
                Assert.Equal(authoritative.Revision, rejectedLock.Revision);
                Assert.Null(await loser.FindCommittedBillLockAsync(loserLock));
                var freshLock = await loser.LockBillAsync(
                    new LanLockBillCommand(Guid.NewGuid(), created.BillId!, authoritative.Revision));
                Assert.Equal(LanBillLockOutcome.Applied, freshLock!.Outcome);
                Assert.Equal(OpenBillState.PaymentInProgress, (await bills.FindAsync(created.BillId!))!.State);
            }
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Line_note_and_options_routes_require_tables_auth_and_preserve_authoritative_transport_outcomes()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-lan-note-" + Guid.NewGuid().ToString("N"));
        var database = Path.Combine(root, "pos.db3");
        Directory.CreateDirectory(root);
        try
        {
            var users = new SqliteUserStore(database);
            var shifts = new SqliteWorkSessionStore(database);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            await shifts.SaveAsync(new WorkSession("shift", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            var tables = new SqliteDiningTableStore(database);
            await tables.SaveAreaAsync(new DiningArea("area", "Sảnh"));
            await tables.SaveTableAsync(new DiningTable("table", "area", "Bàn 1"));
            var bills = new SqliteOpenBillStore(database);
            var cart = new Cart();
            cart.AssignOrderCode("ORD-NOTE-HOST");
            cart.AttachDiningTable(new("table", "Bàn 1", "area", "Sảnh"));
            cart.Add(new Product("tea", "Trà", 20_000m, "Trà"));
            var bill = await bills.SaveAsync(OpenBill.Capture("bill-note-host", cart), "admin", "shift");
            var license = new MutableLicenseSource(ActiveLicense(now));
            var host = new LanServerHost(new LanSessionRegistry(users, shifts, hasher), license, root,
                ["app", "--lan-listen=127.0.0.1", $"--lan-port={FreePort()}"], tables, null, bills,
                new SqliteLanBillEventJournal(database), null, bills, null, null, null,
                new SqliteLanWorkspaceStore(database), new SqliteLanWorkspaceStore(database));
            using (host)
            {
                await host.StartAsync();
                using var client = new LanPinnedClient(host.Origin, host.CertificateSha256!);
                Assert.True(await client.LoginAsync("admin", "password"));
                var detail = Assert.IsType<LanBillDetail>(await client.BillDetailAsync(bill.Id));
                var line = Assert.Single(detail.Lines);
                var intent = new LanChangeBillLineNoteCommand(Guid.NewGuid(), bill.Id, bill.Revision, 0,
                    line.LineFingerprint!, "ít đá");

                var applied = Assert.IsType<LanBillEditResult>(await client.ChangeBillLineNoteAsync(intent));
                Assert.Equal(LanBillEditOutcome.Applied, applied.Outcome);
                Assert.Equal(bill.Revision + 1, applied.Revision);
                var replay = Assert.IsType<LanBillEditResult>(await client.FindCommittedBillLineNoteAsync(intent));
                Assert.Equal(LanBillEditOutcome.Applied, replay.Outcome);
                Assert.Equal(applied.Revision, replay.Revision);
                Assert.Null(await client.FindCommittedBillLineNoteAsync(intent with { Note = "khác" }));

                var invalid = Assert.IsType<LanBillEditResult>(await client.ChangeBillLineNoteAsync(
                    intent with { CommandId = Guid.NewGuid(), LineIndex = -1 }));
                Assert.Equal(LanBillEditOutcome.Invalid, invalid.Outcome);
                var missing = Assert.IsType<LanBillEditResult>(await client.ChangeBillLineNoteAsync(
                    intent with { CommandId = Guid.NewGuid(), BillId = "missing", ExpectedRevision = 1 }));
                Assert.Equal(LanBillEditOutcome.Missing, missing.Outcome);

                await new SqliteProductStore(database).SaveAsync(new Product("tea", "Trà", 20_000m, "Trà"));
                await new SqliteOptionGroupStore(database).SaveAsync(new MenuOptionGroup("size", "Cỡ",
                    OptionSelectionMode.Single, 1, 1, 0, Values: [new("large", "Lớn", 5_000m, 0)]));
                await new SqliteProductOptionAssignmentStore(database).SaveForProductAsync("tea", [new("tea", "size", 0, true)]);
                var latest = Assert.IsType<LanBillDetail>(await client.BillDetailAsync(bill.Id));
                var optionsIntent = new LanChangeBillLineOptionsCommand(Guid.NewGuid(), bill.Id, latest.Bill.Revision,
                    0, Assert.Single(latest.Lines).LineFingerprint!, [new("size", "large")]);
                var optionsApplied = Assert.IsType<LanBillEditResult>(await client.ChangeBillLineOptionsAsync(optionsIntent));
                Assert.Equal(LanBillEditOutcome.Applied, optionsApplied.Outcome);
                Assert.Equal(latest.Bill.Revision + 1, optionsApplied.Revision);
                Assert.Equal(optionsApplied.Revision, (await client.FindCommittedBillLineOptionsAsync(optionsIntent))!.Revision);
                Assert.Null(await client.FindCommittedBillLineOptionsAsync(optionsIntent with { Selections = [] }));
                var optionsReplay = Assert.IsType<LanBillEditResult>(await client.ChangeBillLineOptionsAsync(optionsIntent));
                Assert.Equal(LanBillEditOutcome.Replayed, optionsReplay.Outcome);
                var optionsConflict = Assert.IsType<LanBillEditResult>(await client.ChangeBillLineOptionsAsync(
                    optionsIntent with { CommandId = Guid.NewGuid() }));
                Assert.Equal(LanBillEditOutcome.Conflict, optionsConflict.Outcome);
                Assert.Equal(optionsApplied.Revision, optionsConflict.Revision);
                var configured = Assert.Single((await client.BillDetailAsync(bill.Id))!.Lines);
                Assert.Equal(25_000m, configured.DisplayUnitPrice);
                Assert.Equal(new LanBillOptionSelection("size", "large"), Assert.Single(configured.OptionSelections!));

                var stored = (await bills.FindAsync(bill.Id))!;
                var removalCart = stored.RestoreCart();
                removalCart.Add(new Product("coffee", "Cà phê", 30_000m, "Cà phê"));
                await bills.SaveAsync(OpenBill.Capture(stored.Id, removalCart, stored.Revision), "admin", "shift");
                var removable = (await client.BillDetailAsync(bill.Id))!;
                var removal = new LanRemoveBillLineCommand(Guid.NewGuid(), bill.Id, removable.Bill.Revision,
                    0, removable.Lines[0].LineFingerprint!);
                Assert.Equal(LanBillEditOutcome.Applied, (await client.RemoveBillLineAsync(removal))!.Outcome);
                Assert.Equal(LanBillEditOutcome.Replayed, (await client.RemoveBillLineAsync(removal))!.Outcome);
                Assert.NotNull(await client.FindCommittedBillLineRemovalAsync(removal));
                Assert.Null(await client.FindCommittedBillLineRemovalAsync(removal with { LineIndex = 1 }));
                var remaining = (await client.BillDetailAsync(bill.Id))!;
                Assert.Equal("coffee", Assert.Single(remaining.Lines).ProductId);
                var lastRemoval = removal with { CommandId = Guid.NewGuid(), ExpectedRevision = remaining.Bill.Revision,
                    ExpectedLineFingerprint = remaining.Lines[0].LineFingerprint! };
                Assert.Equal(LanBillEditOutcome.Conflict, (await client.RemoveBillLineAsync(lastRemoval))!.Outcome);
                Assert.Null(await client.FindCommittedBillLineRemovalAsync(lastRemoval));

                var addition = new LanAddBillLineCommand(Guid.NewGuid(), bill.Id, remaining.Bill.Revision,
                    "tea", 2, "mang đi", [new("size", "large")]);
                var addApplied = Assert.IsType<LanBillEditResult>(await client.AddBillLineAsync(addition));
                Assert.Equal(LanBillEditOutcome.Applied, addApplied.Outcome);
                Assert.Equal(remaining.Bill.Revision + 1, addApplied.Revision);
                Assert.Equal(LanBillEditOutcome.Replayed, (await client.AddBillLineAsync(addition))!.Outcome);
                Assert.Equal(addApplied.Revision, (await client.FindCommittedBillLineAdditionAsync(addition))!.Revision);
                Assert.Null(await client.FindCommittedBillLineAdditionAsync(addition with { Note = "changed" }));
                Assert.Null(await client.FindCommittedBillLineAdditionAsync(addition with { Selections = [] }));
                Assert.Equal(LanBillEditOutcome.Invalid, (await client.AddBillLineAsync(addition with { Quantity = 3 }))!.Outcome);
                var addConflict = (await client.AddBillLineAsync(addition with { CommandId = Guid.NewGuid() }))!;
                Assert.Equal(LanBillEditOutcome.Conflict, addConflict.Outcome);
                Assert.Equal(addApplied.Revision, addConflict.Revision);
                var addedLine = (await client.BillDetailAsync(bill.Id))!.Lines.Single(value => value.ProductId == "tea");
                Assert.Equal(2, addedLine.Quantity);
                Assert.Equal(25_000m, addedLine.DisplayUnitPrice);

                var beforeVoid = (await client.WorkspaceSnapshotAsync())!;
                var observedTable = beforeVoid.Tables.Tables.Single(x => x.Id == "table");
                var finalVoid = new LanVoidFinalLineCommand(Guid.NewGuid(), bill.Id, addApplied.Revision!.Value,
                    addedLine.LineFingerprint!, "table", observedTable.Revision!);
                var multipleLines = (await client.VoidFinalLineAsync(finalVoid))!;
                Assert.Equal(LanBillEditOutcome.Conflict, multipleLines.Outcome);
                Assert.Equal(OpenBillState.Open, multipleLines.CurrentBill!.State);
                Assert.Equal(observedTable.Revision, multipleLines.CurrentTable!.Revision);
                var addedDetail = (await client.BillDetailAsync(bill.Id))!;
                var teaIndex = addedDetail.Lines.ToList().FindIndex(x => x.ProductId == "tea");
                Assert.Equal(LanBillEditOutcome.Applied, (await client.RemoveBillLineAsync(
                    new(Guid.NewGuid(), bill.Id, addedDetail.Bill.Revision, teaIndex, addedLine.LineFingerprint!)))!.Outcome);
                var finalDetail = (await client.BillDetailAsync(bill.Id))!;
                await tables.SaveTableAsync(new("transfer-target", "area", "Bàn chuyển"));
                var transferTarget = (await client.TablesAsync())!.Tables.Single(x => x.Id == "transfer-target");
                var transfer = new LanTransferBillCommand(Guid.NewGuid(), bill.Id, finalDetail.Bill.Revision,
                    "table", observedTable.Revision!, transferTarget.Id, transferTarget.Revision!);
                var transferConflict = (await client.TransferBillAsync(transfer with { ExpectedTargetTableRevision = "stale" }))!;
                Assert.Equal(LanBillEditOutcome.Conflict, transferConflict.Outcome);
                Assert.Equal(finalDetail.Bill.Revision, transferConflict.CurrentBill!.Revision);
                Assert.Equal(transferTarget.Revision, transferConflict.TargetTable!.Revision);
                var moved = (await client.TransferBillAsync(transfer))!;
                Assert.Equal(LanBillEditOutcome.Applied, moved.Outcome);
                Assert.Equal(DiningTableStatus.Available, moved.SourceTable!.Status);
                Assert.Equal(DiningTableStatus.Occupied, moved.TargetTable!.Status);
                Assert.Equal(moved.Revision, (await client.FindCommittedBillTransferAsync(transfer))!.Revision);
                Assert.Equal(LanBillEditOutcome.Replayed, (await client.TransferBillAsync(transfer))!.Outcome);
                Assert.Null(await client.FindCommittedBillTransferAsync(transfer with { ExpectedSourceTableRevision = "other" }));
                Assert.Equal(LanBillEditOutcome.Invalid, (await client.TransferBillAsync(transfer with { ExpectedRevision = 999 }))!.Outcome);
                var returnTransfer = new LanTransferBillCommand(Guid.NewGuid(), bill.Id, moved.Revision!.Value,
                    transferTarget.Id, moved.TargetTable.Revision!, "table", moved.SourceTable.Revision!);
                Assert.Equal(LanBillEditOutcome.Applied, (await client.TransferBillAsync(returnTransfer))!.Outcome);
                finalDetail = (await client.BillDetailAsync(bill.Id))!;
                observedTable = (await client.TablesAsync())!.Tables.Single(x => x.Id == "table");
                finalVoid = finalVoid with { ExpectedRevision = finalDetail.Bill.Revision,
                    ExpectedTableRevision = observedTable.Revision!, ExpectedLineFingerprint = finalDetail.Lines.Single().LineFingerprint! };
                var staleVoid = (await client.VoidFinalLineAsync(finalVoid with { ExpectedTableRevision = "stale" }))!;
                Assert.Equal(LanBillEditOutcome.Conflict, staleVoid.Outcome);
                Assert.Equal(finalDetail.Bill.Revision, staleVoid.Revision);
                Assert.Equal(observedTable.Revision, staleVoid.CurrentTable!.Revision);
                Assert.Null(await client.FindCommittedFinalLineVoidAsync(finalVoid));
                var voidApplied = (await client.VoidFinalLineAsync(finalVoid))!;
                Assert.Equal(LanBillEditOutcome.Applied, voidApplied.Outcome);
                Assert.Equal(OpenBillState.Voided, voidApplied.CurrentBill!.State);
                Assert.Equal(DiningTableStatus.Available, voidApplied.CurrentTable!.Status);
                Assert.Contains(await tables.AuditEventsAsync(), x => x.SourceOrderCode == bill.OrderCode && x.Details.Contains("final_line_voided"));
                Assert.Equal(LanBillEditOutcome.Replayed, (await client.VoidFinalLineAsync(finalVoid))!.Outcome);
                Assert.Equal(voidApplied.Revision, (await client.FindCommittedFinalLineVoidAsync(finalVoid))!.Revision);
                Assert.Null(await client.FindCommittedFinalLineVoidAsync(finalVoid with { TableId = "other" }));
                Assert.Equal(LanBillEditOutcome.Invalid, (await client.VoidFinalLineAsync(finalVoid with { TableId = "other" }))!.Outcome);
                var finalSnapshot = (await client.WorkspaceSnapshotAsync())!;
                Assert.DoesNotContain(finalSnapshot.Bills, x => x.Bill.Id == bill.Id);
                Assert.Contains(finalSnapshot.Tombstones, x => x.BillId == bill.Id && x.FinalState == OpenBillState.Voided);

                foreach (var (id, tableId) in new[] { ("merge-source", "table"), ("merge-target", "transfer-target") })
                {
                    var mergeCart = new Cart(); mergeCart.AssignOrderCode(id.ToUpperInvariant());
                    mergeCart.AttachDiningTable(new(tableId, tableId, "area", "Trệt"));
                    mergeCart.AddConfigured(new Product("tea", "Trà", 20_000m, "Trà"), [], "giữ ghi chú", 1);
                    await bills.SaveAsync(OpenBill.Capture(id, mergeCart), "admin", "shift");
                }
                var mergeTables = (await client.TablesAsync())!.Tables;
                var merge = new LanMergeBillCommand(Guid.NewGuid(), "merge-source", 1, "merge-target", 1,
                    "table", mergeTables.Single(x => x.Id == "table").Revision!, "transfer-target",
                    mergeTables.Single(x => x.Id == "transfer-target").Revision!);
                var merged = (await client.MergeBillAsync(merge))!;
                Assert.Equal(LanBillEditOutcome.Applied, merged.Outcome);
                Assert.Equal(OpenBillState.Merged, merged.SourceBill!.State);
                Assert.Equal(2, merged.TargetBill!.Revision);
                Assert.Equal(LanBillEditOutcome.Replayed, (await client.MergeBillAsync(merge))!.Outcome);
                Assert.Equal(2, (await client.FindCommittedBillMergeAsync(merge))!.Revision);
                Assert.Null(await client.FindCommittedBillMergeAsync(merge with { ExpectedTargetRevision = 3 }));
                var mergeConflict = (await client.MergeBillAsync(merge with { CommandId = Guid.NewGuid() }))!;
                Assert.Equal(LanBillEditOutcome.Conflict, mergeConflict.Outcome);
                Assert.Equal(OpenBillState.Merged, mergeConflict.SourceBill!.State);
                Assert.Equal(2, mergeConflict.TargetBill!.Revision);
                var mergedWorkspace = (await client.WorkspaceSnapshotAsync())!;
                Assert.DoesNotContain(mergedWorkspace.Bills, x => x.Bill.Id == "merge-source");
                Assert.Contains(mergedWorkspace.Tombstones, x => x.BillId == "merge-source" && x.FinalState == OpenBillState.Merged);

                var splitDetail = (await client.BillDetailAsync("merge-target"))!;
                var splitTables = (await client.TablesAsync())!.Tables;
                var split = new LanSplitBillCommand(Guid.NewGuid(), "merge-target", 2,
                    "transfer-target", splitTables.Single(x => x.Id == "transfer-target").Revision!,
                    "table", splitTables.Single(x => x.Id == "table").Revision!,
                    [new(0, splitDetail.Lines[0].LineFingerprint!, 1)]);
                var splitApplied = (await client.SplitBillAsync(split))!;
                Assert.Equal(LanBillEditOutcome.Applied, splitApplied.Outcome);
                Assert.Equal(3, splitApplied.SourceBill!.Revision);
                Assert.Equal(1, splitApplied.TargetBill!.Revision);
                Assert.Equal(DiningTableStatus.Occupied, splitApplied.TargetTable!.Status);
                Assert.Equal(LanBillEditOutcome.Replayed, (await client.SplitBillAsync(split))!.Outcome);
                Assert.Equal(3, (await client.FindCommittedBillSplitAsync(split))!.Revision);
                Assert.Null(await client.FindCommittedBillSplitAsync(split with { Lines = [split.Lines[0] with { Quantity = 2 }] }));
                var splitConflict = (await client.SplitBillAsync(split with { CommandId = Guid.NewGuid() }))!;
                Assert.Equal(LanBillEditOutcome.Conflict, splitConflict.Outcome);
                Assert.Equal(3, splitConflict.SourceBill!.Revision);
                Assert.Equal(1, (await client.BillDetailAsync(splitApplied.TargetBill.Id))!.Lines[0].Quantity);

                license.Status = new LicenseStatus(LicenseState.Active, now, now.AddDays(30), 30, "sales-only",
                    LicensedModules: [LicenseModules.Sales], LastPaidOrderReference: "paid");
                using var raw = RawClient(host.Origin, host.CertificateSha256!);
                var token = await LoginTokenAsync(raw, "admin", "password");
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await PostBearerAsync(raw, "api/v1/bills/split", split, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await PostBearerAsync(raw, "api/v1/bills/split/receipt", split, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized,
                    (await raw.PostAsJsonAsync("api/v1/bills/split", split)).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized,
                    (await raw.PostAsJsonAsync("api/v1/bills/split/receipt", split)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await PostBearerAsync(raw, "api/v1/bills/merge", merge, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await PostBearerAsync(raw, "api/v1/bills/merge/receipt", merge, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await PostBearerAsync(raw, "api/v1/bills/transfer", transfer, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await PostBearerAsync(raw, "api/v1/bills/transfer/receipt", transfer, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await PostBearerAsync(raw, "api/v1/bills/void-final-line", finalVoid, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await PostBearerAsync(raw, "api/v1/bills/void-final-line/receipt", finalVoid, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await PostBearerAsync(raw, "api/v1/bills/add-line", addition, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await PostBearerAsync(raw, "api/v1/bills/add-line/receipt", addition, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await PostBearerAsync(raw, "api/v1/bills/line-note", intent with { CommandId = Guid.NewGuid() }, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await PostBearerAsync(raw, "api/v1/bills/line-note/receipt", intent, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await PostBearerAsync(raw, "api/v1/bills/line-options", optionsIntent, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await PostBearerAsync(raw, "api/v1/bills/line-options/receipt", optionsIntent, token)).StatusCode);

                license.Status = ActiveLicense(now);
                token = await LoginTokenAsync(raw, "admin", "password");
                var user = (await ((IUserStore)users).FindByIdAsync("admin"))!;
                await users.SaveAsync(user with { IsActive = false });
                Assert.Equal(HttpStatusCode.Unauthorized,
                    (await PostBearerAsync(raw, "api/v1/bills/merge", merge, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized,
                    (await PostBearerAsync(raw, "api/v1/bills/merge/receipt", merge, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized,
                    (await PostBearerAsync(raw, "api/v1/bills/transfer", transfer, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized,
                    (await PostBearerAsync(raw, "api/v1/bills/transfer/receipt", transfer, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized,
                    (await PostBearerAsync(raw, "api/v1/bills/void-final-line", finalVoid, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized,
                    (await PostBearerAsync(raw, "api/v1/bills/void-final-line/receipt", finalVoid, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized,
                    (await PostBearerAsync(raw, "api/v1/bills/line-note", intent with { CommandId = Guid.NewGuid() }, token)).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized,
                    (await PostBearerAsync(raw, "api/v1/bills/line-options", optionsIntent, token)).StatusCode);
            }
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Business_routes_use_operation_permissions_and_do_not_reveal_receipts_after_auth_shift_or_license_loss()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-lan-authz-" + Guid.NewGuid().ToString("N"));
        var database = Path.Combine(root, "pos.db3");
        Directory.CreateDirectory(root);
        try
        {
            var users = new SqliteUserStore(database);
            var shifts = new SqliteWorkSessionStore(database);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            var permissions = new HashSet<PosPermission> { PosPermission.SalesAccess, PosPermission.DiningManage };
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("admin-password"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            var roles = (IRoleStore)users;
            var actorClaims = PermissionClaimCatalog.EveryPermission;
            var limitedRole = new RoleRecord("limited", "LAN limited", "LAN LIMITED", "LAN test role", true,
                permissions, now, now);
            Assert.True((await roles.SaveManagedAsync(limitedRole, "admin", actorClaims, confirmAccessReduction: true)).Success);
            await users.SaveManagedAsync(new UserAccount("cashier", "cashier", "CASHIER", "Cashier",
                "limited", "LAN limited", true, hasher.Hash("password"), permissions, true, now, now), "admin", actorClaims);
            var shift = new WorkSession("shift", "cashier", "cashier", UserRole.Cashier,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now);
            await shifts.SaveAsync(shift);

            var tables = new SqliteDiningTableStore(database);
            await tables.SaveAreaAsync(new DiningArea("area", "Sảnh"));
            var dirty = DiningTable.Create("area", "Bàn dọn") with { Status = DiningTableStatus.NeedsCleaning };
            await tables.SaveTableAsync(dirty);
            var products = new SqliteProductStore(database);
            await products.SaveAsync(new Product("tea", "Trà", 20_000m, "Trà"));
            var bills = new SqliteOpenBillStore(database);
            var cart = new Cart();
            cart.AssignOrderCode("ORD-AUTHZ");
            cart.Add(new Product("tea", "Trà", 20_000m, "Trà"));
            var bill = await bills.SaveAsync(OpenBill.Capture("bill-authz", cart), "cashier", "shift");
            var license = new MutableLicenseSource(ActiveLicense(now));
            var arguments = new[] { "app", "--lan-listen=127.0.0.1", $"--lan-port={FreePort()}" };
            using var host = new LanServerHost(new LanSessionRegistry(users, shifts, hasher),
                license, root, arguments, tables, products, bills, new SqliteLanBillEventJournal(database),
                bills, bills, bills, new SqliteOrderStore(database), new SqliteLanTableCommandStore(database), new SqliteLanWorkspaceStore(database), new SqliteLanWorkspaceStore(database));
            await host.StartAsync();
            var pin = host.CertificateSha256!;
            var checkout = new LanCheckoutPaymentCommand(Guid.NewGuid(), bill.Id, bill.Revision,
                new(0, 0, 21600, "EDC-AUTHZ"), ConfirmedIndependentEdc: true);
            using (var denied = RawClient(host.Origin, pin))
            {
                foreach (var endpoint in new[] { "api/v1/payments/checkout", "api/v1/payments/checkout/receipt" })
                {
                    var deniedToken = await LoginTokenAsync(denied, "cashier", "password");
                    Assert.Equal(HttpStatusCode.Unauthorized, (await PostBearerAsync(denied, endpoint, checkout, deniedToken)).StatusCode);
                }
            }
            Assert.Null(await new SqliteOrderStore(database).FindCheckoutPaymentAsync(checkout, "cashier", "shift"));

            using (var client = new LanPinnedClient(host.Origin, pin))
            {
                var unauthorizedEvents = 0;
                client.Unauthorized += () => unauthorizedEvents++;
                Assert.True(await client.LoginAsync("cashier", "password"));
                var deniedLock = await client.LockBillAsync(new LanLockBillCommand(Guid.NewGuid(), bill.Id, bill.Revision));
                Assert.Null(deniedLock);
                Assert.Equal(1, unauthorizedEvents);
                Assert.Null(await client.LicenseAsync()); // 401 on the business endpoint revoked the bearer locally.
            }

            var cartForSalesOnly = new Cart();
            cartForSalesOnly.AssignOrderCode("ORD-SALES-ONLY");
            cartForSalesOnly.Add(new Product("tea", "Trà", 20_000m, "Trà"));
            var salesOnlyBill = await bills.SaveAsync(OpenBill.Capture("bill-sales-only", cartForSalesOnly), "cashier", "shift");
            await SetRolePermissionsAsync(roles, limitedRole, [PosPermission.SalesAccess, PosPermission.SalesCheckout], actorClaims);
            using (var configured = new ConfiguredLanClient(["app", $"--lan-server={host.Origin}", $"--lan-cert-sha256={pin}"]))
            {
                var unauthorizedEvents = 0;
                configured.Unauthorized += () => unauthorizedEvents++;
                Assert.True(await configured.LoginAsync("cashier", "password"));
                var dirtyRevisionForConfigured = (await tables.TablesAsync()).Single(t => t.Id == dirty.Id).UpdatedAt!.Value.ToString("O");
                Assert.Null(await configured.MarkCleanAsync(new LanCleanTableCommand(Guid.NewGuid(), dirty.Id, dirtyRevisionForConfigured)));
                Assert.Equal(1, unauthorizedEvents);
                Assert.Null(await configured.SessionAsync());
            }
            using (var salesOnly = RawClient(host.Origin, pin))
            {
                var salesOnlyToken = await LoginTokenAsync(salesOnly, "cashier", "password");
                Assert.Equal(HttpStatusCode.OK, (await PostBearerAsync(salesOnly, "api/v1/bills/lock",
                    new LanLockBillCommand(Guid.NewGuid(), salesOnlyBill.Id, salesOnlyBill.Revision), salesOnlyToken)).StatusCode);
                var dirtyRevisionForDenied = (await tables.TablesAsync()).Single(t => t.Id == dirty.Id).UpdatedAt!.Value.ToString("O");
                Assert.Equal(HttpStatusCode.Unauthorized, (await PostBearerAsync(salesOnly, "api/v1/tables/mark-clean",
                    new LanCleanTableCommand(Guid.NewGuid(), dirty.Id, dirtyRevisionForDenied), salesOnlyToken)).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, (await GetBearerAsync(salesOnly, "api/v1/session", salesOnlyToken)).StatusCode);
            }

            await SetRolePermissionsAsync(roles, limitedRole, permissions.Append(PosPermission.SalesCheckout), actorClaims);
            using var raw = RawClient(host.Origin, pin);
            var token = await LoginTokenAsync(raw, "cashier", "password");
            var lockIntent = new LanLockBillCommand(Guid.NewGuid(), bill.Id, bill.Revision);
            Assert.Equal(HttpStatusCode.OK, (await PostBearerAsync(raw, "api/v1/bills/lock", lockIntent, token)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await PostBearerAsync(raw, "api/v1/bills/lock/receipt", lockIntent, token)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await PostBearerAsync(raw, "api/v1/bills/lock/receipt",
                lockIntent with { ExpectedRevision = lockIntent.ExpectedRevision + 1 }, token)).StatusCode);
            await SetRolePermissionsAsync(roles, limitedRole, permissions, actorClaims);
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await PostBearerAsync(raw, "api/v1/bills/lock/receipt", lockIntent, token)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await GetBearerAsync(raw, "api/v1/session", token)).StatusCode);

            await SetRolePermissionsAsync(roles, limitedRole, permissions.Append(PosPermission.SalesCheckout), actorClaims);
            var dirtyRevision = (await tables.TablesAsync()).Single(t => t.Id == dirty.Id).UpdatedAt!.Value.ToString("O");
            var cleanIntent = new LanCleanTableCommand(Guid.NewGuid(), dirty.Id, dirtyRevision);
            token = await LoginTokenAsync(raw, "cashier", "password");
            Assert.Equal(HttpStatusCode.OK, (await PostBearerAsync(raw, "api/v1/tables/mark-clean", cleanIntent, token)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await PostBearerAsync(raw, "api/v1/tables/mark-clean/receipt", cleanIntent, token)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await PostBearerAsync(raw, "api/v1/tables/mark-clean/receipt",
                cleanIntent with { ExpectedRevision = "different" }, token)).StatusCode);
            await SetRolePermissionsAsync(roles, limitedRole, permissions.Append(PosPermission.SalesCheckout).Except([PosPermission.DiningManage]), actorClaims);
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await PostBearerAsync(raw, "api/v1/tables/mark-clean/receipt", cleanIntent, token)).StatusCode);

            await SetRolePermissionsAsync(roles, limitedRole, PermissionClaimCatalog.EveryPermission, actorClaims);
            token = await LoginTokenAsync(raw, "cashier", "password");
            await shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "cashier");
            foreach (var endpoint in new[] { "api/v1/payments/checkout", "api/v1/payments/checkout/receipt" })
                Assert.Equal(HttpStatusCode.Forbidden, (await PostBearerAsync(raw, endpoint, checkout, token)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await PostBearerAsync(raw, "api/v1/tables/mark-clean/receipt", cleanIntent, token)).StatusCode);
            await shifts.SaveAsync(new WorkSession("shift2", "cashier", "cashier", UserRole.Cashier,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Afternoon, 0, DateTimeOffset.UtcNow));
            license.Status = ActiveLicense(now) with { State = LicenseState.Expired };
            token = await LoginTokenAsync(raw, "cashier", "password");
            foreach (var endpoint in new[] { "api/v1/payments/checkout", "api/v1/payments/checkout/receipt" })
                Assert.Equal(HttpStatusCode.Forbidden, (await PostBearerAsync(raw, endpoint, checkout, token)).StatusCode);
            license.Status = ActiveLicense(now) with { LicensedModules = [LicenseModules.Sales], LastPaidOrderReference = "test-paid-subscription", Perpetual = false };
            foreach (var endpoint in new[] { "api/v1/payments/checkout", "api/v1/payments/checkout/receipt" })
                Assert.Equal(HttpStatusCode.Forbidden, (await PostBearerAsync(raw, endpoint, checkout, token)).StatusCode);
            license.Status = ActiveLicense(now) with { State = LicenseState.Expired };
            Assert.Equal(HttpStatusCode.Forbidden,
                (await PostBearerAsync(raw, "api/v1/tables/mark-clean/receipt", cleanIntent, token)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await GetBearerAsync(raw, "api/v1/session", token)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await PostBearerAsync(raw, "api/v1/bills/lock/receipt", lockIntent, token)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await GetBearerAsync(raw, "api/v1/session", token)).StatusCode);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (IOException) { }
        }
    }

    private static LicenseStatus ActiveLicense(DateTimeOffset now) =>
        new(LicenseState.Active, now, now.AddDays(30), 30, "active",
            LicensedModules: [LicenseModules.Sales, LicenseModules.Tables]);

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task SetRolePermissionsAsync(IRoleStore roles, RoleRecord role,
        IEnumerable<PosPermission> permissions, IReadOnlySet<PosPermission> actorClaims)
    {
        var result = await roles.SaveManagedAsync(role with { Claims = permissions.ToHashSet() },
            "admin", actorClaims, confirmAccessReduction: true);
        Assert.True(result.Success, result.Error);
    }

    private static HttpClient RawClient(Uri endpoint, string certificateSha256)
    {
        var expected = Convert.FromHexString(certificateSha256);
        var handler = new HttpClientHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) => certificate is not null &&
                CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificate.RawData), expected)
        };
        return new HttpClient(handler) { BaseAddress = endpoint, Timeout = TimeSpan.FromSeconds(10) };
    }

    private static async Task<string> LoginTokenAsync(HttpClient client, string username, string password)
    {
        using var response = await client.PostAsJsonAsync("api/v1/login", new { username, password });
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        return Assert.IsType<string>(login?.Token);
    }

    private static Task<HttpResponseMessage> PostBearerAsync<T>(HttpClient client, string path, T payload, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> GetBearerAsync(HttpClient client, string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private sealed record LoginResponse(string Token);

    private sealed class FixedLicenseSource(LicenseStatus status) : ILicenseStatusSource
    {
        public event Action? LicenseChanged { add { } remove { } }
        public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(status);
    }

    private sealed class MutableLicenseSource(LicenseStatus status) : ILicenseStatusSource
    {
        public event Action? LicenseChanged { add { } remove { } }
        public LicenseStatus Status { get; set; } = status;
        public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Status);
    }

    private sealed class AsyncDisposeAdapter(LanServerHost host) : IAsyncDisposable
    {
        internal LanServerHost Host { get; } = host;
        public ValueTask DisposeAsync()
        {
            Host.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

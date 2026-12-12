using Pos.Core;
using WatsonWebserver;
using WatsonWebserver.Core;
using WatsonHttpMethod = WatsonWebserver.Core.HttpMethod;

namespace Pos.Uno.Services;

internal sealed partial class LanServerHost
{
    /// <summary>Mounts every business route. Session/authentication guards live in the handlers, not here.</summary>
    private void MapRoutes(Webserver server)
    {
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/health", async context =>
            await JsonAsync(context, 200, new LanHealthResponse("ready", LanProtocol.Version)));
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/login", async context =>
        {
            var request = await BodyAsync<ServerLoginRequest>(context);
            if (request is null)
            {
                await EmptyAsync(context, 400);
                return;
            }
            var token = await _sessions.LoginAsync(request.Username ?? "", request.Password ?? "");
            if (token is null) await EmptyAsync(context, 401);
            else await JsonAsync(context, 200, new ServerLoginResponse(token));
        });
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/session", async context =>
        {
            var snapshot = await _sessions.CurrentAsync(Bearer(context));
            if (snapshot is null) await EmptyAsync(context, 401);
            else await JsonAsync(context, 200, snapshot);
        });
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/license", async context =>
        {
            if (await _sessions.CurrentAsync(Bearer(context)) is null)
            {
                await EmptyAsync(context, 401);
                return;
            }
            await JsonAsync(context, 200, await _license.GetLicenseStatusAsync(context.Token));
        });
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/logout", async context =>
        {
            _sessions.Revoke(Bearer(context));
            await EmptyAsync(context, 204);
        });

        if (_openBills is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/sales-snapshot", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var request = await BodyAsync<LanBillIdRequest>(context);
                if (request?.Id is not { Length: > 0 and <= 128 } || request.Id.Any(char.IsControl))
                { await EmptyAsync(context, 400); return; }
                var bill = await _openBills.FindAsync(request.Id);
                if (bill is null) { await EmptyAsync(context, 404); return; }
                var snapshot = LanSalesBillSnapshot.FromBill(bill);
                if (snapshot is null) { await EmptyAsync(context, 409); return; }
                if (snapshot.DiningTable is not null)
                {
                    authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                    if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                }
                await JsonAsync(context, 200, snapshot);
            });
        }
        if (_workspaceSnapshots is not null && _workspaceEvents is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v2/workspace/snapshot", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                await JsonAsync(context, 200, await _workspaceSnapshots.CaptureAsync(actor, Capabilities(), context.Token));
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v2/workspace/events", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var cursor = await BodyAsync<LanWorkspaceEventCursor>(context);
                if (cursor is null || cursor.AfterSequence < 0 || cursor.Limit is < 1 or > 64 || cursor.Epoch is { Length: > 64 })
                { await EmptyAsync(context, 400); return; }
                var deadline = DateTimeOffset.UtcNow.AddSeconds(8);
                do
                {
                    var page = await _workspaceEvents.ReadAsync(cursor.Epoch, cursor.AfterSequence, Math.Min(cursor.Limit, 64), context.Token);
                    if (page.ResyncRequired) { await JsonAsync(context, 409, page); return; }
                    if (page.Events.Count > 0 || DateTimeOffset.UtcNow >= deadline)
                    { await JsonAsync(context, 200, page); return; }
                    await Task.Delay(150, context.Token);
                } while (true);
            });
        }

        if (_tables is not null)
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/tables", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var areas = await _tables.AreasAsync();
                var visibleAreas = areas.Where(item => !item.IsArchived)
                    .Select(item => new LanAreaSummary(item.Id, item.Name, item.SortOrder)).ToArray();
                var rows = (await _tables.TablesAsync()).Where(item => !item.IsArchived &&
                        visibleAreas.Any(area => area.Id == item.AreaId))
                    .Select(item => new LanTableSummary(item.Id, item.AreaId, item.Name, item.Status, item.Seats,
                        item.UpdatedAt?.ToString("O") ?? "")).ToArray();
                await JsonAsync(context, 200, new LanTablesSnapshot(visibleAreas, rows));
            });
        if (_products is not null)
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/menu", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var rows = (await _products.SellableAsync()).Where(item => item.IsAvailable && !item.IsArchived)
                    .Select(item => new LanMenuItem(item.Id, item.Name, item.Price, item.Category, item.CategoryId)).ToArray();
                await JsonAsync(context, 200, new LanMenuSnapshot(rows));
            });
        if (_salesCatalog is not null)
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/catalog", async context =>
            {
                // Same gate as the sales screen itself; the projection carries no secrets or admin state.
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                await JsonAsync(context, 200, await _salesCatalog.ReadAsync(context.Token));
            });
        if (_openBills is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/bills/active", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var rows = (await _openBills.ActiveAsync())
                    .Select(item => new LanBillSummary(item.Id, item.OrderCode, item.Revision, item.State)).ToArray();
                await JsonAsync(context, 200, new LanActiveBillsSnapshot(rows));
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/detail", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var request = await BodyAsync<LanBillIdRequest>(context);
                if (request is null || string.IsNullOrWhiteSpace(request.Id) || request.Id.Length > 128)
                { await EmptyAsync(context, 400); return; }
                var bill = await _openBills.FindAsync(request.Id);
                if (bill is null || bill.State is not (OpenBillState.Open or OpenBillState.PaymentInProgress))
                { await EmptyAsync(context, 404); return; }
                var cart = bill.RestoreCart();
                await JsonAsync(context, 200, new LanBillDetail(
                    new LanBillSummary(bill.Id, bill.OrderCode, bill.Revision, bill.State),
                    LanBillLine.FromCart(cart)));
            });
        }
        if (_billEvents is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/bills/events/snapshot", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                await JsonAsync(context, 200, await _billEvents.ActiveBillSnapshotAsync());
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/events", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var cursor = await BodyAsync<LanBillEventCursor>(context);
                if (cursor is null || cursor.AfterSequence < 0 || cursor.Epoch is { Length: > 64 })
                { await EmptyAsync(context, 400); return; }
                var deadline = DateTimeOffset.UtcNow.AddSeconds(8);
                do
                {
                    var page = await _billEvents.ReadAsync(cursor.Epoch, cursor.AfterSequence);
                    if (page.ResyncRequired || page.Events.Count > 0 || DateTimeOffset.UtcNow >= deadline)
                    { await JsonAsync(context, 200, page); return; }
                    await Task.Delay(100, context.Token);
                } while (true);
            });
        }
        if (_tableReservations is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/tables/reservations", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanReserveTableCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                await ReservationResultAsync(context, await _tableReservations.ReserveAsync(command, actor.UserId, actor.WorkSessionId));
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/tables/reservations/move", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanMoveTableReservationCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                await ReservationResultAsync(context, await _tableReservations.MoveAsync(command, actor.UserId, actor.WorkSessionId));
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/tables/reservations/release", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanReleaseTableReservationCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                await ReservationResultAsync(context, await _tableReservations.ReleaseAsync(command, actor.UserId, actor.WorkSessionId));
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/tables/reservations/current", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var result = await _tableReservations.FindCurrentAsync(actor.UserId, actor.WorkSessionId);
                if (result is null) { await EmptyAsync(context, 404); return; }
                await JsonAsync(context, 200, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/tables/reservations/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var lookup = await BodyAsync<LanTableReservationLookup>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (lookup is null || lookup.ReservationId == Guid.Empty) { await EmptyAsync(context, 400); return; }
                var result = await _tableReservations.FindAsync(lookup.ReservationId, actor.UserId, actor.WorkSessionId);
                if (result is null) { await EmptyAsync(context, 404); return; }
                await JsonAsync(context, 200, result);
            });
        }
        if (_draftBills is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/draft", async context =>
            {
                var command = await BodyAsync<LanSaveDraftBillCommand>(context);
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess,
                    requireTables: command?.TableId is not null);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (!LanDraftBillValidation.IsValid(command)) { await EmptyAsync(context, 400); return; }
                var draftCommand = command!;
                var license = authorization.LicenseStatus!;
                var promotionsAllowed = SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Promotions);
                var loyaltyAllowed = SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Loyalty);
                var permissions = authorization.Permissions ?? Array.Empty<PosPermission>();
                var customerPermissionMissing = draftCommand.CustomerId is not null &&
                    !permissions.Contains(PosPermission.CustomersLookup) && !permissions.Contains(PosPermission.CustomersManage);
                var customerModuleMissing = draftCommand.CustomerId is not null &&
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, SubscriptionModules.CustomerProfiles);
                var couponModuleMissing = draftCommand.CouponId is not null && !promotionsAllowed;
                var loyaltyModuleMissing = draftCommand.LoyaltyPoints is not null && !loyaltyAllowed;
                if (customerPermissionMissing || customerModuleMissing || couponModuleMissing || loyaltyModuleMissing)
                {
                    // Exact actor/shift-bound receipts remain replayable after a permission or entitlement change;
                    // no new customer attachment or coupon discount may be created without current access.
                    var receipt = await _draftBills.FindDraftBillReceiptAsync(draftCommand, actor.UserId, actor.WorkSessionId);
                    if (receipt is not null) { await JsonAsync(context, 200, receipt); return; }
                    await EmptyAsync(context, customerPermissionMissing ? 401 : 403);
                    return;
                }
                var result = await _draftBills.SaveDraftBillAsync(draftCommand, actor.UserId, actor.WorkSessionId, promotionsAllowed, loyaltyAllowed);
#if DEBUG
                // Hold only the first Applied reply after the durable Server commit; receipt lookups stay available.
                if (result.Outcome == LanDraftBillOutcome.Applied && E2eLanDraftBillFault.TryConsumeAfterCommit())
                    await Task.Delay(TimeSpan.FromMinutes(5));
#endif
                await JsonAsync(context, result.Outcome switch
                {
                    LanDraftBillOutcome.Invalid => 400,
                    LanDraftBillOutcome.Conflict or LanDraftBillOutcome.VatPolicyChanged => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/draft/receipt", async context =>
            {
                var intent = await BodyAsync<LanSaveDraftBillCommand>(context);
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess,
                    requireTables: intent?.TableId is not null);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (!LanDraftBillValidation.IsValid(intent)) { await EmptyAsync(context, 400); return; }
                var receipt = await _draftBills.FindDraftBillReceiptAsync(intent!, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404);
                else await JsonAsync(context, receipt.Outcome == LanDraftBillOutcome.Invalid ? 400 : 200, receipt);
            });
        }
        if (_plainBillCreates is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/plain", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanCreatePlainBillCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await _plainBillCreates.CreatePlainBillAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanCreateBillOutcome.Invalid => 400,
                    LanCreateBillOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/plain/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanCreatePlainBillCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await _plainBillCreates.FindCommittedPlainBillAsync(command, actor.UserId, actor.WorkSessionId);
                if (result is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, result);
            });
        }
        if (_billEdits is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/quantity", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanChangeBillQuantityCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await _billEdits.ChangeQuantityAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400,
                    LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            // Timeout recovery for quantity edits: the client must be able to prove whether its own
            // command committed. The server revalidates the whole intent, not only the command ID,
            // and reauthorizes actor, shift, licence and entitlement on every lookup, including replay.
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/quantity/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                var actor = authorization.Actor;
                var intent = await BodyAsync<LanChangeBillQuantityCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (intent is null) { await EmptyAsync(context, 400); return; }
                var receipt = await _billEdits.FindQuantityReceiptAsync(intent.CommandId, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, receipt?.Command == intent ? 200 : 404, receipt);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/line-note", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanChangeBillLineNoteCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await _billEdits.ChangeLineNoteAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400,
                    LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/line-note/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var intent = await BodyAsync<LanChangeBillLineNoteCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (intent is null) { await EmptyAsync(context, 400); return; }
                var receipt = await _billEdits.FindLineNoteReceiptAsync(intent, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
            if (_billEdits is ILanBillLineOptionsStore optionsStore)
            {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/line-options", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanChangeBillLineOptionsCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await optionsStore.ChangeLineOptionsAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400,
                    LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/line-options/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var intent = await BodyAsync<LanChangeBillLineOptionsCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (intent is null) { await EmptyAsync(context, 400); return; }
                var receipt = await optionsStore.FindLineOptionsReceiptAsync(intent, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
            }
        }
        if (_billEdits is ILanBillLineAdditionStore additionStore)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/add-line", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanAddBillLineCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await additionStore.AddLineAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400,
                    LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/add-line/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanAddBillLineCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var receipt = await additionStore.FindAddLineReceiptAsync(command, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
        }
        if (_billEdits is ILanBillSplitStore splitStore)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/split", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanSplitBillCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await splitStore.SplitBillAsync(command, actor.UserId, actor.WorkSessionId);
#if DEBUG
                if (result.Outcome == LanBillEditOutcome.Applied && E2eLanSplitFault.TryConsume())
                    await Task.Delay(TimeSpan.FromMinutes(5));
#endif
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400, LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409, _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/split/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanSplitBillCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var receipt = await splitStore.FindSplitBillReceiptAsync(command, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
        }
        if (_billEdits is ILanBillMergeStore mergeStore)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/merge", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanMergeBillCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await mergeStore.MergeBillAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400, LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409, _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/merge/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanMergeBillCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var receipt = await mergeStore.FindMergeBillReceiptAsync(command, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
        }
        if (_billEdits is ILanBillTransferStore transferStore)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/transfer", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanTransferBillCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await transferStore.TransferBillAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400,
                    LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/transfer/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanTransferBillCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var receipt = await transferStore.FindTransferBillReceiptAsync(command, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
        }
        if (_billEdits is ILanVoidFinalLineStore finalLineStore)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/void-final-line", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanVoidFinalLineCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await finalLineStore.VoidFinalLineAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400,
                    LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/void-final-line/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanVoidFinalLineCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var receipt = await finalLineStore.FindVoidFinalLineReceiptAsync(command, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
        }
        if (_billEdits is ILanBillLineRemovalStore removalStore)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/remove-line", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanRemoveBillLineCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await removalStore.RemoveLineAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400,
                    LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/remove-line/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanRemoveBillLineCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var receipt = await removalStore.FindRemoveLineReceiptAsync(command, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
        }
        if (_billLocks is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/lock", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanLockBillCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await _billLocks.LockAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillLockOutcome.Invalid => 400,
                    LanBillLockOutcome.Missing => 404,
                    LanBillLockOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            // Same rule for the payment lock: a lost reply must never push the client to invent a new
            // command ID, because that could double the money-side intent.
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/lock/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout);
                var actor = authorization.Actor;
                var intent = await BodyAsync<LanLockBillCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (intent is null) { await EmptyAsync(context, 400); return; }
                var receipt = await _billLocks.FindCommittedAsync(intent.CommandId, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, receipt?.Command == intent ? 200 : 404, receipt);
            });
        }
        if (_releasePayments is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/release-payment", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanReleasePaymentCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                if (command.ExpectedTableId is not null)
                {
                    authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                    actor = authorization.Actor;
                    if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                }
                var result = await _releasePayments.ReleasePaymentAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanReleasePaymentOutcome.Invalid => 400,
                    LanReleasePaymentOutcome.Missing => 404,
                    LanReleasePaymentOutcome.Conflict or LanReleasePaymentOutcome.ChangedIntent => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/release-payment/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var intent = await BodyAsync<LanReleasePaymentCommand>(context);
                if (intent is null) { await EmptyAsync(context, 400); return; }
                if (intent.ExpectedTableId is not null)
                {
                    authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                    actor = authorization.Actor;
                    if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                }
                var receipt = await _releasePayments.FindReleasePaymentReceiptAsync(intent, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
        }
        if (_qrRecovery is not null)
        {
            // Recovery only: never creates a provider request or locally settles an order.
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/qr/recover", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await JsonAsync(context, authorization.StatusCode, new { error = "forbidden" }); return; }
                var command = await BodyAsync<LanCreateQrPaymentCommand>(context);
                if (!ValidQrIntent(command))
                { await JsonAsync(context, 400, new { error = "invalid" }); return; }
                var result = await _qrRecovery.RecoverAsync(command!, actor.UserId, actor.WorkSessionId, context.Token);
                await JsonAsync(context, result.Outcome switch
                {
                    LanQrRecoveryOutcome.Missing => 404,
                    LanQrRecoveryOutcome.Conflict => 409,
                    LanQrRecoveryOutcome.Unknown => 503,
                    _ => 200
                }, LanQrRecoveryResponse.FromResult(result));
            });
        }
        if (_qrPayments is not null)
        {
            // Explicit order settlement, separate from query-only provider observation.
            // Optional prototype only; production DI and operator capability remain disabled.
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/qr/settle", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanCreateQrPaymentCommand>(context);
                if (!ValidQrIntent(command)) { await EmptyAsync(context, 400); return; }
                var result = LanQrSettlementResponse.FromResult(await _qrPayments.SettleQrAsync(command!, actor.UserId, actor.WorkSessionId));
                await JsonAsync(context, result.Outcome switch
                {
                    LanQrSettlementOutcome.Applied or LanQrSettlementOutcome.Replayed => 200,
                    LanQrSettlementOutcome.Missing => 404,
                    LanQrSettlementOutcome.Conflict => 409,
                    LanQrSettlementOutcome.Invalid => 400,
                    _ => 503
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/qr/settle/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanCreateQrPaymentCommand>(context);
                if (!ValidQrIntent(command)) { await EmptyAsync(context, 400); return; }
                var receipt = await _qrPayments.FindQrSettlementAsync(command!, actor.UserId, actor.WorkSessionId);
                if (receipt is null) { await EmptyAsync(context, 404); return; }
                await JsonAsync(context, 200, LanQrSettlementResponse.FromResult(receipt));
            });
        }
        if (_cashPayments is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/cash", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanCashPaymentCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await _cashPayments.PayCashAsync(command, actor.UserId, actor.DisplayName, actor.WorkSessionId);
#if DEBUG
                if (E2eLanCashFault.TryConsumeDropAfterCommit(command.CommandId, out var delay))
                {
                    await Task.Delay(delay, context.Token);
                    return;
                }
#endif
                await JsonAsync(context, result.Outcome switch
                {
                    LanCashPaymentOutcome.Invalid => 400,
                    LanCashPaymentOutcome.Missing => 404,
                    LanCashPaymentOutcome.Conflict or LanCashPaymentOutcome.ChangedIntent => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/cash/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                var actor = authorization.Actor;
                var intent = await BodyAsync<LanCashPaymentCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (intent is null) { await EmptyAsync(context, 400); return; }
                var result = await _cashPayments.FindCashPaymentAsync(intent, actor.UserId, actor.WorkSessionId);
                if (result is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, result);
            });
        }
        if (_cashPayments is ILanCheckoutPaymentStore checkoutPayments)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/checkout", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanCheckoutPaymentCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await checkoutPayments.PayCheckoutAsync(command, actor.UserId, actor.DisplayName, actor.WorkSessionId);
#if DEBUG
                // Fault only after a real commit; receipt requests remain unaffected.
                if (result.Outcome == LanCashPaymentOutcome.Applied && E2eLanCheckoutFault.TryConsume())
                    await Task.Delay(TimeSpan.FromMinutes(5));
#endif
                await JsonAsync(context, result.Outcome switch
                {
                    LanCashPaymentOutcome.Invalid => 400,
                    LanCashPaymentOutcome.Missing => 404,
                    LanCashPaymentOutcome.Conflict or LanCashPaymentOutcome.ChangedIntent => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/checkout/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanCheckoutPaymentCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await checkoutPayments.FindCheckoutPaymentAsync(command, actor.UserId, actor.WorkSessionId);
                if (result is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, result);
            });
        }
        if (_tableCommands is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/tables/mark-clean", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.DiningManage, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanCleanTableCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await _tableCommands.MarkCleanAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanCommandOutcome.Invalid => 400,
                    LanCommandOutcome.Missing => 404,
                    LanCommandOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/tables/mark-clean/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.DiningManage, requireTables: true);
                var actor = authorization.Actor;
                var intent = await BodyAsync<LanCleanTableCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (intent is null) { await EmptyAsync(context, 400); return; }
                var receipt = await _tableCommands.FindCommittedAsync(intent.CommandId, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, receipt?.Command == intent ? 200 : 404, receipt);
            });
        }
        RegisterCheckoutPreparationRoutes(server);
        RegisterPreparedSettlementRoutes(server);
        RegisterPreparedDepositRoutes(server);
        RegisterSessionQrRoutes(server);
        // The pairing server needs the host's own identity up front: a join request is what raises the operator's
        // prompt, so nothing has to be armed in advance any more.
        Pairing.Configure(Origin.AbsoluteUri, CertificateSha256);
        RegisterPairingRoutes(server);
    }
}

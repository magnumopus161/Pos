using System.Reflection;
using System.Text.Json;
using Pos.Core;

namespace Pos.Uno.Tests.Migrated;

public sealed class LanDraftBillWorkflowTests
{
    private static LanSaveDraftBillCommand Command() => new(Guid.NewGuid(), [new("tea", 2, [], "ít đá")]);
    private static LanDraftBillResult Committed() => new(LanDraftBillOutcome.Applied, "bill", "ORD-1", 1, 40_000m, .08m);
    private static string Json(LanSaveDraftBillCommand c) => JsonSerializer.Serialize(c);
    private sealed class Fixture : IDisposable
    {
        public readonly SessionProxy Session;
        public readonly BusinessProxy Business;
        public readonly Storage Store = new();
        public readonly LanDraftBillWorkflow Workflow;
        public Fixture()
        {
            var session = DispatchProxy.Create<IPosSession, SessionProxy>(); Session = (SessionProxy)(object)session;
            var business = DispatchProxy.Create<ILanBusinessClient, BusinessProxy>(); Business = (BusinessProxy)(object)business;
            Workflow = new(business, Store, session);
        }
        public void Dispose() => Workflow.Dispose();
    }

    [Fact]
    public async Task Save_waits_for_durable_storage_then_lookup_then_POST_and_ack_is_explicit()
    {
        using var f = new Fixture(); var command = Command();
        var saved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Store.SaveGate = saved.Task; f.Business.Result = Committed();
        var task = f.Workflow.SaveAsync(command);
        Assert.Equal(0, f.Business.Posts); Assert.Equal(0, f.Business.Lookups);
        saved.SetResult();
        Assert.Equal(LanDraftBillWorkflowState.Committed, (await task).State);
        Assert.Equal(1, f.Business.Lookups); Assert.Equal(1, f.Business.Posts);
        Assert.NotNull(f.Store.Pending); Assert.Equal(0, f.Store.Clears);
        Assert.False(await f.Workflow.AcknowledgeCommittedAsync(Guid.NewGuid()));
        Assert.True(await f.Workflow.AcknowledgeCommittedAsync(command.CommandId)); Assert.Null(f.Store.Pending);
    }

    [Fact]
    public async Task Storage_failure_prevents_network_and_does_not_clear()
    {
        using var f = new Fixture(); f.Store.FailSave = true;
        Assert.Equal(LanDraftBillWorkflowState.Unknown, (await f.Workflow.SaveAsync(Command())).State);
        Assert.Equal(0, f.Business.Posts); Assert.Equal(0, f.Business.Lookups); Assert.Equal(0, f.Store.Clears);
    }

    [Fact]
    public async Task Unknown_recovery_never_posts_and_explicit_retry_uses_same_UUID()
    {
        using var f = new Fixture(); var command = Command();
        var unknown = await f.Workflow.SaveAsync(command);
        Assert.Equal(LanDraftBillWorkflowState.Unknown, unknown.State);
        Assert.StartsWith("Chưa rõ kết quả lưu bill.", unknown.Message);
        var recovery = await f.Workflow.RecoverAsync();
        Assert.Equal(LanDraftBillWorkflowState.Unknown, recovery.State);
        Assert.StartsWith("Chưa rõ kết quả lưu bill.", recovery.Message);
        Assert.Equal(1, f.Business.Posts);
        f.Business.Result = Committed();
        Assert.Equal(LanDraftBillWorkflowState.Committed, (await f.Workflow.SaveAsync(command)).State);
        Assert.Equal(new[] { command.CommandId, command.CommandId }, f.Business.PostedIds);
        Assert.Equal(3, f.Business.Lookups); Assert.Equal(0, f.Store.Clears);
    }

    [Fact]
    public async Task Restart_recovers_receipt_without_POST_and_can_ack_after_hydration()
    {
        using var f = new Fixture(); var command = Command();
        await f.Workflow.SaveAsync(command); f.Business.Receipt = Committed() with { Outcome = LanDraftBillOutcome.Replayed };
        var session = DispatchProxy.Create<IPosSession, SessionProxy>();
        var business = DispatchProxy.Create<ILanBusinessClient, BusinessProxy>();
        var proxy = (BusinessProxy)(object)business; proxy.Receipt = f.Business.Receipt;
        using var restarted = new LanDraftBillWorkflow(business, f.Store, session);
        Assert.Equal(LanDraftBillWorkflowState.Committed, (await restarted.RecoverAsync()).State);
        Assert.Equal(0, proxy.Posts); Assert.True(await restarted.AcknowledgeCommittedAsync(command.CommandId));
    }

    [Fact]
    public async Task Different_pending_intent_blocks_and_structural_equal_lists_are_accepted()
    {
        using var f = new Fixture(); var command = Command(); await f.Workflow.SaveAsync(command);
        Assert.Equal(LanDraftBillWorkflowState.Blocked, (await f.Workflow.SaveAsync(command with { CommandId = Guid.NewGuid() })).State);
        Assert.Equal(LanDraftBillWorkflowState.Blocked, (await f.Workflow.SaveAsync(command with { Lines = [new("tea", 3, [])] })).State);
        Assert.Equal(LanDraftBillWorkflowState.Unknown, (await f.Workflow.SaveAsync(JsonSerializer.Deserialize<LanSaveDraftBillCommand>(Json(command))!)).State);
        Assert.Equal(2, f.Business.Posts); Assert.Equal(0, f.Store.Clears);
    }

    [Fact]
    public async Task Actor_switch_during_lookup_prevents_POST_and_actor_switch_during_POST_prevents_ack()
    {
        using var f = new Fixture(); f.Business.OnLookup = () => f.Session.Switch();
        Assert.Equal(LanDraftBillWorkflowState.Blocked, (await f.Workflow.SaveAsync(Command())).State);
        Assert.Equal(0, f.Business.Posts); Assert.Equal(0, f.Store.Clears);
        using var second = new Fixture(); var command = Command(); second.Business.Result = Committed();
        second.Business.OnPost = () => second.Session.Switch();
        Assert.Equal(LanDraftBillWorkflowState.Blocked, (await second.Workflow.SaveAsync(command)).State);
        Assert.False(await second.Workflow.AcknowledgeCommittedAsync(command.CommandId)); Assert.Equal(0, second.Store.Clears);
    }

    [Fact]
    public async Task Intent_mutation_during_lookup_blocks_POST_and_after_commit_blocks_ack()
    {
        using var f = new Fixture(); var command = Command();
        f.Business.OnLookup = () => f.Store.Pending = command with { CommandId = Guid.NewGuid() };
        Assert.Equal(LanDraftBillWorkflowState.Blocked, (await f.Workflow.SaveAsync(command)).State); Assert.Equal(0, f.Business.Posts);
        using var second = new Fixture(); second.Business.Result = Committed(); await second.Workflow.SaveAsync(command);
        second.Store.Pending = command with { Lines = [new("tea", 3, [])] };
        Assert.False(await second.Workflow.AcknowledgeCommittedAsync(command.CommandId)); Assert.Equal(0, second.Store.Clears);
    }

    [Theory]
    [InlineData("bill")] [InlineData("code")] [InlineData("revision")] [InlineData("total")] [InlineData("vat")] [InlineData("outcome")]
    public async Task Wrong_receipt_shape_is_not_commit_proof(string shape)
    {
        using var f = new Fixture(); var command = Command(); var receipt = Committed();
        f.Business.Result = shape switch { "bill" => receipt with { BillId = " " }, "code" => receipt with { OrderCode = null },
            "revision" => receipt with { Revision = 2 }, "total" => receipt with { Total = -1 },
            "vat" => receipt with { VatRate = 2 }, _ => receipt with { Outcome = (LanDraftBillOutcome)99 } };
        Assert.Equal(LanDraftBillWorkflowState.Unknown, (await f.Workflow.SaveAsync(command)).State);
        Assert.False(await f.Workflow.AcknowledgeCommittedAsync(command.CommandId)); Assert.NotNull(f.Store.Pending);
    }

    [Theory]
    [InlineData(LanDraftBillOutcome.Invalid)] [InlineData(LanDraftBillOutcome.Conflict)]
    public async Task Rejection_never_clears_pending(LanDraftBillOutcome outcome)
    {
        using var f = new Fixture(); var command = Command(); f.Business.Result = new(outcome);
        Assert.Equal(LanDraftBillWorkflowState.Rejected, (await f.Workflow.SaveAsync(command)).State);
        Assert.NotNull(f.Store.Pending); Assert.False(await f.Workflow.AcknowledgeCommittedAsync(command.CommandId));
    }

    [Fact]
    public async Task Clear_failure_retains_proof_for_ack_retry_and_never_reposts()
    {
        using var f = new Fixture(); var command = Command(); f.Business.Result = Committed(); await f.Workflow.SaveAsync(command);
        f.Store.FailClear = true; Assert.False(await f.Workflow.AcknowledgeCommittedAsync(command.CommandId)); Assert.NotNull(f.Store.Pending);
        f.Store.FailClear = false; Assert.True(await f.Workflow.AcknowledgeCommittedAsync(command.CommandId)); Assert.Equal(1, f.Business.Posts);
    }

    [Fact]
    public async Task Caller_lists_are_frozen_before_storage_await()
    {
        using var f = new Fixture(); var lines = new List<LanDraftBillLine> { new("tea", 2, []) };
        var command = new LanSaveDraftBillCommand(Guid.NewGuid(), lines); var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Store.SaveGate = gate.Task; var task = f.Workflow.SaveAsync(command); lines.Clear(); gate.SetResult(); await task;
        Assert.Single(f.Store.Pending!.Lines); Assert.Single(f.Business.LastPost!.Lines);
    }

    [Fact]
    public async Task Missing_permission_and_invalid_command_never_persist_or_POST()
    {
        using var f = new Fixture(); f.Session.Allowed = false;
        Assert.Equal(LanDraftBillWorkflowState.Blocked, (await f.Workflow.SaveAsync(Command())).State);
        Assert.Null(f.Store.Pending); Assert.Equal(0, f.Business.Posts);
        f.Session.Allowed = true;
        Assert.Equal(LanDraftBillWorkflowState.Rejected, (await f.Workflow.SaveAsync(Command() with { CommandId = Guid.Empty })).State);
        Assert.Equal(0, f.Business.Posts);
    }

    [Fact]
    public async Task Concurrent_different_commands_cannot_replace_the_first_pending_intent()
    {
        using var f = new Fixture(); var first = Command(); var second = Command();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); f.Store.SaveGate = gate.Task;
        var one = f.Workflow.SaveAsync(first); var two = f.Workflow.SaveAsync(second);
        gate.SetResult();
        Assert.Equal(LanDraftBillWorkflowState.Unknown, (await one).State);
        Assert.Equal(LanDraftBillWorkflowState.Blocked, (await two).State);
        Assert.Equal(first.CommandId, f.Store.Pending!.CommandId); Assert.Equal(1, f.Business.Posts);
    }

    [Fact]
    public async Task Lookup_of_committed_intent_prevents_repost_even_on_explicit_save_retry()
    {
        using var f = new Fixture(); var command = Command(); f.Business.Receipt = Committed() with { Outcome = LanDraftBillOutcome.Replayed };
        Assert.Equal(LanDraftBillWorkflowState.Committed, (await f.Workflow.SaveAsync(command)).State);
        Assert.Equal(0, f.Business.Posts); Assert.NotNull(f.Store.Pending);
        f.Session.Switch(); Assert.False(await f.Workflow.AcknowledgeCommittedAsync(command.CommandId)); Assert.Equal(0, f.Store.Clears);
    }

    public class BusinessProxy : DispatchProxy
    {
        public int Posts, Lookups; public List<Guid> PostedIds = [];
        public LanSaveDraftBillCommand? LastPost; public LanDraftBillResult? Result, Receipt;
        public Action? OnLookup, OnPost;
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name == nameof(ILanBusinessClient.SaveDraftBillAsync))
            { Posts++; LastPost = (LanSaveDraftBillCommand)args![0]!; PostedIds.Add(LastPost.CommandId); OnPost?.Invoke(); return Task.FromResult(Result); }
            if (method.Name == nameof(ILanBusinessClient.FindDraftBillReceiptAsync))
            { Lookups++; OnLookup?.Invoke(); return Task.FromResult(Receipt); }
            throw new NotSupportedException(method.Name);
        }
    }
    public class SessionProxy : DispatchProxy
    {
        private Action? _changed; public string Actor = "actor"; public bool Allowed = true;
        public void Switch() { Actor = "other"; _changed?.Invoke(); }
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            var now = DateTimeOffset.UtcNow;
            return method!.Name switch
            {
                "get_User" => new UserAccount(Actor, Actor, Actor.ToUpperInvariant(), Actor, UserRole.Administrator,
                    "hash", PermissionClaimCatalog.EveryPermission, true, now, now),
                "get_WorkSession" => new WorkSession("shift", Actor, Actor, UserRole.Administrator, DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now),
                "get_IsAuthenticated" or "get_HasOpenShift" => true,
                nameof(IPosSession.HasPermission) => Allowed,
                nameof(IPosSession.RefreshAsync) => Task.CompletedTask,
                "add_Changed" => Add((Action)args![0]!), "remove_Changed" => Remove((Action)args![0]!),
                _ => throw new NotSupportedException(method.Name)
            };
        }
        private object? Add(Action a) { _changed += a; return null; }
        private object? Remove(Action a) { _changed -= a; return null; }
    }
    private sealed class Storage : ILanDraftBillIntentStore
    {
        public LanSaveDraftBillCommand? Pending; public bool FailSave, FailClear; public Task? SaveGate; public int Clears;
        public async Task SavePendingDraftBillAsync(LanSaveDraftBillCommand command, string actorId, string shiftId, CancellationToken cancellationToken = default)
        { if (FailSave) throw new IOException(); if (SaveGate is not null) await SaveGate; Pending = JsonSerializer.Deserialize<LanSaveDraftBillCommand>(Json(command)); }
        public Task<LanDraftBillIntentLoadResult> LoadPendingDraftBillAsync(string actorId, string shiftId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Pending is null ? LanDraftBillIntentLoadResult.None() : LanDraftBillIntentLoadResult.Restored(Pending));
        public Task ClearPendingDraftBillAsync(Guid commandId, string actorId, string shiftId, CancellationToken cancellationToken = default)
        { if (FailClear) throw new IOException(); Clears++; if (Pending?.CommandId == commandId) Pending = null; return Task.CompletedTask; }
    }
}
using Pos.Core;

namespace Pos.Uno.Tests.Migrated;

internal sealed class PrinterFake : IReceiptPrinter
{
    public int CallCount { get; private set; }
    public Exception? Failure { get; set; }
    public TaskCompletionSource? Gate { get; set; }
    public TaskCompletionSource Started { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task PrintAsync(Order order)
    {
        CallCount++;
        Started.TrySetResult();
        if (Failure is not null) throw Failure;
        if (Gate is not null) await Gate.Task;
    }
}

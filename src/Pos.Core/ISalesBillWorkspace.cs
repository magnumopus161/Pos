namespace Pos.Core;

/// <summary>
/// Shared sales-page persistence boundary. Implementations must return an authoritative bill,
/// not manufacture one from caller totals. A transport failure is unresolved and must leave
/// the current cart/intent intact. Local and pinned remote adapters implement the same contract.
/// </summary>
public interface ISalesBillWorkspace
{
    Task<OpenBill?> SaveCurrentAsync();
}

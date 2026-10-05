namespace Pos.Core;

/// <summary>IDs only on the wire. Labels and prices come from the server catalogue.</summary>
public sealed record LanBillOptionSelection(string GroupId, string ValueId);

public sealed record LanChangeBillLineOptionsCommand(Guid CommandId, string BillId, int ExpectedRevision,
    int LineIndex, string ExpectedLineFingerprint, IReadOnlyList<LanBillOptionSelection> Selections);

public sealed record LanChangeBillLineOptionsReceipt(LanChangeBillLineOptionsCommand Command, int ResultRevision);

public interface ILanBillLineOptionsStore
{
    Task<LanBillEditResult> ChangeLineOptionsAsync(LanChangeBillLineOptionsCommand command, string actorId, string shiftId);
    Task<LanChangeBillLineOptionsReceipt?> FindLineOptionsReceiptAsync(LanChangeBillLineOptionsCommand command, string actorId, string shiftId);
}

public static class LanBillOptionSelectionResolver
{
    public static IReadOnlyList<CartSelectedOption>? Resolve(string productId,
        IReadOnlyList<ProductOptionAssignment> assignments, IReadOnlyList<MenuOptionGroup> groups,
        IReadOnlyList<LanBillOptionSelection>? selections)
    {
        if (selections is null || selections.Count > 64 ||
            selections.Any(selection => selection is null || string.IsNullOrWhiteSpace(selection.GroupId) ||
                string.IsNullOrWhiteSpace(selection.ValueId)) ||
            selections.Distinct().Count() != selections.Count) return null;

        var assigned = assignments.Where(assignment => assignment.ProductId == productId).ToArray();
        if (assigned.Select(assignment => assignment.OptionGroupId).Distinct().Count() != assigned.Length ||
            selections.Any(selection => !assigned.Any(assignment => assignment.OptionGroupId == selection.GroupId)))
            return null;

        var resolved = new List<CartSelectedOption>();
        foreach (var assignment in assigned.OrderBy(assignment => assignment.SortOrder))
        {
            var matches = groups.Where(group => group.Id == assignment.OptionGroupId).ToArray();
            if (matches.Length != 1) return null;
            var group = matches[0];
            if (!group.IsAvailable || group.IsArchived || group.MinSelections < 0 ||
                group.MaxSelections < group.MinSelections || group.MaxSelections < 1 ||
                !Enum.IsDefined(group.Mode)) return null;
            var chosen = selections.Where(selection => selection.GroupId == group.Id).ToArray();
            var minimum = assignment.IsRequired ? Math.Max(1, group.MinSelections) : 0;
            var maximum = group.Mode == OptionSelectionMode.Single ? Math.Min(1, group.MaxSelections) : group.MaxSelections;
            if (chosen.Length < minimum || chosen.Length > maximum) return null;
            foreach (var selection in chosen.OrderBy(selection => selection.ValueId, StringComparer.Ordinal))
            {
                var values = group.Values.Where(value => value.Id == selection.ValueId).ToArray();
                if (values.Length != 1 || !values[0].IsAvailable || values[0].IsArchived) return null;
                var value = values[0];
                resolved.Add(new CartSelectedOption(group.Id, group.Label, value.Id, value.Label, value.PriceAdjustment));
            }
        }
        return resolved;
    }
}

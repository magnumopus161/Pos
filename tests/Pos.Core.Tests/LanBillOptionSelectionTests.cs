using Pos.Core;
using Xunit;

namespace Pos.Core.Tests;

public sealed class LanBillOptionSelectionTests
{
    private static readonly ProductOptionAssignment[] Assignments = [new("tea", "size", 0, true)];
    private static readonly MenuOptionGroup[] Groups =
    [new("size", "Size", OptionSelectionMode.Single, 0, 1, 0,
        Values: [new("large", "Large", 5000m, 0), new("small", "Small", 0m, 1)])];

    [Fact]
    public void Resolves_labels_and_prices_only_from_authoritative_catalogue()
    {
        var result = LanBillOptionSelectionResolver.Resolve("tea", Assignments, Groups, [new("size", "large")]);
        var option = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<CartSelectedOption>>(result));
        Assert.Equal("Large", option.ValueLabel);
        Assert.Equal(5000m, option.PriceAdjustment);
    }

    [Fact]
    public void Rejects_missing_required_duplicate_unknown_and_excess_selections()
    {
        Assert.Null(LanBillOptionSelectionResolver.Resolve("tea", Assignments, Groups, []));
        Assert.Null(LanBillOptionSelectionResolver.Resolve("tea", Assignments, Groups,
            [new("size", "large"), new("size", "large")]));
        Assert.Null(LanBillOptionSelectionResolver.Resolve("tea", Assignments, Groups, [new("other", "large")]));
        Assert.Null(LanBillOptionSelectionResolver.Resolve("tea", Assignments, Groups,
            [new("size", "large"), new("size", "small")]));
    }

    [Fact]
    public void Optional_assignment_can_be_cleared_even_when_group_has_positive_minimum()
    {
        Assert.Empty(LanBillOptionSelectionResolver.Resolve("tea", [new("tea", "size", 0, false)],
            [Groups[0] with { MinSelections = 1 }], [])!);
        Assert.Null(LanBillOptionSelectionResolver.Resolve("tea", Assignments,
            [Groups[0] with { MinSelections = 1 }], []));
    }

    [Fact]
    public void Rejects_unavailable_group_or_value()
    {
        Assert.Null(LanBillOptionSelectionResolver.Resolve("tea", Assignments,
            [Groups[0] with { IsArchived = true }], [new("size", "large")]));
        Assert.Null(LanBillOptionSelectionResolver.Resolve("tea", Assignments,
            [Groups[0] with { Values = [Groups[0].Values[0] with { IsAvailable = false }] }],
            [new("size", "large")]));
    }
}

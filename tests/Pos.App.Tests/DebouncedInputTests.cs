using Bunit;
using Pos.App.Components;

namespace Pos.App.Tests;

public sealed class DebouncedInputTests : BunitContext
{
    [Fact]
    public async Task Publishes_only_latest_value_after_configured_delay_without_enter_or_blur()
    {
        var published = new List<string?>();
        var cut = Render<DebouncedInput>(parameters => parameters
            .Add(component => component.Delay, 80)
            .Add(component => component.ValueChanged, value => published.Add(value)));
        var input = cut.Find("input");

        input.Input("vai");
        Assert.Empty(published);
        input.Input("vai trò");
        Assert.Empty(published);

        await Task.Delay(250);
        Assert.Equal(["vai trò"], published);
    }
}

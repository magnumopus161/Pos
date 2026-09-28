using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorHybrid.TitleBarKit;

// Android has no desktop window chrome. Keep the shared Routes markup without
// linking the Windows-only TitleBarKit assembly into the Android application.
public sealed class HybridWindowFrame : ComponentBase
{
    [Parameter] public string? Title { get; set; }
    [Parameter] public RenderFragment? Icon { get; set; }
    [Parameter] public RenderFragment? ChildContent { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder) =>
        builder.AddContent(0, ChildContent);
}

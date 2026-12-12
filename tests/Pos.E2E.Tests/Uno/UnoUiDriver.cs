using System.Diagnostics;
using System.Windows.Automation;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests.Uno;

/// <summary>Resilient UIAutomation helper for driving Pos.Uno Skia Desktop XAML screens.</summary>
public sealed class UnoUiDriver
{
    private readonly AutomationElement _root;
    private readonly Process _process;

    public UnoUiDriver(AutomationElement root, Process process)
    {
        _root = root;
        _process = process;
    }

    public IReadOnlyList<string> GetAllTexts()
    {
        var results = new List<string>();
        try
        {
            // Navigation entries are ListItems in this shell, so include their automation names; action
            // buttons stay out of this list so "must not show X" assertions still mean page content.
            var cond = new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem));
            var nodes = _root.FindAll(TreeScope.Descendants, cond);
            foreach (AutomationElement node in nodes)
            {
                try
                {
                    var name = node.Current.Name;
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        results.Add(name);
                    }
                }
                catch
                {
                    // Transient ElementNotAvailableException during page swaps is expected.
                }
            }
        }
        catch
        {
            // Ignore transient UIA tree teardown while navigating.
        }
        return results;
    }

    /// <summary>
    /// Visible scrollbar summary. <c>MaxStacked</c> is the largest number of vertical bars sharing one screen column:
    /// a second bar in the same column means two nested scrollers, while the navigation pane legitimately owns a bar
    /// of its own in a different column.
    /// </summary>
    public (int Vertical, int Horizontal, int MaxStacked, string Detail) GetVisibleScrollbars()
    {
        var vertical = 0;
        var horizontal = 0;
        var columns = new List<double>();
        var detail = new List<string>();
        try
        {
            var bars = _root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ScrollBar));
            foreach (AutomationElement bar in bars)
            {
                try
                {
                    var bounds = bar.Current.BoundingRectangle;
                    if (bar.Current.IsOffscreen || bounds.Width <= 0 || bounds.Height <= 0)
                    {
                        continue;
                    }

                    if (bounds.Height >= bounds.Width)
                    {
                        vertical++;
                        columns.Add(bounds.X);
                    }
                    else
                    {
                        horizontal++;
                    }

                    detail.Add($"{bar.Current.Name} {bounds.Width:0}x{bounds.Height:0} @{bounds.X:0},{bounds.Y:0}");
                }
                catch
                {
                    // Transient teardown while a page swaps.
                }
            }
        }
        catch
        {
            // Ignore UIA teardown.
        }

        var maxStacked = columns.Count == 0
            ? 0
            : columns.GroupBy(x => Math.Round(x / 8d)).Max(g => g.Count());
        return (vertical, horizontal, maxStacked, string.Join(" | ", detail));
    }

    /// <summary>
    /// Scrollbars appear a beat after the page measures itself, and the shell animates its pane in. Polls until two
    /// consecutive samples agree so the assertion is not racing the layout pass.
    /// </summary>
    public async Task<(int Vertical, int Horizontal, int MaxStacked, string Detail)> WaitForStableScrollbarsAsync(int timeoutMs = 5_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        var previous = GetVisibleScrollbars();
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(200).ConfigureAwait(false);
            var current = GetVisibleScrollbars();
            if (current == previous)
            {
                return current;
            }

            previous = current;
        }

        return previous;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, System.UIntPtr extra);

    private const uint MouseLeftDown = 0x0002;
    private const uint MouseLeftUp = 0x0004;

    /// <summary>
    /// A real mouse click at the element's centre. Uno's Skia ComboBox does not raise SelectionChanged for
    /// UIA selection patterns, so opening the popup and clicking the item is the only faithful interaction.
    /// </summary>
    public bool ClickElementCenter(AutomationElement element)
    {
        try
        {
            var rect = element.Current.BoundingRectangle;
            if (rect.Width <= 0 || rect.Height <= 0)
            {
                return false;
            }

            var x = (int)(rect.X + rect.Width / 2);
            var y = (int)(rect.Y + rect.Height / 2);
            if (!SetCursorPos(x, y))
            {
                return false;
            }

            Thread.Sleep(120);
            mouse_event(MouseLeftDown, 0, 0, 0, System.UIntPtr.Zero);
            Thread.Sleep(60);
            mouse_event(MouseLeftUp, 0, 0, 0, System.UIntPtr.Zero);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Opens a collapsed ComboBox with a real click (by XAML name).</summary>
    public async Task OpenComboBoxByAutomationIdAsync(string automationId, CancellationToken ct = default)
    {
        var combo = FindByAutomationId(automationId) ?? throw new AssertionException($"ComboBox '{automationId}' not found.");
        if (!ClickElementCenter(combo))
        {
            throw new AssertionException($"Could not click ComboBox '{automationId}' at its centre.");
        }

        await Task.Delay(400, ct);
    }

    /// <summary>
    /// Picks a dropdown item with a real mouse click when pointer input is available, falling back to UIA
    /// ExpandCollapse + SelectionItem/Invoke when the Windows session has no interactive pointer (e.g. locked screen).
    /// </summary>
    public async Task ChooseComboBoxItemAsync(string automationId, string itemNeedle, int attempts = 3, CancellationToken ct = default)
    {
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            var combo = FindByAutomationId(automationId) ?? throw new AssertionException($"ComboBox '{automationId}' not found.");
            if (!ClickElementCenter(combo))
            {
                await SelectComboBoxByAutomationIdAsync(automationId, itemNeedle, ct: ct);
                return;
            }

            await Task.Delay(400, ct);

            var items = _root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
            AutomationElement? target = null;
            foreach (AutomationElement item in items)
            {
                try
                {
                    if (item.Current.Name?.Contains(itemNeedle, StringComparison.OrdinalIgnoreCase) == true && !item.Current.IsOffscreen)
                    {
                        target = item;
                        break;
                    }
                }
                catch
                {
                    // Unmounted while enumerating.
                }
            }

            if (target is not null && !ClickElementCenter(target))
            {
                await SelectComboBoxByAutomationIdAsync(automationId, itemNeedle, ct: ct);
                return;
            }

            if (target is not null)
            {
                await Task.Delay(450, ct);
                if (GetComboBoxSelectionName(automationId).Contains(itemNeedle, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            await Task.Delay(300, ct);
        }

        Assert.Fail($"ComboBox '{automationId}' never showed '{itemNeedle}' (currently '{GetComboBoxSelectionName(automationId)}'). {DescribeClickables()}");
    }

    private AutomationElement? FindByAutomationId(string automationId)
    {
        try
        {
            return _root.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Sets a ComboBox by its XAML name (AutomationId), which is stable across page layouts.</summary>
    public async Task SelectComboBoxByAutomationIdAsync(string automationId, string itemNeedle, int timeoutMs = 10_000, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            var combo = FindByAutomationId(automationId);
            if (combo is not null)
            {
                try
                {
                    if (combo.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expObj) && expObj is ExpandCollapsePattern expand)
                    {
                        expand.Expand();
                    }
                }
                catch
                {
                    // Popup may not be expandable yet.
                }

                await Task.Delay(350, ct);
                var items = _root.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
                foreach (AutomationElement item in items)
                {
                    if (item.Current.Name?.Contains(itemNeedle, StringComparison.OrdinalIgnoreCase) != true)
                    {
                        continue;
                    }

                    try
                    {
                        if (item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var selObj) && selObj is SelectionItemPattern selection)
                        {
                            selection.Select();
                        }
                        else if (item.TryGetCurrentPattern(InvokePattern.Pattern, out var invObj) && invObj is InvokePattern invoke)
                        {
                            invoke.Invoke();
                        }
                        else
                        {
                            item.SetFocus();
                        }
                    }
                    catch
                    {
                        // Retry on the next loop.
                    }

                    await Task.Delay(400, ct);
                    if (ComboBoxShowsSelection(combo, itemNeedle))
                    {
                        try
                        {
                            if (combo.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var colObj) && colObj is ExpandCollapsePattern collapse)
                            {
                                collapse.Collapse();
                            }
                        }
                        catch
                        {
                            // Already collapsed.
                        }
                        return;
                    }
                }
            }

            await Task.Delay(250, ct);
        }

        Assert.Fail($"ComboBox '{automationId}' never showed '{itemNeedle}'. {DescribeClickables()}");
    }

    /// <summary>Reads the selected item name of a ComboBox (empty when nothing is selected).</summary>
    public string GetComboBoxSelectionName(string automationId)
    {
        var combo = FindByAutomationId(automationId);
        if (combo is null)
        {
            return "<no combo>";
        }

        try
        {
            if (combo.TryGetCurrentPattern(SelectionPattern.Pattern, out var patternObj) && patternObj is SelectionPattern pattern)
            {
                var selected = pattern.Current.GetSelection();
                if (selected.Length > 0)
                {
                    return selected[0].Current.Name ?? string.Empty;
                }
            }

            if (combo.TryGetCurrentPattern(ValuePattern.Pattern, out var valueObj) && valueObj is ValuePattern value)
            {
                return value.Current.Value ?? string.Empty;
            }
        }
        catch
        {
            // Unreadable selection.
        }

        return string.Empty;
    }

    /// <summary>Sets a text field by its XAML name (AutomationId).</summary>
    public async Task SetEditValueByAutomationIdAsync(string automationId, string value, int timeoutMs = 8_000, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            var element = FindByAutomationId(automationId);
            if (element is not null)
            {
                try
                {
                    if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var patternObj) && patternObj is ValuePattern valuePattern)
                    {
                        valuePattern.SetValue(value);
                        await Task.Delay(250, ct);
                        return;
                    }
                }
                catch
                {
                    // Retry.
                }
            }

            await Task.Delay(200, ct);
        }

        Assert.Fail($"Text field '{automationId}' not found within {timeoutMs}ms. {DescribeClickables()}");
    }

    /// <summary>
    /// Combos on the currently visible section only. Settings keeps every section's controls in the tree,
    /// so an index into all combos picks a collapsed control and the interaction silently does nothing.
    /// </summary>
    public IReadOnlyList<AutomationElement> GetVisibleComboBoxes()
    {
        var condition = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox);
        var all = _root.FindAll(TreeScope.Descendants, condition);
        var visible = new List<AutomationElement>();
        foreach (AutomationElement combo in all)
        {
            try
            {
                var rect = combo.Current.BoundingRectangle;
                if (!combo.Current.IsOffscreen && rect.Width > 0 && rect.Height > 0)
                {
                    visible.Add(combo);
                }
            }
            catch
            {
                // Element unmounted.
            }
        }

        return visible;
    }

    public async Task SelectVisibleComboBoxItemAsync(int visibleIndex, string itemNeedle, int timeoutMs = 10_000, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            var combos = GetVisibleComboBoxes();
            if (visibleIndex < combos.Count)
            {
                var combo = combos[visibleIndex];
                try
                {
                    if (combo.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expObj) && expObj is ExpandCollapsePattern expand)
                    {
                        expand.Expand();
                    }
                }
                catch
                {
                    // Fall back to the item search below.
                }

                await Task.Delay(350, ct);

                var items = _root.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
                foreach (AutomationElement item in items)
                {
                    if (item.Current.Name?.Contains(itemNeedle, StringComparison.OrdinalIgnoreCase) != true)
                    {
                        continue;
                    }

                    try
                    {
                        if (item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var selObj) && selObj is SelectionItemPattern selection)
                        {
                            selection.Select();
                        }
                        else
                        {
                            item.SetFocus();
                        }
                    }
                    catch
                    {
                        // Keep trying until the timeout.
                    }

                    await Task.Delay(400, ct);
                    if (ComboBoxShowsSelection(combo, itemNeedle))
                    {
                        return;
                    }
                }
            }

            await Task.Delay(250, ct);
        }

        Assert.Fail($"Visible ComboBox #{visibleIndex} never showed '{itemNeedle}'. {DescribeClickables()}");
    }

    public IReadOnlyList<AutomationElement> GetEdits()
    {
        var list = new List<AutomationElement>();
        try
        {
            var cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit);
            var nodes = _root.FindAll(TreeScope.Descendants, cond);
            foreach (AutomationElement node in nodes)
            {
                list.Add(node);
            }
        }
        catch
        {
            // Ignore transient UIA tree teardown.
        }
        return list;
    }

    public async Task<IReadOnlyList<string>> WaitForTextAsync(string needle, int timeoutMs = 10_000, CancellationToken ct = default)
        => await WaitForAnyTextAsync([needle], timeoutMs, ct);

    public async Task<IReadOnlyList<string>> WaitForAnyTextAsync(IReadOnlyList<string> needles, int timeoutMs = 10_000, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        IReadOnlyList<string> last = Array.Empty<string>();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            _process.Refresh();
            if (_process.HasExited)
            {
                Assert.Fail($"Pos.Uno process exited unexpectedly with code {_process.ExitCode} while waiting for: {string.Join(" | ", needles)}");
            }

            last = GetAllTexts();
            if (last.Any(t => needles.Any(n => t.Contains(n, StringComparison.OrdinalIgnoreCase))))
            {
                return last;
            }

            await Task.Delay(200, ct);
        }

        Assert.Fail($"Timed out after {timeoutMs}ms waiting for text [{string.Join(" | ", needles)}]. Visible texts: {string.Join(" / ", last)}. {DescribeClickables()}");
        return last;
    }

    public async Task SetEditValueAsync(int editIndex, string value, int timeoutMs = 8_000, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            var edits = GetEdits();
            if (editIndex < edits.Count)
            {
                try
                {
                    if (edits[editIndex].TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) && pattern is ValuePattern vp)
                    {
                        vp.SetValue(value);
                        // Let the two-way binding publish before the next click, the same way a human
                        // pause between typing and pressing Save does.
                        await Task.Delay(200, ct);
                        return;
                    }
                }
                catch
                {
                    // Retry if element refreshed during initial bind.
                }
            }
            await Task.Delay(150, ct);
        }

        Assert.Fail($"Edit control at index {editIndex} was not ready with ValuePattern within {timeoutMs}ms.");
    }

    public AutomationElement? FindClickableByText(string needle, bool exactMatch = false)
        => FindClickableByText(needle, exactMatch, includeNavEntries: true);

    /// <summary>
    /// Resolves a clickable by its label. Action controls (button/checkbox/radio) win over navigation
    /// ListItems, because both can carry the same label (e.g. the "Kết ca" nav entry and the page's
    /// "Kết ca" submit button), and picking the nav entry silently re-navigates instead of acting.
    /// </summary>
    public AutomationElement? FindClickableByText(string needle, bool exactMatch, bool includeNavEntries)
    {
        var action = ScanClickables(needle, exactMatch, navEntries: false);
        if (action is not null) return action;
        return includeNavEntries ? ScanClickables(needle, exactMatch, navEntries: true) : null;
    }

    private AutomationElement? ScanClickables(string needle, bool exactMatch, bool navEntries)
    {
        try
        {
            var all = _root.FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
            foreach (AutomationElement el in all)
            {
                try
                {
                    var ct = el.Current.ControlType;
                    var isAction = ct == ControlType.Button || ct == ControlType.CheckBox || ct == ControlType.RadioButton;
                    var isNav = ct == ControlType.ListItem || ct == ControlType.TreeItem || ct == ControlType.MenuItem;
                    if (navEntries ? !isNav : !isAction)
                    {
                        continue;
                    }

                    if (!string.IsNullOrEmpty(el.Current.Name) && Matches(el.Current.Name, needle, exactMatch))
                    {
                        return el;
                    }

                    var txtCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
                    var children = el.FindAll(TreeScope.Descendants, txtCond);
                    foreach (AutomationElement child in children)
                    {
                        if (!string.IsNullOrEmpty(child.Current.Name) && Matches(child.Current.Name, needle, exactMatch))
                        {
                            return el;
                        }
                    }
                }
                catch
                {
                    // Transient element unmount.
                }
            }
        }
        catch
        {
            // Transient tree change.
        }
        return null;
    }

    public async Task ClickByTextAsync(string needle, int timeoutMs = 8_000, bool exactMatch = false, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            var el = FindClickableByText(needle, exactMatch);
            if (el is not null && TryInvoke(el))
            {
                await Task.Delay(250, ct);
                return;
            }
            await Task.Delay(200, ct);
        }

        Assert.Fail($"Clickable element matching '{needle}' not found within {timeoutMs}ms. Visible texts: {string.Join(" / ", GetAllTexts())}. {DescribeClickables()}");
    }

    public string DescribeAllButtons()
    {
        var sb = new System.Text.StringBuilder();
        AutomationElementCollection buttons;
        try
        {
            buttons = AutomationElement.RootElement.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
        }
        catch (Exception ex)
        {
            return "<buttons unreadable: " + ex.GetType().Name + ">";
        }
        foreach (AutomationElement b in buttons)
        {
            try
            {
                var r = b.Current.BoundingRectangle;
                sb.Append($"[{b.Current.Name}|off={b.Current.IsOffscreen}|en={b.Current.IsEnabled}|x={(int)r.X},y={(int)r.Y},w={(int)r.Width},h={(int)r.Height}] ");
            }
            catch
            {
                sb.Append("[<unreadable>] ");
            }
        }
        return sb.ToString();
    }

    public static bool TryInvoke(AutomationElement el)
    {
        try
        {
            if (el.TryGetCurrentPattern(InvokePattern.Pattern, out var inv) && inv is InvokePattern invokePattern)
            {
                invokePattern.Invoke();
                return true;
            }
            if (el.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var sel) && sel is SelectionItemPattern selectPattern)
            {
                selectPattern.Select();
                return true;
            }
            if (el.TryGetCurrentPattern(TogglePattern.Pattern, out var tog) && tog is TogglePattern togglePattern)
            {
                togglePattern.Toggle();
                return true;
            }
        }
        catch
        {
            return false;
        }
        return false;
    }

    public async Task SetupAdminAsync(string displayName = "Quản trị viên", string username = "admin", string password = "123456", CancellationToken ct = default)
    {
        await WaitForTextAsync("Thiết lập quản trị viên", 10_000, ct);
        await SetEditValueAsync(0, displayName, ct: ct);
        await SetEditValueAsync(1, username, ct: ct);
        await SetEditValueAsync(2, password, ct: ct);
        await SetEditValueAsync(3, password, ct: ct);
        await ClickByTextAsync("Tạo tài khoản quản trị", ct: ct);
        await WaitForTextAsync("Đăng nhập POS", 10_000, ct);
    }

    public async Task LoginAsync(string username, string password, bool expectSuccess = true, CancellationToken ct = default)
    {
        await WaitForTextAsync("Đăng nhập POS", 10_000, ct);
        await SetEditValueAsync(0, username, ct: ct);
        await SetEditValueAsync(1, password, ct: ct);
        await ClickByTextAsync("Đăng nhập", ct: ct);

        if (expectSuccess)
        {
            await WaitForAnyTextAsync(["Mở ca làm việc", "Đơn hàng hiện tại"], 10_000, ct);
        }
    }

    public async Task OpenShiftIfPromptedAsync(CancellationToken ct = default)
    {
        var texts = GetAllTexts();
        if (!texts.Any(t => t.Contains("Mở ca làm việc", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        await ClickByTextAsync("Bắt đầu ca", ct: ct);
        await Task.Delay(500, ct);

        if (GetAllTexts().Any(t => t.Contains("Mở ca làm việc", StringComparison.OrdinalIgnoreCase)))
        {
            await ClickByTextAsync("Ca ", timeoutMs: 4_000, ct: ct);
            await ClickByTextAsync("Bắt đầu ca", ct: ct);
        }

        await WaitForTextAsync("Đơn hàng hiện tại", 10_000, ct);
    }

    public async Task SetupLoginAndOpenShiftAsync(string username = "admin", string password = "123456", CancellationToken ct = default)
    {
        await SetupAdminAsync("Quản trị viên", username, password, ct);
        await LoginAsync(username, password, expectSuccess: true, ct);
        await OpenShiftIfPromptedAsync(ct);
    }

    /// <summary>Compact inventory of actionable controls, included in failures so selector drift is diagnosable.</summary>
    public string DescribeClickables()
    {
        var names = new List<string>();
        try
        {
            var all = _root.FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
            foreach (AutomationElement el in all)
            {
                try
                {
                    var type = el.Current.ControlType;
                    if (type != ControlType.Button && type != ControlType.ComboBox && type != ControlType.CheckBox && type != ControlType.ListItem)
                        continue;
                    if (string.IsNullOrWhiteSpace(el.Current.Name)) continue;
                    var state = el.Current.IsEnabled ? string.Empty : "(disabled)";
                    names.Add($"{type.ProgrammaticName.Replace("ControlType.", string.Empty)}:{el.Current.Name}{state}");
                }
                catch
                {
                    // transient tree churn
                }
            }
        }
        catch
        {
            // ignore
        }
        return "Clickable controls: " + string.Join(" | ", names);
    }

    public sealed record UiScrollBarInfo(
        string AutomationId,
        string Name,
        OrientationType Orientation,
        bool IsOffscreen,
        double Left,
        double Top,
        double Width,
        double Height);

    public sealed record UiScrollContainerInfo(
        string AutomationId,
        string Name,
        bool HorizontallyScrollable,
        bool VerticallyScrollable,
        double HorizontalViewSize,
        double VerticalViewSize,
        double Left,
        double Top,
        double Width,
        double Height);

    public IReadOnlyList<UiScrollBarInfo> GetVisibleScrollBars()
    {
        var result = new List<UiScrollBarInfo>();
        try
        {
            var nodes = _root.FindAll(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ScrollBar));
            foreach (AutomationElement node in nodes)
            {
                try
                {
                    var rect = node.Current.BoundingRectangle;
                    if (node.Current.IsOffscreen || rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0)
                    {
                        continue;
                    }

                    result.Add(new UiScrollBarInfo(
                        node.Current.AutomationId ?? string.Empty,
                        node.Current.Name ?? string.Empty,
                        node.Current.Orientation,
                        node.Current.IsOffscreen,
                        rect.Left,
                        rect.Top,
                        rect.Width,
                        rect.Height));
                }
                catch (ElementNotAvailableException ex)
                {
                    Trace.WriteLine($"Ignoring transient UIA scrollbar teardown: {ex.Message}");
                }
            }
        }
        catch (ElementNotAvailableException ex)
        {
            Trace.WriteLine($"Ignoring transient UIA tree refresh: {ex.Message}");
        }
        return result;
    }

    public IReadOnlyList<UiScrollContainerInfo> GetScrollableContainers()
    {
        var result = new List<UiScrollContainerInfo>();
        try
        {
            var cond = new PropertyCondition(AutomationElement.IsScrollPatternAvailableProperty, true);
            var nodes = _root.FindAll(TreeScope.Descendants, cond);
            foreach (AutomationElement node in nodes)
            {
                try
                {
                    if (!node.TryGetCurrentPattern(ScrollPattern.Pattern, out var patternObj)
                        || patternObj is not ScrollPattern scroll)
                    {
                        continue;
                    }

                    var current = scroll.Current;
                    var rect = node.Current.BoundingRectangle;
                    if (node.Current.IsOffscreen || rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0)
                    {
                        continue;
                    }

                    result.Add(new UiScrollContainerInfo(
                        node.Current.AutomationId ?? string.Empty,
                        node.Current.Name ?? string.Empty,
                        current.HorizontallyScrollable,
                        current.VerticallyScrollable,
                        current.HorizontalViewSize,
                        current.VerticalViewSize,
                        rect.Left,
                        rect.Top,
                        rect.Width,
                        rect.Height));
                }
                catch (ElementNotAvailableException ex)
                {
                    Trace.WriteLine($"Ignoring transient UIA scroll container teardown: {ex.Message}");
                }
            }
        }
        catch (ElementNotAvailableException ex)
        {
            Trace.WriteLine($"Ignoring transient UIA scroll container refresh: {ex.Message}");
        }
        return result;
    }

    public IReadOnlyList<string> GetClippedVisibleControls()
    {
        var clipped = new List<string>();
        try
        {
            var winRect = _root.Current.BoundingRectangle;
            if (winRect.IsEmpty || winRect.Width <= 0)
            {
                return clipped;
            }

            var cond = new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
            var nodes = _root.FindAll(TreeScope.Descendants, cond);
            foreach (AutomationElement node in nodes)
            {
                try
                {
                    var name = node.Current.Name ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    var rect = node.Current.BoundingRectangle;
                    if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0)
                    {
                        continue;
                    }

                    // Window bounds allow small 8px native border tolerance.
                    if (rect.Left < winRect.Left - 8 || rect.Right > winRect.Right + 8)
                    {
                        clipped.Add($"{node.Current.ControlType.ProgrammaticName}:'{name}' rect={rect} vs win={winRect}");
                    }
                }
                catch (ElementNotAvailableException ex)
                {
                    Trace.WriteLine($"Ignoring transient UIA control bounds read: {ex.Message}");
                }
            }
        }
        catch (ElementNotAvailableException ex)
        {
            Trace.WriteLine($"Ignoring transient UIA control scan: {ex.Message}");
        }
        return clipped;
    }

    public string DescribeScrollState()
    {
        var bars = GetVisibleScrollBars();
        var containers = GetScrollableContainers();
        return $"WindowRect={_root.Current.BoundingRectangle}; "
            + $"ScrollBars({bars.Count})=[{string.Join(" | ", bars.Select(b => $"{b.Orientation}:'{b.AutomationId}'/'{b.Name}'@{b.Left:0},{b.Top:0} {b.Width:0}x{b.Height:0}"))}]; "
            + $"ScrollContainers({containers.Count})=[{string.Join(" | ", containers.Select(c => $"'{c.AutomationId}'/'{c.Name}' H={c.HorizontallyScrollable}({c.HorizontalViewSize:0}%) V={c.VerticallyScrollable}({c.VerticalViewSize:0}%) @{c.Left:0},{c.Top:0} {c.Width:0}x{c.Height:0}"))}]";
    }

    public bool HasText(string needle, bool exactMatch = false)
        => GetAllTexts().Any(t => Matches(t, needle, exactMatch));

    public async Task WaitForTextGoneAsync(string needle, int timeoutMs = 8_000, bool exactMatch = false, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            if (!HasText(needle, exactMatch))
            {
                return;
            }
            await Task.Delay(200, ct);
        }

        Assert.Fail($"Text '{needle}' was still visible after {timeoutMs}ms. Visible texts: {string.Join(" / ", GetAllTexts())}");
    }

    public async Task<bool> ClickByTextIfPresentAsync(string needle, int timeoutMs = 2_000, bool exactMatch = false, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            var el = FindClickableByText(needle, exactMatch);
            if (el is not null && TryInvoke(el))
            {
                await Task.Delay(250, ct);
                return true;
            }
            await Task.Delay(150, ct);
        }
        return false;
    }

    public IReadOnlyList<AutomationElement> GetComboBoxes()
    {
        var list = new List<AutomationElement>();
        try
        {
            var cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox);
            var nodes = _root.FindAll(TreeScope.Descendants, cond);
            foreach (AutomationElement node in nodes)
            {
                list.Add(node);
            }
        }
        catch
        {
            // Ignore transient UIA tree teardown.
        }
        return list;
    }

    public async Task SelectComboBoxItemAsync(int comboIndex, string itemNeedle, int timeoutMs = 8_000, bool exactMatch = false, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            var combos = GetComboBoxes();
            if (comboIndex < combos.Count)
            {
                var combo = combos[comboIndex];
                try
                {
                    if (combo.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expObj) && expObj is ExpandCollapsePattern exp)
                    {
                        exp.Expand();
                        await Task.Delay(300, ct);
                    }
                    else
                    {
                        TryInvoke(combo);
                        await Task.Delay(300, ct);
                    }

                    var candidate = FindClickableByText(itemNeedle, exactMatch);
                    if (candidate is not null && TryInvoke(candidate))
                    {
                        await Task.Delay(300, ct);
                        return;
                    }
                }
                catch
                {
                    // Retry if popup container refreshed.
                }
            }
            await Task.Delay(200, ct);
        }

        Assert.Fail($"ComboBox item matching '{itemNeedle}' at ComboBox index {comboIndex} not found within {timeoutMs}ms. Visible texts: {string.Join(" / ", GetAllTexts())}");
    }

    /// <summary>
    /// Selects a dropdown item and verifies the control actually reports it as selected, retrying the
    /// expand/select cycle. Popup item clicks are silent no-ops on some templates, so the post-condition
    /// (the combo's selection) is what this helper trusts.
    /// </summary>
    public async Task SetComboBoxSelectionAsync(int comboIndex, string itemNeedle, int attempts = 4, CancellationToken ct = default)
    {
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            var combos = GetComboBoxes();
            if (comboIndex >= combos.Count)
            {
                await Task.Delay(300, ct);
                continue;
            }

            var combo = combos[comboIndex];
            try
            {
                if (combo.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expandObj) && expandObj is ExpandCollapsePattern expand)
                {
                    expand.Expand();
                }
            }
            catch
            {
                // Template may not expose expand yet.
            }

            await Task.Delay(350, ct);

            var items = _root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
            foreach (AutomationElement item in items)
            {
                if (item.Current.Name?.Contains(itemNeedle, StringComparison.OrdinalIgnoreCase) != true)
                {
                    continue;
                }

                try
                {
                    if (item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var selObj) && selObj is SelectionItemPattern selection)
                    {
                        selection.Select();
                    }
                    else
                    {
                        item.SetFocus();
                    }
                }
                catch
                {
                    // Retry the whole cycle.
                }

                break;
            }

            await Task.Delay(350, ct);

            if (ComboBoxShowsSelection(combo, itemNeedle))
            {
                try
                {
                    if (combo.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var collapseObj) && collapseObj is ExpandCollapsePattern collapse)
                    {
                        collapse.Collapse();
                    }
                }
                catch
                {
                    // Already collapsed.
                }

                await Task.Delay(200, ct);
                return;
            }
        }

        Assert.Fail($"ComboBox #{comboIndex} never reported '{itemNeedle}' as selected. {DescribeClickables()}");
    }

    private static bool ComboBoxShowsSelection(AutomationElement combo, string itemNeedle)
    {
        try
        {
            if (combo.TryGetCurrentPattern(SelectionPattern.Pattern, out var patternObj) && patternObj is SelectionPattern pattern)
            {
                var selected = pattern.Current.GetSelection();
                if (selected.Length > 0 && selected[0].Current.Name?.Contains(itemNeedle, StringComparison.OrdinalIgnoreCase) == true)
                {
                    return true;
                }
            }

            if (combo.TryGetCurrentPattern(ValuePattern.Pattern, out var valueObj) && valueObj is ValuePattern value)
            {
                return value.Current.Value?.Contains(itemNeedle, StringComparison.OrdinalIgnoreCase) == true;
            }
        }
        catch
        {
            // Fall through: unreadable selection means "not selected yet".
        }

        return false;
    }

    /// <summary>
    /// Selects a dropdown item through the SelectionItem pattern. Clicking the item's label inside the
    /// popup is not reliable on every control template, but selection is what the app actually observes.
    /// </summary>
    public async Task SelectComboBoxItemByPatternAsync(int comboIndex, string itemNeedle, int timeoutMs = 8_000, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            var combos = GetComboBoxes();
            if (comboIndex < combos.Count)
            {
                try
                {
                    if (combos[comboIndex].TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expObj) && expObj is ExpandCollapsePattern exp)
                        exp.Expand();
                    await Task.Delay(300, ct);

                    var cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem);
                    var items = _root.FindAll(TreeScope.Descendants, cond);
                    foreach (AutomationElement item in items)
                    {
                        if (item.Current.Name?.Contains(itemNeedle, StringComparison.OrdinalIgnoreCase) == true
                            && item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var selObj)
                            && selObj is SelectionItemPattern selection)
                        {
                            selection.Select();
                            await Task.Delay(300, ct);
                            return;
                        }
                    }
                }
                catch
                {
                    // Popup may still be realising; retry.
                }
            }
            await Task.Delay(200, ct);
        }

        Assert.Fail($"ComboBox item '{itemNeedle}' at index {comboIndex} could not be selected within {timeoutMs}ms. {DescribeClickables()}");
    }

    public static async Task<string> PrepareSeededProfileAsync(Func<string, Task> seedDatabaseAsync)
    {
        var root = Path.Combine(Path.GetTempPath(), $"PosUnoE2e_{Guid.NewGuid():N}");
        var dataDir = Path.Combine(root, "data");
        Directory.CreateDirectory(dataDir);
        var dbPath = Path.Combine(dataDir, "pos.db3");
        await seedDatabaseAsync(dbPath);
        return root;
    }

    public static void CleanupDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
        for (var i = 0; i < 6; i++)
        {
            try
            {
                Directory.Delete(path, recursive: true);
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(250);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(250);
            }
        }
    }

    public async Task AddSeededProductToCartAsync(string productName = "Trà Sữa Phúc Long", CancellationToken ct = default)
    {
        await WaitForTextAsync(productName, 10_000, ct);
        await ClickByTextAsync(productName, ct: ct);
        await Task.Delay(500, ct);

        if (FindClickableByText("Thêm vào giỏ") is not null)
        {
            await ClickByTextAsync("Thêm vào giỏ", ct: ct);
        }
        else if (FindClickableByText("Thêm vào đơn") is not null)
        {
            await ClickByTextAsync("Thêm vào đơn", ct: ct);
        }
        else if (FindClickableByText("Xác nhận") is not null)
        {
            await ClickByTextAsync("Xác nhận", ct: ct);
        }

        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 8_000)
        {
            var texts = GetAllTexts();
            if (!texts.Any(t => t.Contains("Chạm vào một món bên trái", StringComparison.Ordinal)))
            {
                return;
            }
            await Task.Delay(200, ct);
        }

        Assert.Fail($"Cart stayed empty after clicking product '{productName}'.");
    }

    public async Task CompleteCashCheckoutExactAsync(CancellationToken ct = default)
    {
        await ClickByTextAsync("Thanh toán", exactMatch: true, ct: ct);
        await WaitForTextAsync("Xác nhận thanh toán", 10_000, ct);
        await ClickByTextAsync("Vừa đủ", exactMatch: true, ct: ct);
        await ClickByTextAsync("Xác nhận thanh toán", exactMatch: true, ct: ct);
        await WaitForAnyTextAsync(["In lại", "Đơn hàng hiện tại"], 10_000, ct);
    }

    public async Task ReturnToSalesFromCheckoutAsync(CancellationToken ct = default)
    {
        if (FindClickableByText("Quay lại bán hàng") is not null)
        {
            await ClickByTextAsync("Quay lại bán hàng", ct: ct);
            await WaitForTextAsync("Đơn hàng hiện tại", 10_000, ct);
        }
    }

    public async Task<IReadOnlyList<string>> NavigateAndAssertAsync(string navLabel, string expectedText, CancellationToken ct = default)
    {
        await ClickByTextAsync(navLabel, exactMatch: true, ct: ct);

        // UIA activation can land while the previous page is still tearing down, in which case the
        // router ignores it. Re-activate once before failing.
        IReadOnlyList<string> texts;
        try
        {
            texts = await WaitForTextAsync(expectedText, 6_000, ct);
        }
        catch (AssertionException)
        {
            await ClickByTextAsync(navLabel, exactMatch: true, ct: ct);
            texts = await WaitForTextAsync(expectedText, 10_000, ct);
        }
        _process.Refresh();
        Assert.That(_process.HasExited, Is.False, $"Pos.Uno exited unexpectedly after navigating to '{navLabel}'.");
        return texts;
    }

    private static bool Matches(string candidate, string needle, bool exactMatch)
        => exactMatch
            ? string.Equals(candidate.Trim(), needle.Trim(), StringComparison.OrdinalIgnoreCase)
            : candidate.Contains(needle, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Shared deterministic SQLite seeding helpers for deep UIAutomation E2E scenarios.</summary>
public static class UnoTestSeeds
{
    public static async Task<UserAccount> SeedAdminAsync(
        string dbPath,
        string username = "admin",
        string password = "123456",
        string displayName = "Quản trị viên")
    {
        var now = DateTimeOffset.Now;
        var hash = new Pbkdf2PasswordHasher().Hash(password);
        var admin = new UserAccount(
            "user-admin",
            username,
            AccessPolicy.NormalizeUsername(username),
            displayName,
            UserRole.Administrator,
            hash,
            PermissionClaimCatalog.EveryPermission,
            isActive: true,
            now,
            now);

        var users = new SqliteUserStore(dbPath);
        await users.TryCreateFirstAsync(admin);
        return admin;
    }

    public static async Task<UserAccount> SeedCustomRoleUserAsync(
        string dbPath,
        UserAccount actor,
        string username,
        string displayName,
        string password,
        string roleId,
        string roleName,
        IReadOnlySet<PosPermission> claims,
        bool isActive = true)
    {
        var now = DateTimeOffset.Now;
        var users = new SqliteUserStore(dbPath);
        if (roleId != AccessPolicy.AdministratorRoleId && roleId != AccessPolicy.CashierRoleId)
        {
            var role = new RoleRecord(
                roleId,
                roleName,
                AccessPolicy.NormalizeRoleName(roleName),
                $"E2E role {roleName}",
                IsActive: true,
                claims,
                now,
                now);
            var roleSave = await users.SaveManagedAsync(role, actor.Id, actor.Permissions, confirmAccessReduction: true);
            if (!roleSave.Success)
            {
                throw new InvalidOperationException($"Failed to seed role '{roleName}': {roleSave.Error}");
            }
        }

        var hash = new Pbkdf2PasswordHasher().Hash(password);
        var user = new UserAccount(
            $"user-{Guid.NewGuid():N}",
            username,
            AccessPolicy.NormalizeUsername(username),
            displayName,
            roleId,
            roleName,
            RoleIsActive: true,
            hash,
            claims,
            isActive,
            now,
            now);
        var userSave = await users.SaveManagedAsync(user, actor.Id, actor.Permissions);
        if (!userSave.Success)
        {
            throw new InvalidOperationException($"Failed to seed user '{username}': {userSave.Error}");
        }

        return user;
    }

    public static async Task<WorkSession> SeedOpenShiftAsync(
        string dbPath,
        UserAccount user,
        long openingCash = 500_000,
        WorkShift shift = WorkShift.Morning)
    {
        var session = new WorkSession(
            $"ws-{Guid.NewGuid():N}",
            user.Id,
            user.DisplayName,
            user.RoleId,
            user.RoleName,
            DateOnly.FromDateTime(DateTime.Now),
            shift,
            openingCash,
            DateTimeOffset.Now);
        await new SqliteWorkSessionStore(dbPath).SaveAsync(session);
        return session;
    }

    public static async Task<(DiningArea Area, DiningTable Table1, DiningTable Table2)> SeedDiningAreaWithTablesAsync(string dbPath)
    {
        var store = new SqliteDiningTableStore(dbPath);
        var area = DiningArea.Create("Tầng 1");
        var t1 = DiningTable.Create(area.Id, "Bàn 1", seats: 4, sortOrder: 1);
        var t2 = DiningTable.Create(area.Id, "Bàn 2", seats: 4, sortOrder: 2);
        await store.SaveAreaAsync(area);
        await store.SaveTableAsync(t1);
        await store.SaveTableAsync(t2);
        return (area, t1, t2);
    }

    public static async Task EnableAllFeaturesAsync(string dbPath)
    {
        var settings = new SqliteSettingsStore(dbPath);
        await settings.SetFeatureToggleSettingsAsync(new FeatureToggleSettings(
            InventoryEnabled: true,
            RecipeEnabled: true,
            PurchasingEnabled: true,
            StockAlertsEnabled: true,
            HardBlockOutOfStock: false,
            AllowNegativeStock: false,
            CustomersEnabled: true,
            ReservationsEnabled: true,
            SelfOrderEnabled: true,
            OnlineOrdersEnabled: true,
            ReportsEnabled: true,
            CashLedgerEnabled: true,
            ShiftsEnabled: true,
            WorkforceEnabled: true,
            FinancialCorrectionsEnabled: true,
            PaymentReconciliationEnabled: true,
            EInvoicesEnabled: true,
            PromotionsEnabled: true,
            PricingEnabled: true,
            DiningEnabled: true,
            BranchReportsEnabled: true,
            HardwareSupportEnabled: true,
            DataProtectionEnabled: true,
            DataOnboardingEnabled: true,
            SupportEnabled: true));
    }
}

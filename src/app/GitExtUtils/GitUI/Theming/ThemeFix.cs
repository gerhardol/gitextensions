using System.Runtime.CompilerServices;
using GitUI;

namespace GitExtUtils.GitUI.Theming;

public static class ThemeFix
{
    private static readonly ConditionalWeakTable<IWin32Window, IWin32Window> AlreadyFixedControls =
        [];

    private static readonly ConditionalWeakTable<IWin32Window, IWin32Window> AlreadyFixedContextMenuOwners =
        [];

    public static ThemeSettings ThemeSettings { private get; set; } = ThemeSettings.Default;

    public static void FixVisualStyle(this Control container)
    {
        if (ThemeSettings.UseSystemVisualStyle)
        {
            return;
        }

        container.DescendantsToFix<ToolStrip>()
            .ForEach(SetupToolStrip);
        container.DescendantsToFix<DataGridView>()
            .ForEach(SetupDataGridView);
        container.DescendantsToFix<TabControl>()
            .ForEach(SetupTabControl);
    }

    private static IEnumerable<TControl> DescendantsToFix<TControl>(this Control c)
        where TControl : Control
    {
        return c.FindDescendantsOfType<TControl>()
            .Where(control => TryAddToWeakTable(control, AlreadyFixedControls));
    }

    // Note: TextBoxBase is not overridden, it looks a little of (requires custom paint).
    // Fixed3D is default, has thicker border than comboboxes and blue underline when input.
    // FixedSingle has thinner border than Comboboxes but is slightly more the same.

    private static void SetupToolStrip(ToolStrip strip)
    {
        // RenderMode seem to be required for two reasons:
        // * FormBrowse menubar background is not overridden.
        // * LinkColor override (in SetupToolStripStatusLabel()).
        strip.RenderMode = ToolStripRenderMode.Professional;
        foreach (ToolStripLabel item in strip.Items.OfType<ToolStripLabel>())
        {
            SetupToolStripStatusLabel(item);
        }
    }

    private static void SetupToolStripStatusLabel(this ToolStripLabel label)
    {
        // e.g. FormCommit
        label.LinkColor = Color.FromArgb(0x66B2FF);
    }

    private static void SetupTabControl(TabControl tabControl)
    {
        // e.g. FormBrowse tabs
        // The tabs have mostly the same color, hard to see the active tab otherwise
        // TODO remove this override?
        new TabControlRenderer(tabControl).Setup();
    }

    private static void SetupDataGridView(DataGridView view)
    {
        // e.g. Settings - RevisionLinks
        // still light color header (but this workaround is not perfect)
        view.EnableHeadersVisualStyles = false;
    }

    private static bool TryAddToWeakTable(IWin32Window element, ConditionalWeakTable<IWin32Window, IWin32Window> weakTable)
    {
        if (weakTable.TryGetValue(element, out _))
        {
            return false;
        }

        weakTable.Add(element, element);
        return true;
    }
}

namespace Nighthaven.GmProvisioning;

internal static class KeyforgePalette
{
    private static readonly Color Background = Color.FromArgb(17, 23, 34);
    private static readonly Color Surface = Color.FromArgb(27, 36, 51);
    private static readonly Color Outline = Color.FromArgb(79, 113, 141);
    private static readonly Color Text = Color.FromArgb(237, 244, 255);
    private static readonly Color Cyan = Color.FromArgb(103, 232, 255);
    internal static Color Ready => Color.FromArgb(95, 255, 194);
    internal static Color Error => Color.FromArgb(255, 130, 157);

    internal static void Apply(Control control, params Button[] primary)
    {
        if (SystemInformation.HighContrast) return;
        Style(control);

        void Style(Control element)
        {
            element.ForeColor = Text;
            element.BackColor = Background;
            switch (element)
            {
                case TabControl tabs:
                    tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
                    tabs.DrawItem += DrawTab;
                    break;
                case TabPage page:
                    page.UseVisualStyleBackColor = false;
                    page.BackColor = Surface;
                    break;
                case Button button:
                    button.UseVisualStyleBackColor = false;
                    button.FlatStyle = FlatStyle.Flat;
                    button.FlatAppearance.BorderColor = Outline;
                    button.BackColor = primary.Contains(button) ? Cyan : Surface;
                    button.ForeColor = primary.Contains(button) ? Background : Text;
                    break;
                case TextBoxBase or ComboBox:
                    element.BackColor = Surface;
                    break;
            }
            foreach (Control child in element.Controls) Style(child);
        }
    }

    private static void DrawTab(object? sender, DrawItemEventArgs e)
    {
        var tabs = (TabControl)sender!;
        var selected = e.Index == tabs.SelectedIndex;
        using var background = new SolidBrush(selected ? Surface : Background);
        e.Graphics.FillRectangle(background, e.Bounds);
        if (selected)
        {
            using var underline = new SolidBrush(Cyan);
            e.Graphics.FillRectangle(underline, e.Bounds.X, e.Bounds.Bottom - 2, e.Bounds.Width, 2);
        }
        TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, tabs.Font, e.Bounds,
            selected ? Cyan : Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        e.DrawFocusRectangle();
    }
}

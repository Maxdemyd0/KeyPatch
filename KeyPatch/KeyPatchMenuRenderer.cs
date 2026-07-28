using System.Drawing;
using System.Windows.Forms;

namespace KeyPatch;

public sealed class KeyPatchMenuRenderer : ToolStripRenderer
{
    private static readonly Color MenuBackground =
        Color.FromArgb(37, 37, 38); // #252526

    private static readonly Color HoverBackground =
        Color.FromArgb(52, 69, 31); // Dark lime

    private static readonly Color Accent =
        Color.FromArgb(166, 255, 63); // #A6FF3F

    private static readonly Color Border =
        Color.FromArgb(63, 63, 70); // #3F3F46

    private static readonly Color Separator =
        Color.FromArgb(70, 70, 74);

    private static readonly Color NormalText =
        Color.FromArgb(241, 241, 241);

    private static readonly Color DisabledText =
        Color.FromArgb(120, 120, 120);

    protected override void OnRenderToolStripBackground(
        ToolStripRenderEventArgs e)
    {
        e.Graphics.Clear(MenuBackground);
    }

    protected override void OnRenderToolStripBorder(
        ToolStripRenderEventArgs e)
    {
        Rectangle borderRectangle = new(
            x: 0,
            y: 0,
            width: e.ToolStrip.Width - 1,
            height: e.ToolStrip.Height - 1);

        using Pen borderPen = new(Border);

        e.Graphics.DrawRectangle(
            borderPen,
            borderRectangle);
    }

    protected override void OnRenderMenuItemBackground(
        ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected)
        {
            return;
        }

        Rectangle hoverRectangle = new(
            x: 1,
            y: 0,
            width: e.Item.Width - 2,
            height: e.Item.Height);

        using SolidBrush hoverBrush = new(HoverBackground);

        e.Graphics.FillRectangle(
            hoverBrush,
            hoverRectangle);

        Rectangle accentRectangle = new(
            x: 1,
            y: 0,
            width: 3,
            height: e.Item.Height);

        using SolidBrush accentBrush = new(Accent);

        e.Graphics.FillRectangle(
            accentBrush,
            accentRectangle);
    }

    protected override void OnRenderItemText(
        ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled
            ? NormalText
            : DisabledText;

        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(
        ToolStripSeparatorRenderEventArgs e)
    {
        int separatorY = e.Item.Height / 2;

        using Pen separatorPen = new(Separator);

        e.Graphics.DrawLine(
            separatorPen,
            x1: 8,
            y1: separatorY,
            x2: e.Item.Width - 8,
            y2: separatorY);
    }
}

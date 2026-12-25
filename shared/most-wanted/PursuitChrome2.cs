using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Owner-drawn save-health badge for the top bar, plus pure helpers used by the
// Most Wanted shell (badge state, quick tuning presets).

internal sealed class IntegrityChip : Control
{
    private int state;          // 0 unknown, 1 ok, 2 failed
    private readonly string name;

    internal IntegrityChip(string name)
    {
        this.name = name;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(84, 26);
        BackColor = Color.Transparent;
    }

    internal int State
    {
        get { return state; }
        set { if (state == value) return; state = value; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color tone = state == 1 ? Ink.Good : state == 2 ? Ink.PoliceRed : Ink.Faint;
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = EditorCard.Round(box, 5))
        using (var fill = new SolidBrush(Ink.Mix(Ink.Raised, tone, 0.12f)))
        using (var edge = new Pen(Ink.Mix(Ink.Line, tone, 0.55f)))
        {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }
        string verdict = state == 1 ? "OK" : state == 2 ? "HATA" : "—";
        var font = Ink.Face(8, true);
        TextRenderer.DrawText(g, name, font, new Rectangle(8, 0, Width - 16, Height), Ink.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, verdict, font, new Rectangle(8, 0, Width - 16, Height), tone,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix);
    }
}

internal sealed partial class SaveWindow
{
    // Badge state per integrity check: 0 unknown (no save read), 1 ok, 2 failed.
    internal static int[] IntegrityState(bool[] checks)
    {
        var state = new int[4];
        if (checks == null) return state;
        for (int i = 0; i < 4 && i < checks.Length; i++) state[i] = checks[i] ? 1 : 2;
        return state;
    }

    // Quick tuning presets. kind 0: every part at the model's top package; kind 1: stock.
    internal static int[] QuickTuning(int[] limits, int kind)
    {
        var levels = new int[limits.Length];
        if (kind == 0) Array.Copy(limits, levels, limits.Length);
        return levels;
    }

    // Junkman bits that can be fitted: the model must offer the part, and turbo/NOS
    // (indexes 5 and 6) need at least one package installed, as in the tuning dialog.
    internal static int QuickMask(int[] levels, int[] limits, bool on)
    {
        if (!on) return 0;
        int mask = 0;
        for (int i = 0; i < limits.Length && i < 7; i++)
            if (limits[i] > 0 && (i < 5 || levels[i] > 0)) mask |= 1 << i;
        return mask;
    }
}

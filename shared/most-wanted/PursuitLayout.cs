using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

// Spacing for page layout. New layout code uses these and no other numbers, the same
// way colours come only from Ink.
internal static class Space
{
    internal const int Page = 28;   // page edge (vertical margins)
    // Left/right inset of page content: the same 8 px past the tab row's edge as in
    // Underground 2, so switching games never shifts the cards sideways.
    internal const int Edge = 8;
    internal const int Gap = 16;    // between blocks
    internal const int Inner = 20;  // inside a card
    internal const int Row = 12;    // between rows
}

// Pure placement arithmetic. Blocks take the height of their content, never the height
// of the window; whatever is left over stays at the bottom of the page.
// (Named Arrange because Control.Layout, an event every Form has, would shadow "Layout".)
internal static class Arrange
{
    private static readonly MethodInfo GetState =
        typeof(Control).GetMethod("GetState", BindingFlags.NonPublic | BindingFlags.Instance);

    // Control.Visible reports false until the parent is on screen (hidden tabs, tests).
    // This reads the control's own flag instead (STATE_VISIBLE = 0x2).
    internal static bool IsShown(Control control)
    {
        return (bool)GetState.Invoke(control, new object[] { 2 });
    }

    internal static int Columns(int width, int minCell, int gap)
    {
        return Math.Max(1, (width + gap) / (minCell + gap));
    }

    // Cells run left to right, top to bottom. The last column takes the leftover pixels
    // so every row ends exactly at left + width.
    internal static Rectangle[] Grid(int count, int left, int top, int width, int minCell, int cellHeight, int gap)
    {
        int columns = Math.Min(Math.Max(1, count), Columns(width, minCell, gap));
        int cell = (width - (columns - 1) * gap) / columns;
        var cells = new Rectangle[Math.Max(0, count)];
        for (int i = 0; i < cells.Length; i++)
        {
            int column = i % columns, row = i / columns;
            int x = left + column * (cell + gap);
            int w = column == columns - 1 ? left + width - x : cell;
            cells[i] = new Rectangle(x, top + row * (cellHeight + gap), w, cellHeight);
        }
        return cells;
    }

    internal static int Bottom(Rectangle[] cells)
    {
        int bottom = 0;
        foreach (var cell in cells) bottom = Math.Max(bottom, cell.Bottom);
        return bottom;
    }

    internal static int Column(int left, int top, int gap, params Control[] items)
    {
        int y = top, bottom = top;
        foreach (var item in items)
        {
            if (item == null || !IsShown(item)) continue;
            item.Location = new Point(left, y);
            bottom = item.Bottom;
            y = bottom + gap;
        }
        return bottom;
    }

    internal static int Row(int left, int top, int gap, params Control[] items)
    {
        int x = left, right = left;
        foreach (var item in items)
        {
            if (item == null || !IsShown(item)) continue;
            item.Location = new Point(x, top);
            right = item.Right;
            x = right + gap;
        }
        return right;
    }
}

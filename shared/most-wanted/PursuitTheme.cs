using System;
using System.Collections.Generic;
using System.Drawing;

// Single source of truth for colour and type.
// Before this file the codebase carried 60 distinct hardcoded colours belonging to
// six unrelated families (cobalt, orange, mint, gold, olive, navy). Everything now
// resolves here so one edit changes the whole application.
internal static class Ink
{
    // --- Surfaces, darkest to lightest -------------------------------------
    // Pursuit Lab: cool asphalt greys under the logo's police blue. The red stays for
    // pursuit moments only (DEFEATED, failed checks).
    internal static readonly Color Canvas = Color.FromArgb(13, 14, 17);   // window behind everything
    internal static readonly Color Surface = Color.FromArgb(20, 22, 27);  // page body
    internal static readonly Color Raised = Color.FromArgb(27, 30, 37);   // cards sitting on a page
    internal static readonly Color Field = Color.FromArgb(35, 39, 48);    // inputs and secondary buttons
    internal static readonly Color Hover = Color.FromArgb(46, 52, 64);    // pointer over a secondary control
    internal static readonly Color Sunken = Color.FromArgb(17, 19, 23);   // wells inside a card

    // --- Hairlines ---------------------------------------------------------
    internal static readonly Color Line = Color.FromArgb(45, 50, 61);     // card and control borders
    internal static readonly Color LineSoft = Color.FromArgb(33, 37, 45); // dividers inside a card

    // --- Accent: logo blue. Interaction only, never data. ------------------
    // The user can pick another accent in Ayarlar. These are not readonly: a new choice
    // is applied live (SaveWindow.ApplyAccent swaps them and repaints every control).
    // Paint code reads them each time; never copy them into a static field.
    internal static Color Accent = PursuitSettings.Accents[PursuitSettings.StartAccent].Fill;    // fills, active tab, primary button
    internal static Color AccentLit = PursuitSettings.Accents[PursuitSettings.StartAccent].Lit;  // hover, focus ring, accent text
    internal static Color AccentDim = PursuitSettings.Accents[PursuitSettings.StartAccent].Dim;  // tinted backgrounds

    internal static void UseAccent(PursuitSettings.AccentChoice choice)
    {
        Accent = choice.Fill; AccentLit = choice.Lit; AccentDim = choice.Dim;
    }
    internal static readonly Color OnAccent = Color.FromArgb(255, 255, 255);     // text on an accent fill

    // --- Pursuit: police lights. Heat, defeats and warnings only. ----------
    internal static readonly Color PoliceRed = Color.FromArgb(214, 48, 48);
    internal static readonly Color PoliceBlue = Color.FromArgb(58, 110, 255);

    // --- Text --------------------------------------------------------------
    internal static readonly Color Text = Color.FromArgb(240, 242, 247);  // values, headings
    internal static readonly Color Muted = Color.FromArgb(148, 157, 173); // labels, help text
    internal static readonly Color Faint = Color.FromArgb(104, 112, 128);  // disabled

    // --- Semantic ----------------------------------------------------------
    internal static readonly Color Good = Color.FromArgb(72, 214, 152);   // verified, completed
    internal static readonly Color Warn = Color.FromArgb(242, 184, 80);   // prepared, not yet saved
    internal static readonly Color Bad = Color.FromArgb(242, 100, 100);   // failure

    // --- Type --------------------------------------------------------------
    // One cache for every face in the app. Paint handlers used to allocate a Font
    // per frame, which showed up as stutter while scrolling the rival list.
    private static readonly Dictionary<int, Font> faces = new Dictionary<int, Font>();

    internal static Font Face(float points, bool bold)
    {
        int key = (int)(points * 4) * 2 + (bold ? 1 : 0);
        Font font;
        if (faces.TryGetValue(key, out font)) return font;
        font = new Font("Segoe UI", points, bold ? FontStyle.Bold : FontStyle.Regular);
        faces[key] = font;
        return font;
    }

    private static readonly Dictionary<int, Font> displays = new Dictionary<int, Font>();

    // The condensed italic used for the rival name on the Blacklist hero.
    // Cached per size: callers hold these references for the life of the window,
    // so a single-slot cache would hand one caller a font another had disposed.
    internal static Font Display(float points)
    {
        int key = (int)(points * 4);
        Font font;
        if (displays.TryGetValue(key, out font)) return font;
        font = new Font("Impact", points, FontStyle.Italic);
        displays[key] = font;
        return font;
    }

    // Blend two colours. t runs 0 (from) to 1 (to).
    internal static Color Mix(Color from, Color to, float t)
    {
        if (t <= 0) return from;
        if (t >= 1) return to;
        return Color.FromArgb(
            (int)(from.R + (to.R - from.R) * t),
            (int)(from.G + (to.G - from.G) * t),
            (int)(from.B + (to.B - from.B) * t));
    }

    // Same colour at a given opacity over whatever sits behind it.
    internal static Color Alpha(Color color, float amount)
    {
        int a = (int)(255 * Math.Max(0f, Math.Min(1f, amount)));
        return Color.FromArgb(a, color.R, color.G, color.B);
    }
}

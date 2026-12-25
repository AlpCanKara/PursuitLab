using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

// One clock drives every animation in the application.
//
// Before this, each animated control owned a Timer{Interval=16}. Fifteen rival rows
// plus eight stat cards meant twenty-three timers competing for the UI thread, which
// is why motion felt uneven. A single shared tick keeps every tween on the same frame
// and costs one timer no matter how much is moving.
internal static class Motion
{
    private sealed class Tween
    {
        internal object Owner;
        internal long Start;        // milliseconds on the shared stopwatch
        internal int Delay, Length;
        internal Func<float, float> Ease;
        internal Action<float> Step;
        internal Action Done;
        internal Func<long, bool> Frame;
    }

    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly List<Tween> Running = new List<Tween>();
    private static readonly List<Tween> Finished = new List<Tween>();
    // Interval 16 on a WinForms timer lands on Windows' coarse 15.6 ms grid and often
    // slips to the next slot, so frames arrived every ~25 ms (40 fps). Asking for 10 ms
    // with a 1 ms system timer while something moves gives ~15 ms frames (65 fps);
    // tweens are timed off the stopwatch, so faster ticks only make motion smoother.
    // The fine timer is released as soon as nothing is moving.
    private static readonly Timer Ticker = new Timer { Interval = 10 };
    private static bool wired, fineClock;

    internal static bool Busy { get { return Running.Count > 0; } }

    [System.Runtime.InteropServices.DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint period);
    [System.Runtime.InteropServices.DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint period);

    private static void StartTicker()
    {
        if (Ticker.Enabled) return;
        if (!fineClock) { timeBeginPeriod(1); fineClock = true; }
        Ticker.Start();
    }

    private static void StopTicker()
    {
        Ticker.Stop();
        if (fineClock) { timeEndPeriod(1); fineClock = false; }
    }

    // --- Easing ------------------------------------------------------------
    // Decelerating. The workhorse: things arriving at rest.
    internal static float OutCubic(float t) { float i = 1 - t; return 1 - i * i * i; }

    // Sharper deceleration for short distances.
    internal static float OutQuint(float t) { float i = 1 - t; return 1 - i * i * i * i * i; }

    // Overshoots slightly then settles. For something appearing, not moving.
    internal static float OutBack(float t)
    {
        float i = t - 1;
        return 1 + i * i * (2.1f * i + 1.1f);
    }

    internal static float Linear(float t) { return t; }

    // --- Driving -----------------------------------------------------------
    internal static void Run(object owner, int delay, int length, Func<float, float> ease, Action<float> step, Action done)
    {
        if (step == null) return;

        // Motion switched off, or a zero-length request: land on the final frame now.
        if (!StudioMotion.Enabled || length <= 0)
        {
            step(1f);
            if (done != null) done();
            return;
        }

        if (!wired) { Ticker.Tick += Tick; wired = true; }
        Running.Add(new Tween {
            Owner = owner, Start = Clock.ElapsedMilliseconds, Delay = Math.Max(0, delay),
            Length = length, Ease = ease ?? OutCubic, Step = step, Done = done
        });
        step(0f);
        StartTicker();
    }

    internal static void Run(object owner, int length, Func<float, float> ease, Action<float> step)
    {
        Run(owner, 0, length, ease, step, null);
    }

    internal static void RunFrames(object owner, Func<long, bool> frame)
    {
        if (!wired) { Ticker.Tick += Tick; wired = true; }
        Running.Add(new Tween { Owner = owner, Start = Clock.ElapsedMilliseconds, Frame = frame });
        StartTicker();
    }

    // Drop everything this owner started and jump each tween to its end, so the
    // layout is never left stranded half way through a move.
    internal static void Finish(object owner)
    {
        if (owner == null) return;
        for (int i = Running.Count - 1; i >= 0; i--)
        {
            if (!ReferenceEquals(Running[i].Owner, owner)) continue;
            var tween = Running[i];
            Running.RemoveAt(i);
            if (tween.Step != null) tween.Step(1f);
            if (tween.Done != null) tween.Done();
        }
        if (Running.Count == 0) StopTicker();
    }

    internal static void Cancel(object owner)
    {
        Running.RemoveAll(tween => ReferenceEquals(tween.Owner, owner));
        if (Running.Count == 0) StopTicker();
    }

    private static void Tick(object sender, EventArgs args)
    {
        long now = Clock.ElapsedMilliseconds;
        Finished.Clear();

        // Iterate by index: a Step callback may start or finish other tweens.
        for (int i = 0; i < Running.Count; i++)
        {
            var tween = Running[i];
            if (tween.Frame != null)
            {
                long delta = now - tween.Start;
                tween.Start = now;
                if (!tween.Frame(delta)) Finished.Add(tween);
                continue;
            }
            long elapsed = now - tween.Start - tween.Delay;
            if (elapsed < 0) continue;
            float t = elapsed >= tween.Length ? 1f : (float)elapsed / tween.Length;
            tween.Step(tween.Ease(t));
            if (t >= 1f) Finished.Add(tween);
        }

        for (int i = 0; i < Finished.Count; i++)
        {
            Running.Remove(Finished[i]);
            if (Finished[i].Done != null) Finished[i].Done();
        }
        if (Running.Count == 0) StopTicker();
    }

    // --- Ready-made moves --------------------------------------------------

    // Slide a run of controls into place from the right, one after another.
    // Each control keeps the position layout gave it; only the journey is added.
    internal static void Enter(object owner, IList<Control> items, int shift, int stagger, int length)
    {
        if (items == null || items.Count == 0) return;
        Finish(owner);
        if (!StudioMotion.Enabled) return;

        // One tween moves the whole set. A tween per control meant a separate layout
        // and paint pass each, which tore the page while it animated.
        int count = items.Count;
        var homes = new int[count];
        for (int i = 0; i < count; i++) homes[i] = items[i].Left;
        Control parent = items[0].Parent;
        int span = length + stagger * (count - 1);

        Run(owner, span, Linear, delegate(float t) {
            int now = (int)(t * span);
            if (parent != null && !parent.IsDisposed) parent.SuspendLayout();
            for (int i = 0; i < count; i++)
            {
                var control = items[i];
                if (control == null || control.IsDisposed) continue;
                int local = now - i * stagger;
                float p = local <= 0 ? 0f : local >= length ? 1f : (float)local / length;
                control.Left = homes[i] + (int)(shift * (1 - OutQuint(p)));
            }
            if (parent != null && !parent.IsDisposed) parent.ResumeLayout(false);
        });
    }

    // Numbers roll from the value they showed last to the new one (money, totals).
    // The first value a label ever gets rolls up from zero; hidden labels just snap.
    private static readonly Dictionary<Control, long> Shown = new Dictionary<Control, long>();
    private static readonly System.Reflection.PropertyInfo BufferedDrawing = typeof(Control).GetProperty("DoubleBuffered",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

    internal static void CountTo(Label target, long value, Func<long, string> format)
    {
        if (target == null || target.IsDisposed) return;
        string settled = format(value);
        long from;
        if (!Shown.TryGetValue(target, out from))
        {
            from = 0;
            var label = target;
            label.Disposed += delegate { Shown.Remove(label); };
            // The text changes every frame: draw it off screen first so it never blinks.
            BufferedDrawing.SetValue(label, true, null);
        }
        Shown[target] = value;
        if (target.Text == settled) return;
        Finish(target);
        if (!StudioMotion.Enabled || from == value || !target.Visible) { target.Text = settled; return; }
        Run(target, 0, 520, OutQuint, delegate(float t) {
            if (target.IsDisposed) return;
            target.Text = t >= 1f ? settled : format(from + (long)Math.Round((value - from) * (double)t));
        }, null);
    }

    // Cross-fade a control's background between two colours.
    internal static void Tint(object owner, Control control, Color from, Color to, int length)
    {
        if (control == null || control.IsDisposed) return;
        var target = control;
        Run(owner, length, OutCubic, delegate(float t) {
            if (target.IsDisposed) return;
            target.BackColor = Ink.Mix(from, to, t);
        });
    }
}

internal sealed class PageWheelScroll : IMessageFilter, IDisposable
{
    private const int MouseWheel = 0x020A;
    private const int HorizontalMouseWheel = 0x020E;
    private const int WheelNotch = 120;
    private const int PixelsPerLine = 20;
    private readonly Form window;
    private readonly Func<Control> currentPage;
    private readonly Action<ScrollableControl> repaintHorizontalBackdrop;
    private ScrollableControl target;
    private bool horizontal;
    private int lastPosition;
    private double destination;
    private double position;
    internal DateTime LastInput { get; private set; }

    internal PageWheelScroll(Form window, Func<Control> currentPage, Action<ScrollableControl> repaintHorizontalBackdrop)
    {
        this.window = window;
        this.currentPage = currentPage;
        this.repaintHorizontalBackdrop = repaintHorizontalBackdrop;
        Application.AddMessageFilter(this);
    }

    public bool PreFilterMessage(ref Message message)
    {
        if ((message.Msg != MouseWheel && message.Msg != HorizontalMouseWheel) ||
            !StudioMotion.Enabled || Form.ActiveForm != (window.TopLevel?window:window.TopLevelControl)) return false;

        Control focus=window.ActiveControl;
        while(focus is ContainerControl&&((ContainerControl)focus).ActiveControl!=null)
            focus=((ContainerControl)focus).ActiveControl;
        var focusedCombo=focus as ComboBox;
        if(focusedCombo!=null&&focusedCombo.DroppedDown){Cancel();return false;}

        var page = currentPage();
        if (page == null || !page.Visible) return false;
        long coordinates = message.LParam.ToInt64();
        var cursor = new Point(unchecked((short)coordinates), unchecked((short)(coordinates >> 16)));
        if (!page.ClientRectangle.Contains(page.PointToClient(cursor))) return false;

        var hovered = page;
        Control child;
        while ((child = hovered.GetChildAtPoint(hovered.PointToClient(cursor), GetChildAtPointSkip.Invisible)) != null)
            hovered = child;

        int delta = unchecked((short)(message.WParam.ToInt64() >> 16));
        bool sideways = message.Msg == HorizontalMouseWheel;
        return ScrollWheel(page, hovered, sideways ? delta : -delta,
            sideways || (message.WParam.ToInt64() & 0x0004) != 0);
    }

    internal bool ScrollWheel(Control page, Control hovered, int delta, bool sideways)
    {
        int lines = SystemInformation.MouseWheelScrollLines;
        if (!StudioMotion.Enabled || lines == 0 || delta == 0) return false;
        LastInput = DateTime.UtcNow;
        for (Control control = hovered; control != null; control = control.Parent)
        {
            // A moving card can bring an unfocused input under a stationary pointer.
            // Only an open dropdown or a focused editor should take over from the page.
            var combo = control as ComboBox;
            if ((combo != null && (combo.DroppedDown || combo.ContainsFocus)) ||
                (control is UpDownBase && control.ContainsFocus) || control is ListBox ||
                (control is TextBoxBase && ((TextBoxBase)control).Multiline)) return false;

            var area = control as ScrollableControl;
            if (area != null && area.AutoScroll)
            {
                bool useHorizontal = sideways || !area.VerticalScroll.Visible;
                ScrollProperties bar = useHorizontal ? (ScrollProperties)area.HorizontalScroll : area.VerticalScroll;
                int viewport = useHorizontal ? area.ClientSize.Width : area.ClientSize.Height;
                double distance = delta / (double)WheelNotch * (lines < 0 ? Math.Max(1, viewport - 36) : (double)lines * PixelsPerLine);
                if (bar.Visible && Start(area, useHorizontal, distance, Math.Max(0, bar.Maximum - bar.LargeChange + 1)))
                    return true;
            }
            if (control == page) break;
        }
        return false;
    }

    private bool Start(ScrollableControl area, bool sideways, double distance, int maximum)
    {
        int start = Offset(area, sideways);
        bool continuing = target == area && horizontal == sideways && start == lastPosition;
        double current = continuing ? position : start;
        double from = continuing && Math.Sign(destination - current) == Math.Sign(distance) ? destination : current;
        double end = Math.Max(0, Math.Min(maximum, from + distance));
        if (end == start && (!continuing || Math.Round(current) == start))
        {
            if (continuing) Cancel();
            return false;
        }

        if (continuing)
        {
            destination = end;
            return true;
        }

        Cancel();
        target = area;
        horizontal = sideways;
        destination = end;
        position = lastPosition = start;
        Motion.RunFrames(this, Advance);
        return true;
    }

    private bool Advance(long elapsed)
    {
        var area = target;
        if (area == null || area.IsDisposed || !area.Visible || !StudioMotion.Enabled ||
            Offset(area, horizontal) != lastPosition)
        {
            target = null;
            return false;
        }

        ScrollProperties bar = horizontal ? (ScrollProperties)area.HorizontalScroll : area.VerticalScroll;
        int maximum = bar.Visible ? Math.Max(0, bar.Maximum - bar.LargeChange + 1) : 0;
        destination = Math.Min(destination, maximum);
        position = Math.Min(position, maximum);
        // Wheel packets update one destination while the same clock keeps moving.
        position += (destination - position) * (1.0 - Math.Exp(-Math.Min(24, elapsed) / 38.0));
        bool settled = Math.Abs(destination - position) < 0.65;
        int next = (int)Math.Round(settled ? destination : position);
        if (next != lastPosition)
        {
            Point offset = area.AutoScrollPosition;
            area.AutoScrollPosition = horizontal ? new Point(next, -offset.Y) : new Point(-offset.X, next);
            lastPosition = Offset(area, horizontal);
            if (horizontal) repaintHorizontalBackdrop(area);
        }

        if (settled) target = null;
        return !settled;
    }

    private static int Offset(ScrollableControl area, bool sideways)
    {
        Point position = area.AutoScrollPosition;
        return sideways ? -position.X : -position.Y;
    }

    internal void Cancel()
    {
        Motion.Cancel(this);
        target = null;
    }

    public void Dispose()
    {
        Application.RemoveMessageFilter(this);
        Cancel();
    }
}

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

// Pre-rendered page pictures for the page transition.
//
// Photographing a page takes 40-110 ms, and doing it at the moment a tab is clicked
// showed as a hitch before every transition. Instead, while the app is idle, each
// page that is not on screen is photographed once (moved off-screen, made visible
// for the capture, then hidden again; a hidden control renders only its background).
// A click then starts the cross-fade immediately with the ready picture.
//
// Pictures go stale whenever data or layout changes (UpdatePending, layout, leaving a
// page); a stale or missing picture opens the page directly.
internal sealed partial class SaveWindow
{
    private readonly Bitmap[] pageShots = new Bitmap[6];
    private readonly bool[] pageShotStale = { true, true, true, true, true, true };
    private DateTime pageShotsChangedAt = DateTime.MinValue;
    private Timer pageShotTimer;
    // True while a hidden page is briefly made visible to be photographed; visibility
    // handlers must not treat that as the user opening the page.
    private Control photographedPage;
    private Point photographedPageLocation;
    private bool photographing { get { return photographedPage != null; } }

    private void InitializePageShots()
    {
        pageShotTimer = new Timer { Interval = 120 };
        pageShotTimer.Tick += (sender, args) => TakeNextPageShot();
        pageShotTimer.Start();
        FormClosed += (sender, args) => {
            pageShotTimer.Dispose();
            for (int i = 0; i < pageShots.Length; i++) if (pageShots[i] != null) pageShots[i].Dispose();
        };
    }

    private void MarkPageShotsStale()
    {
        if (MotionTrace.On) MotionTrace.Mark("stale all by " + new System.Diagnostics.StackTrace(1, false).GetFrame(0).GetMethod().Name);
        for (int i = 0; i < pageShotStale.Length; i++) pageShotStale[i] = true;
        pageShotsChangedAt = DateTime.UtcNow;
    }

    private void MarkPageShotStale(int page)
    {
        if (page < 0 || page >= pageShotStale.Length) return;
        if (MotionTrace.On) MotionTrace.Mark("stale " + page + " by " + new System.Diagnostics.StackTrace(1, false).GetFrame(0).GetMethod().Name);
        pageShotStale[page] = true;
        pageShotsChangedAt = DateTime.UtcNow;
    }

    // One page per tick, only when nothing is moving, no button is held and the last
    // change is at least 350 ms old, so the short capture never lands mid-interaction.
    private void TakeNextPageShot()
    {
        if (!redesignReady || PursuitOpening.IsPlaying(this) || Motion.Busy || MouseButtons != MouseButtons.None ||
            WindowState == FormWindowState.Minimized || !StudioMotion.Enabled || !Visible) return;
        if ((DateTime.UtcNow - pageShotsChangedAt).TotalMilliseconds < 350) return;
        if (wheelScroll != null && (DateTime.UtcNow - wheelScroll.LastInput).TotalMilliseconds < 350) return;
        for (int i = 0; i < panels.Length; i++)
        {
            if (i == activePage || !pageShotStale[i]) continue;
            var page = panels[i];
            if (page.Width < 1 || page.Height < 1) return;
            var shot = new Bitmap(page.Width, page.Height, PixelFormat.Format32bppPArgb);
            try
            {
                // The backdrop still samples the page's on-screen position during this capture.
                photographedPageLocation = page.Location;
                photographedPage = page;
                page.Left = -30000;
                page.Visible = true;
                page.AutoScrollPosition = Point.Empty;
                page.DrawToBitmap(shot, new Rectangle(Point.Empty, page.Size));
            }
            finally
            {
                page.Visible = i == activePage;
                page.Location = photographedPageLocation;
                photographedPage = null;
            }
            if (pageShots[i] != null) pageShots[i].Dispose();
            pageShots[i] = shot;
            pageShotStale[i] = false;
            MotionTrace.Mark("shot " + i);
            return;
        }
    }

    // The ready picture for a page, or null when the tab should open directly.
    private Bitmap FreshPageShot(int page)
    {
        var shot = pageShots[page];
        return shot != null && !pageShotStale[page] && shot.Size == panels[page].Size ? shot : null;
    }
}

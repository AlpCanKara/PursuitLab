using System;
using System.Windows.Forms;

// Review-only: "--motion-test FILE" opens the app, waits for start-up to settle, then
// visits every tab twice and minimises/restores the window once, logging each frame
// with MotionTrace. The log is written to FILE and the window closes. Normal start-up
// never passes the argument and none of this runs.
internal sealed partial class SaveWindow
{
    internal static string MotionTestFile;

    private void StartMotionTest()
    {
        if (MotionTestFile == null) return;
        MotionTrace.On = true;
        int[] tour = { 1, 0, 4, 2, 3, 5, 0, 1, 2, 4, 3, 5 };
        int step = -3;   // a few idle ticks first so the page pictures are ready
        var timer = new Timer { Interval = 1100 };
        timer.Tick += delegate {
            step++;
            if (step < 0) return;
            if (step < tour.Length)
            {
                MotionTrace.Mark("click tab " + tour[step]);
                SelectTab(tour[step]);
                return;
            }
            if (step == tour.Length) { MotionTrace.Mark("minimise"); WindowState = FormWindowState.Minimized; return; }
            if (step == tour.Length + 1)
            {
                MotionTrace.Mark("restore");
                WindowState = FormWindowState.Normal;
                EventHandler idle = null;
                idle = delegate { Application.Idle -= idle; MotionTrace.Mark("restored and idle"); };
                Application.Idle += idle;
                return;
            }
            timer.Stop();
            timer.Dispose();
            MotionTrace.Save(MotionTestFile);
            Close();
        };
        Shown += delegate { timer.Start(); };
    }
}

// Probe for "the circle lags behind the pointer while I am drawing".
//
// The symptom the user reported: with 画笔模式 (the annotation overlay) and 浮标
// both on, the circle stops keeping up with the pointer. Nothing is wrong with
// the circle's geometry - it draws the same pixels either way, just late - so
// this cannot be asserted from the rendered image. What is measured instead is
// the cadence of the follow loop, which is what the user actually feels.
//
// Reproducing it needs the *real* message loop, which is the whole point:
//
//   The loop used to be a System.Windows.Forms.Timer on the UI thread. WM_TIMER
//   is the lowest-priority message in Windows - it is only synthesised when the
//   thread's queue is otherwise empty. The overlay burns ~100% of the UI thread
//   just handling the pointer moving over its full-screen surface, so the queue
//   never empties and the timer stops firing. Measured from outside the process
//   on the build machine, the spot window's rect moved:
//
//       no overlay, pointer moving       median 15.6 ms
//       overlay open, pointer at 125 Hz  1 tick in 1500 ms
//       overlay open, pointer at 500 Hz  0 ticks in 1500 ms
//
//   So the probe must run Application.Run on the main thread, exactly like the
//   shipped app, and move the pointer from another thread. An earlier version of
//   this probe pumped with Application.DoEvents() in a tight loop, which drains
//   the queue constantly and therefore could never see the starvation: it passed
//   against the broken build.
//
// Sections:
//   1. the loop is on its own thread (structural, so it cannot silently regress)
//   2. idle cadence with a real message loop
//   3. cadence while the overlay repaints and the pointer moves   <- the bug
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using ScreenPen;

static class SpotLagProbe
{
    static int fails;

    [DllImport("user32.dll")]
    static extern bool SetCursorPos(int x, int y);

    static void Check(bool ok, string what, string detail)
    {
        Console.WriteLine((ok ? "  [PASS] " : "  [FAIL] ") + what +
                          (detail.Length > 0 ? "  (" + detail + ")" : ""));
        if (!ok) fails++;
    }

    static void Pump(int ms)
    {
        int end = Environment.TickCount + ms;
        while (Environment.TickCount - end < 0)
        {
            Application.DoEvents();
            Thread.Sleep(2);
        }
    }

    /// <summary>Runs a real message loop on this thread for a fixed time.</summary>
    sealed class TimedLoop : ApplicationContext
    {
        readonly System.Windows.Forms.Timer _stop;

        public TimedLoop(int ms)
        {
            _stop = new System.Windows.Forms.Timer();
            _stop.Interval = ms;
            _stop.Tick += delegate
            {
                _stop.Stop();
                _stop.Dispose();
                Application.ExitThread();
            };
            _stop.Start();
        }
    }

    /// <summary>Moves the pointer in a slow circle from another thread.</summary>
    sealed class PointerMover
    {
        readonly int _cx, _cy, _radius, _dwellMs;
        volatile bool _stop;

        public PointerMover(int cx, int cy, int radius, int dwellMs)
        {
            _cx = cx; _cy = cy; _radius = radius; _dwellMs = dwellMs;
        }

        public void Start()
        {
            Thread t = new Thread(Run);
            t.IsBackground = true;
            t.Start();
        }

        public void Stop() { _stop = true; }

        void Run()
        {
            double a = 0;
            while (!_stop)
            {
                a += 0.30;
                SetCursorPos(_cx + (int)(_radius * Math.Cos(a)),
                             _cy + (int)(_radius * Math.Sin(a)));
                if (_dwellMs > 0) Thread.Sleep(_dwellMs);
            }
        }
    }

    [STAThread]
    static int Main()
    {
        try { Application.EnableVisualStyles(); }
        catch { }

        string cfgPath = Settings.SettingsPath();
        try { if (System.IO.File.Exists(cfgPath)) System.IO.File.Delete(cfgPath); } catch { }

        Console.WriteLine("=== CURSOR SPOT LAG PROBE ===");
        Console.WriteLine();

        Settings cfg = new Settings();
        cfg.CursorSpotEnabled = true;
        cfg.CursorSpotRadius = 40;
        cfg.CursorSpotRingWidth = 2;
        cfg.CursorSpotSmoothing = 0;
        cfg.Clamp();

        CursorSpotOverlay spot = null;
        OverlayForm overlay = null;
        try
        {
            spot = new CursorSpotOverlay();

            // ---- 1. thread isolation -------------------------------------
            Console.WriteLine("-- 1. the loop does not share the UI thread --");
            int overlayThread = spot.OverlayThreadIdForTest;
            int uiThread = Thread.CurrentThread.ManagedThreadId;
            Check(overlayThread != 0 && overlayThread != uiThread,
                  "the overlay runs on a thread of its own",
                  "overlay thread " + overlayThread + ", UI thread " + uiThread);

            spot.ApplySettings(cfg);
            Pump(250);
            Check(spot.IsRunning, "the follow loop is running", "");

            // ---- 2. idle cadence, real message loop ----------------------
            Console.WriteLine();
            Console.WriteLine("-- 2. idle: the loop should sit at its 15 ms target --");
            spot.ResetGapStatsForTest();
            int t0 = spot.TickCountForTest;
            Application.Run(new TimedLoop(900));
            int idleTicks = spot.TickCountForTest - t0;
            double idleAvg = idleTicks > 0 ? 900.0 / idleTicks : 9999.0;
            Console.WriteLine("        idle   : " + idleTicks + " ticks, avg " +
                              idleAvg.ToString("0.0") + "ms, max " +
                              spot.MaxTickGapForTest + "ms");
            Check(idleTicks >= 40 && idleAvg <= 20.0,
                  "the loop ticks on time when nothing else needs the UI thread",
                  idleAvg.ToString("0.0") + "ms");

            // ---- 3. the actual bug ---------------------------------------
            Console.WriteLine();
            Console.WriteLine("-- 3. 画笔模式 open, pointer moving, overlay repainting --");

            Rectangle screen = Native.VirtualScreen();
            int cx = screen.Left + screen.Width / 2;
            int cy = screen.Top + screen.Height / 2;

            overlay = new OverlayForm(cfg, delegate { return new Size(96, 96); });
            overlay.ActivateOverlay(false);
            Pump(300);
            Check(overlay.Visible, "the annotation overlay is up", "");

            overlay.TestBeginStroke(new PointF(cx, cy));

            // Pointer from a background thread (a real mouse), repaints from a
            // timer on the UI thread (a real stroke). Both compete with the loop
            // for the UI thread, which is exactly the situation that used to kill
            // it.
            PointerMover mover = new PointerMover(cx, cy, 260, 8);
            float angle = 0f;
            System.Windows.Forms.Timer painter = new System.Windows.Forms.Timer();
            painter.Interval = 30;
            painter.Tick += delegate
            {
                angle += 0.4f;
                overlay.TestExtendStroke(new PointF(
                    cx + 260f * (float)Math.Cos(angle),
                    cy + 260f * (float)Math.Sin(angle)));
                overlay.Invalidate();
            };

            spot.ResetGapStatsForTest();
            int busy0 = spot.TickCountForTest;
            mover.Start();
            painter.Start();
            Application.Run(new TimedLoop(1200));
            painter.Stop();
            painter.Dispose();
            mover.Stop();

            int busyTicks = spot.TickCountForTest - busy0;
            double busyAvg = busyTicks > 0 ? 1200.0 / busyTicks : 9999.0;
            int busyMax = spot.MaxTickGapForTest;
            Console.WriteLine("        stroke : " + busyTicks + " ticks, avg " +
                              busyAvg.ToString("0.0") + "ms, max " + busyMax + "ms");

            overlay.TestEndStroke();
            Check(overlay.StrokeCountForTest() == 1,
                  "the stroke was committed, so the overlay really did paint",
                  overlay.StrokeCountForTest().ToString());

            // Before the fix this section reported 0-1 ticks in 1.2 s, i.e. the
            // circle did not lag, it froze until the pointer stopped.
            Check(busyTicks >= 50,
                  "the loop keeps ticking while the overlay is busy",
                  busyTicks + " ticks in 1200ms (needs >= 50)");
            Check(busyAvg <= 22.0,
                  "…and its period does not degrade",
                  busyAvg.ToString("0.0") + "ms (idle " + idleAvg.ToString("0.0") + "ms)");
            Check(busyMax <= 80,
                  "no single stall long enough to be seen as a jump",
                  "max " + busyMax + "ms");
        }
        catch (Exception ex)
        {
            Console.WriteLine("  [FAIL] threw: " + ex);
            fails++;
        }
        finally
        {
            try { if (overlay != null) { overlay.DeactivateOverlay(); overlay.Dispose(); } } catch { }
            try { if (spot != null) spot.Dispose(); } catch { }
            try { if (System.IO.File.Exists(cfgPath)) System.IO.File.Delete(cfgPath); } catch { }
        }

        Console.WriteLine();
        if (fails == 0)
        {
            Console.WriteLine("ALL SPOT LAG PROBES PASSED");
            return 0;
        }
        Console.WriteLine(fails + " check(s) failed");
        return 1;
    }
}

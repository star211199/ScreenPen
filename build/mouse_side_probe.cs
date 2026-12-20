// Probe for the mouse side-button copy/paste remap (v1.2.0).
//
// Exercises the real MouseSideButtonLogic decision table and the real
// Settings persistence round-trip, without installing a hook or synthesising
// input: a probe must never remap the developer's mouse or type into whatever
// window happens to be focused. The hook installation itself is checked only
// for its disabled state (no hook while the feature is off).
using System;
using ScreenPen;

static class MouseSideProbe
{
    static int _pass, _fail;

    static void Check(bool ok, string what)
    {
        if (ok) { _pass++; Console.WriteLine("  [PASS] " + what); }
        else { _fail++; Console.WriteLine("  [FAIL] " + what); }
    }

    static uint Data(int button) { return (uint)(button << 16); }

    static void Main()
    {
        Console.WriteLine("=== MOUSE SIDE BUTTON PROBE ===");

        // ---- button identity lives in the high word -------------------------
        Check(MouseSideButtonLogic.ButtonOf(Data(1)) == 1, "XButton1 decoded from mouseData high word");
        Check(MouseSideButtonLogic.ButtonOf(Data(2)) == 2, "XButton2 decoded from mouseData high word");
        Check(MouseSideButtonLogic.ButtonOf(0) == 0, "zero mouseData is not a side button");
        Check(MouseSideButtonLogic.ButtonOf(0x00000001) == 0, "low-word bits alone are not a side button");
        Check(MouseSideButtonLogic.ButtonOf(Data(3)) == 0, "unknown high word rejected");

        // ---- default mapping and swap ---------------------------------------
        Check(MouseSideButtonLogic.ActionFor(1, false) == SideButtonAction.Copy,
              "default: back button copies");
        Check(MouseSideButtonLogic.ActionFor(2, false) == SideButtonAction.Paste,
              "default: forward button pastes");
        Check(MouseSideButtonLogic.ActionFor(1, true) == SideButtonAction.Paste,
              "swapped: back button pastes");
        Check(MouseSideButtonLogic.ActionFor(2, true) == SideButtonAction.Copy,
              "swapped: forward button copies");
        Check(MouseSideButtonLogic.ActionFor(0, false) == SideButtonAction.None,
              "no button, no action");
        Check(MouseSideButtonLogic.VirtualKeyFor(SideButtonAction.Copy) == 0x43, "copy sends VK_C");
        Check(MouseSideButtonLogic.VirtualKeyFor(SideButtonAction.Paste) == 0x56, "paste sends VK_V");

        // ---- ShouldHandle decision table ------------------------------------
        int down = MouseSideButtonLogic.WM_XBUTTONDOWN;
        int up = MouseSideButtonLogic.WM_XBUTTONUP;
        Check(MouseSideButtonLogic.ShouldHandle(true, down, Data(1), 0, false, false),
              "enabled side-button down in another app is handled");
        Check(MouseSideButtonLogic.ShouldHandle(true, up, Data(2), 0, false, false),
              "matching up is swallowed too (no orphan button-up)");
        Check(!MouseSideButtonLogic.ShouldHandle(false, down, Data(1), 0, false, false),
              "disabled feature never handles");
        Check(!MouseSideButtonLogic.ShouldHandle(true, 0x0201, Data(1), 0, false, false),
              "ordinary left-button message untouched");
        Check(!MouseSideButtonLogic.ShouldHandle(true, down, Data(1),
                  MouseSideButtonLogic.LLMHF_INJECTED, false, false),
              "injected events are not re-mapped (no recursion / double trigger)");
        Check(!MouseSideButtonLogic.ShouldHandle(true, down, Data(1),
                  MouseSideButtonLogic.LLMHF_LOWER_IL_INJECTED, false, false),
              "lower-integrity injected events are not re-mapped");
        Check(!MouseSideButtonLogic.ShouldHandle(true, down, Data(1), 0, true, false),
              "own window in foreground passes through (settings test pad / overlay)");
        Check(!MouseSideButtonLogic.ShouldHandle(true, down, Data(1), 0, false, true),
              "Alt/Win chord passes through instead of becoming Alt+Ctrl+C");

        // ---- defaults: feature ships off ------------------------------------
        Settings def = new Settings();
        Check(!def.MouseSideButtonsEnabled, "side-button remap defaults to OFF");
        Check(!def.MouseSideButtonsSwapped, "side-button swap defaults to OFF");

        // ---- hook object: disabled means no hook installed -------------------
        MouseSideButtonHook hook = new MouseSideButtonHook();
        try
        {
            Check(hook.ApplySettings(def), "applying disabled settings succeeds");
            Check(!hook.IsInstalled, "no WH_MOUSE_LL hook exists while disabled");
        }
        finally { hook.Dispose(); }
        Check(!hook.IsInstalled, "disposed hook is uninstalled");

        // ---- INPUT struct size matches the native union ---------------------
        int expected = IntPtr.Size == 8 ? 40 : 28;
        Check(MouseSideButtonHook.InputStructSizeForTest == expected,
              "INPUT struct is " + expected + " bytes on this platform (got " +
              MouseSideButtonHook.InputStructSizeForTest + ")");

        Console.WriteLine();
        Console.WriteLine(_fail == 0
            ? "ALL PASS (" + _pass + " passed, 0 failed)"
            : "FAILED (" + _pass + " passed, " + _fail + " failed)");
        Environment.Exit(_fail == 0 ? 0 : 1);
    }
}

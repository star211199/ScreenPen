"""Measures the *real* cadence of the follow loop from outside the app.

The spot window's rect is updated by UpdateLayeredWindow on every tick, so
polling GetWindowRect at ~1 ms gives the tick period without touching the app.
That is the number that matters: 15.6 ms means the loop is healthy, 200 ms means
something is blocking it.

A helper thread moves the pointer smoothly while the main thread polls, because
the trigger for the reported lag is *movement* over the annotation overlay.
"""
import ctypes
import ctypes.wintypes as wt
import json
import os
import subprocess
import sys
import threading
import time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
EXE = os.path.join(ROOT, "dist", "ScreenPen.exe")
SETTINGS = os.path.join(ROOT, "dist", "ScreenPen.settings.json")

user32 = ctypes.windll.user32
user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))

GWL_EXSTYLE = -20
WS_EX_LAYERED = 0x00080000
WS_EX_TRANSPARENT = 0x00000020
EnumWindowsProc = ctypes.WINFUNCTYPE(wt.BOOL, wt.HWND, wt.LPARAM)


def find_spot(pid):
    best = []

    def cb(hwnd, lparam):
        owner = wt.DWORD()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
        if owner.value != pid:
            return True
        ex = user32.GetWindowLongW(hwnd, GWL_EXSTYLE) & 0xFFFFFFFF
        if (ex & WS_EX_LAYERED) and (ex & WS_EX_TRANSPARENT):
            r = wt.RECT()
            user32.GetWindowRect(hwnd, ctypes.byref(r))
            w, h = r.right - r.left, r.bottom - r.top
            if 0 < w <= 400 and 0 < h <= 400:
                best.append((hwnd, w, h))
        return True

    user32.EnumWindows(EnumWindowsProc(cb), 0)
    return best[0] if best else None


def tap_overlay():
    for k in (0x11, 0x12):
        user32.keybd_event(k, 0, 0, 0)
    time.sleep(0.03)
    user32.keybd_event(0x44, 0, 0, 0)
    time.sleep(0.06)
    user32.keybd_event(0x44, 0, 2, 0)
    for k in (0x12, 0x11):
        user32.keybd_event(k, 0, 2, 0)


def cadence(hwnd, y, x0, x1, ms=1500, step=6, dwell=0.002):
    """Polls the window's centre x and returns the gaps between changes."""
    stop = threading.Event()

    def mover():
        while not stop.is_set():
            for x in range(x0, x1, step):
                if stop.is_set():
                    return
                user32.SetCursorPos(x, y)
                if dwell:
                    time.sleep(dwell)

    t = threading.Thread(target=mover, daemon=True)
    t.start()
    changes = []
    last_cx = None
    last_change = time.perf_counter()
    t0 = time.perf_counter()
    while (time.perf_counter() - t0) * 1000 < ms:
        r = wt.RECT()
        user32.GetWindowRect(hwnd, ctypes.byref(r))
        cx = r.left + (r.right - r.left) // 2
        now = time.perf_counter()
        if last_cx is None:
            last_cx = cx
        elif cx != last_cx:
            changes.append((now - last_change) * 1000.0)
            last_cx = cx
            last_change = now
    stop.set()
    return changes


def summarise(tag, gaps):
    if not gaps:
        print(f"  {tag}: the window never moved")
        return
    gaps = sorted(gaps)
    print(f"  {tag}: {len(gaps)} moves, median {gaps[len(gaps)//2]:.1f}ms, "
          f"p90 {gaps[int(len(gaps)*0.9)]:.1f}ms, worst {gaps[-1]:.1f}ms")


def main():
    subprocess.run(["taskkill", "/IM", "ScreenPen.exe", "/F"], capture_output=True)
    time.sleep(1.0)
    cfg = {
        "CursorSpotEnabled": True, "CursorSpotRadius": 30, "CursorSpotRingWidth": 4,
        "CursorSpotSmoothing": 0, "CursorSpotFillColor": "#FF0000",
        "CursorSpotFillAlpha": 90, "CursorSpotRingColor": "#FF00FF",
        "CursorSpotRingAlpha": 255, "CursorRippleEnabled": False,
        "ToggleKey": "Ctrl+Alt+D",
    }
    with open(SETTINGS, "w", encoding="utf-8") as f:
        json.dump(cfg, f, indent=2)

    sw, sh = user32.GetSystemMetrics(0), user32.GetSystemMetrics(1)
    y = sh // 2

    proc = subprocess.Popen([EXE, "--tray"], cwd=os.path.dirname(EXE))
    try:
        time.sleep(3.5)
        spot = find_spot(proc.pid)
        print("spot window:", spot)
        if not spot:
            return 1
        hwnd = spot[0]

        user32.SetCursorPos(sw // 2, y)
        time.sleep(0.5)
        summarise("no overlay, fast  ", cadence(hwnd, y, sw // 2 - 300, sw // 2 + 300))

        tap_overlay()
        time.sleep(1.5)
        print("overlay hwnd:", user32.FindWindowW(None, "ScreenPen Overlay"))
        user32.SetCursorPos(sw // 2, y)
        time.sleep(0.5)

        # Real mice report at 125-1000 Hz. If the loop survives 8 ms spacing but
        # dies at 2 ms, the trigger is message rate; if it dies at both, it is
        # the overlay's presence.
        for dwell, label in ((0.008, "with overlay, 125 Hz"),
                             (0.002, "with overlay, 500 Hz")):
            user32.SetCursorPos(sw // 2, y)
            time.sleep(0.4)
            summarise(label, cadence(hwnd, y, sw // 2 - 300, sw // 2 + 300,
                                     dwell=dwell))
            print("     overlay hung? " + str(bool(user32.IsHungAppWindow(
                user32.FindWindowW(None, "ScreenPen Overlay")))))
    finally:
        try:
            proc.terminate(); proc.wait(timeout=5)
        except Exception:
            pass
    return 0


if __name__ == "__main__":
    sys.exit(main())

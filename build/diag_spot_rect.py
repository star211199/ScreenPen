"""Compares the spot window's real position (GetWindowRect, authoritative) with
where the ring appears on screen (BitBlt, possibly a stale composition).

That distinction is the whole question: if the window rect follows the pointer
but the pixels do not, the app is doing its job and the lag is in what the
compositor is showing. If the rect lags too, the follow loop is the problem.
"""
import ctypes
import ctypes.wintypes as wt
import json
import os
import subprocess
import sys
import time

from PIL import Image, ImageChops

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
EXE = os.path.join(ROOT, "dist", "ScreenPen.exe")
SETTINGS = os.path.join(ROOT, "dist", "ScreenPen.settings.json")

user32 = ctypes.windll.user32
gdi32 = ctypes.windll.gdi32
user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))

GWL_EXSTYLE = -20
WS_EX_LAYERED = 0x00080000
WS_EX_TRANSPARENT = 0x00000020

EnumWindowsProc = ctypes.WINFUNCTYPE(wt.BOOL, wt.HWND, wt.LPARAM)


def grab(x, y, w, h):
    hdc = user32.GetDC(None)
    mem = gdi32.CreateCompatibleDC(hdc)
    bmp = gdi32.CreateCompatibleBitmap(hdc, w, h)
    old = gdi32.SelectObject(mem, bmp)
    gdi32.BitBlt(mem, 0, 0, w, h, hdc, x, y, 0x00CC0020)
    gdi32.SelectObject(mem, old)

    class H(ctypes.Structure):
        _fields_ = [("biSize", ctypes.c_uint32), ("biWidth", ctypes.c_long),
                    ("biHeight", ctypes.c_long), ("biPlanes", ctypes.c_uint16),
                    ("biBitCount", ctypes.c_uint16), ("biCompression", ctypes.c_uint32),
                    ("biSizeImage", ctypes.c_uint32), ("biXPelsPerMeter", ctypes.c_long),
                    ("biYPelsPerMeter", ctypes.c_long), ("biClrUsed", ctypes.c_uint32),
                    ("biClrImportant", ctypes.c_uint32)]

    bi = H()
    bi.biSize = ctypes.sizeof(H)
    bi.biWidth = w
    bi.biHeight = -h
    bi.biPlanes = 1
    bi.biBitCount = 32
    buf = ctypes.create_string_buffer(w * h * 4)
    gdi32.GetDIBits(mem, bmp, 0, h, buf, ctypes.byref(bi), 0)
    gdi32.DeleteObject(bmp)
    gdi32.DeleteDC(mem)
    user32.ReleaseDC(None, hdc)
    return Image.frombuffer("RGBA", (w, h), buf, "raw", "BGRA", 0, 1).convert("RGB")


def ring_x(img, origin_x):
    r, g, b = img.split()
    m = ImageChops.multiply(r.point(lambda v: 255 if v >= 200 else 0),
                            b.point(lambda v: 255 if v >= 200 else 0))
    m = ImageChops.multiply(m, g.point(lambda v: 255 if v <= 100 else 0))
    bb = m.getbbox()
    return None if bb is None else (bb[0] + bb[2]) / 2.0 + origin_x


def find_spot_windows(pid):
    """Top-level layered+transparent windows owned by pid, with their rects."""
    out = []
    target = []

    def cb(hwnd, lparam):
        owner = wt.DWORD()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
        if owner.value != pid:
            return True
        ex = user32.GetWindowLongW(hwnd, GWL_EXSTYLE) & 0xFFFFFFFF
        if not (ex & WS_EX_LAYERED):
            return True
        if not (ex & WS_EX_TRANSPARENT):
            return True
        r = wt.RECT()
        user32.GetWindowRect(hwnd, ctypes.byref(r))
        w, h = r.right - r.left, r.bottom - r.top
        if w <= 0 or h <= 0:
            return True
        out.append((hwnd, r.left, r.top, w, h))
        return True

    user32.EnumWindows(EnumWindowsProc(cb), 0)
    return out


def tap_overlay():
    for k in (0x11, 0x12):
        user32.keybd_event(k, 0, 0, 0)
    time.sleep(0.03)
    user32.keybd_event(0x44, 0, 0, 0)
    time.sleep(0.06)
    user32.keybd_event(0x44, 0, 2, 0)
    for k in (0x12, 0x11):
        user32.keybd_event(k, 0, 2, 0)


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
    box = (sw // 2 - 800, y - 220, 1600, 440)

    proc = subprocess.Popen([EXE, "--tray"], cwd=os.path.dirname(EXE))
    try:
        time.sleep(3.5)
        print("spot windows:", [(hex(w[0]), w[3], w[4]) for w in find_spot_windows(proc.pid)])

        user32.SetCursorPos(sw // 2, y)
        time.sleep(0.3)
        tap_overlay()
        time.sleep(1.5)
        print("overlay hwnd:", user32.FindWindowW(None, "ScreenPen Overlay"))

        for tag in ("overlay", "no-overlay"):
            if tag == "no-overlay":
                tap_overlay()
                time.sleep(1.2)
                print("overlay hwnd now:", user32.FindWindowW(None, "ScreenPen Overlay"))

            user32.SetCursorPos(sw // 2 + 500, y)
            time.sleep(0.8)
            print(f"-- {tag} --")
            rows = []
            for i in range(30):
                px = sw // 2 + 500 - i * 10
                user32.SetCursorPos(px, y)
                wins = find_spot_windows(proc.pid)
                spot = max(wins, key=lambda w: w[3] * w[4]) if wins else None
                win_cx = (spot[1] + spot[3] / 2.0) if spot else None
                rx = ring_x(grab(*box), box[0])
                rows.append((px,
                             None if win_cx is None else win_cx - px,
                             None if rx is None else rx - px))
            print("   pointer  window_rect_offset  screen_pixel_offset")
            for px, wo, so in rows[::3]:
                print(f"   {px:5d}    " +
                      (f"{wo:+7.0f}" if wo is not None else "   none") + "            " +
                      (f"{so:+7.0f}" if so is not None else "   none"))
    finally:
        try:
            proc.terminate(); proc.wait(timeout=5)
        except Exception:
            pass
    return 0


if __name__ == "__main__":
    sys.exit(main())

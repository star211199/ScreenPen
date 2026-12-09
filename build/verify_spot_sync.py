"""Measures how far the 浮标 trails the pointer on the real desktop, with and
without 画笔模式 (the annotation overlay) running.

The user's report: "画笔和浮标同时开启的时候，浮标不能够和画笔同步移动，浮标会有
很大的延迟".

The in-process probe (spotlag_probe.cs) measures the cadence of the follow loop.
That is necessary but not sufficient: UpdateLayeredWindow hands the bitmap to the
compositor, so the loop can be ticking perfectly while what is *on screen* is
several frames stale. Only an external grab can tell the two apart, and the app's
own capture path hides the circle before grabbing, so this uses raw GDI BitBlt
from another process.

Method: drag the pointer across the screen in fixed 10 px steps and, immediately
after each step, grab a box around where the pointer now is and find the ring by
its colour. dx = (ring centre) - (pointer) is how far the circle is behind.
Reported as median / max / lost-count per phase.

Run: python build\\verify_spot_sync.py
"""
import ctypes
import json
import os
import shutil
import subprocess
import sys
import time

from PIL import Image, ImageChops

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
EXE = os.path.join(ROOT, "dist", "ScreenPen.exe")
SETTINGS = os.path.join(ROOT, "dist", "ScreenPen.settings.json")
SHOTS = os.path.join(ROOT, "build", "shots")

user32 = ctypes.windll.user32
gdi32 = ctypes.windll.gdi32
user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))

fails = []
checks = 0


def check(name, ok, detail=""):
    global checks
    checks += 1
    if not ok:
        fails.append(name)
    print(f"  [{'PASS' if ok else 'FAIL'}] {name}" + (f"  ({detail})" if detail else ""))


class POINT(ctypes.Structure):
    _fields_ = [("x", ctypes.c_long), ("y", ctypes.c_long)]


def grab(x, y, w, h):
    hdc = user32.GetDC(None)
    mem = gdi32.CreateCompatibleDC(hdc)
    bmp = gdi32.CreateCompatibleBitmap(hdc, w, h)
    old = gdi32.SelectObject(mem, bmp)
    # SRCCOPY only: CAPTUREBLT is what makes layered windows appear in the grab,
    # and the whole point is to see the desktop the way a viewer sees it.
    gdi32.BitBlt(mem, 0, 0, w, h, hdc, x, y, 0x00CC0020)
    gdi32.SelectObject(mem, old)

    class BITMAPINFOHEADER(ctypes.Structure):
        _fields_ = [("biSize", ctypes.c_uint32), ("biWidth", ctypes.c_long),
                    ("biHeight", ctypes.c_long), ("biPlanes", ctypes.c_uint16),
                    ("biBitCount", ctypes.c_uint16), ("biCompression", ctypes.c_uint32),
                    ("biSizeImage", ctypes.c_uint32), ("biXPelsPerMeter", ctypes.c_long),
                    ("biYPelsPerMeter", ctypes.c_long), ("biClrUsed", ctypes.c_uint32),
                    ("biClrImportant", ctypes.c_uint32)]

    bi = BITMAPINFOHEADER()
    bi.biSize = ctypes.sizeof(BITMAPINFOHEADER)
    bi.biWidth = w
    bi.biHeight = -h
    bi.biPlanes = 1
    bi.biBitCount = 32
    bi.biCompression = 0

    buf = ctypes.create_string_buffer(w * h * 4)
    gdi32.GetDIBits(mem, bmp, 0, h, buf, ctypes.byref(bi), 0)
    gdi32.DeleteObject(bmp)
    gdi32.DeleteDC(mem)
    user32.ReleaseDC(None, hdc)
    return Image.frombuffer("RGBA", (w, h), buf, "raw", "BGRA", 0, 1).convert("RGB")


def ring_centre(img):
    """Centre of the magenta ring, or None if it is not in the frame.

    Magenta (#FF00FF) is used precisely because it is rare on a desktop: a white
    or blue ring would match window chrome and quietly measure the wrong thing.

    Built from ImageChops/point() rather than a Python pixel loop: a per-pixel
    loop over a 640x440 grab takes tens of milliseconds, which would make the
    measurement slower than the thing being measured.
    """
    r, g, b = img.split()
    mask = ImageChops.multiply(
        r.point(lambda v: 255 if v >= 200 else 0),
        b.point(lambda v: 255 if v >= 200 else 0))
    mask = ImageChops.multiply(
        mask, g.point(lambda v: 255 if v <= 100 else 0))

    bbox = mask.getbbox()
    if bbox is None:
        return None
    if mask.histogram()[255] < 40:      # not enough ring pixels to trust
        return None
    return ((bbox[0] + bbox[2]) / 2.0, (bbox[1] + bbox[3]) / 2.0)


def start_app():
    # The app is single-instance: a second launch just asks the first one to
    # show its settings dialog and exits, so the measurement would silently run
    # against a stale process with a stale config. Clear the field first.
    subprocess.run(["taskkill", "/IM", "ScreenPen.exe", "/F"],
                   capture_output=True)
    time.sleep(1.0)
    return subprocess.Popen([EXE, "--tray"], cwd=os.path.dirname(EXE))


def stop_app(proc):
    try:
        proc.terminate()
        proc.wait(timeout=5)
    except Exception:
        try:
            proc.kill()
        except Exception:
            pass
    time.sleep(0.8)


def write_cfg(cfg):
    with open(SETTINGS, "w", encoding="utf-8") as f:
        json.dump(cfg, f, ensure_ascii=False, indent=2)


def tap(vk, mods=()):
    for m in mods:
        user32.keybd_event(m, 0, 0, 0)
    time.sleep(0.03)
    user32.keybd_event(vk, 0, 0, 0)
    time.sleep(0.06)
    user32.keybd_event(vk, 0, 2, 0)
    for m in reversed(mods):
        user32.keybd_event(m, 0, 2, 0)
    time.sleep(0.6)


VK_CTRL, VK_ALT, VK_D = 0x11, 0x12, 0x44


def sweep(x0, x1, y, step, half_w, half_h):
    """Drags the pointer along y and samples the ring's position after each step.

    Returns (offsets, lost). An offset is ring_centre_x - pointer_x: positive
    means the circle is to the right of the pointer, i.e. it has not caught up
    with a leftward drag.
    """
    offsets = []
    lost = 0
    direction = 1 if x1 > x0 else -1
    x = x0
    while (x - x1) * direction < 0:
        user32.SetCursorPos(x, y)
        img = grab(x - half_w, y - half_h, half_w * 2, half_h * 2)
        c = ring_centre(img)
        if c is None:
            lost += 1
        else:
            offsets.append(c[0] - half_w)      # centre of the grab == pointer
        x += step * direction
    return offsets, lost


def report(tag, offsets, lost, limit_px):
    if not offsets:
        check(f"{tag}: the circle is visible while the pointer moves", False,
              f"never found it in {lost} frames")
        return
    offsets = sorted(abs(o) for o in offsets)
    med = offsets[len(offsets) // 2]
    mx = offsets[-1]
    print(f"        {tag}: median trail {med:.0f}px, worst {mx:.0f}px, "
          f"lost {lost}/{lost + len(offsets)} frames")
    check(f"{tag}: the circle stays glued to the pointer",
          med <= limit_px and mx <= limit_px * 2.5,
          f"median {med:.0f}px, worst {mx:.0f}px")


def main():
    if not os.path.exists(EXE):
        print("missing dist\\ScreenPen.exe; run build\\build.ps1 first")
        return 1
    os.makedirs(SHOTS, exist_ok=True)

    backup = SETTINGS + ".spotsync_backup"
    had = os.path.exists(SETTINGS)
    if had:
        shutil.copyfile(SETTINGS, backup)

    origin = POINT()
    user32.GetCursorPos(ctypes.byref(origin))

    base = {
        "CursorSpotEnabled": True,
        "CursorSpotRadius": 30,
        "CursorSpotRingWidth": 4,
        "CursorSpotSmoothing": 0,
        "CursorSpotFillColor": "#FF0000",
        "CursorSpotFillAlpha": 90,
        "CursorSpotRingColor": "#FF00FF",
        "CursorSpotRingAlpha": 255,
        "CursorRippleEnabled": False,
        "ToggleKey": "Ctrl+Alt+D",
    }
    write_cfg(base)

    sw = user32.GetSystemMetrics(0)
    sh = user32.GetSystemMetrics(1)
    y = sh // 2
    x_from, x_to = sw // 2 + 400, sw // 2 - 400

    # A 30 px authored radius is 60 px at 200% DPI. Allow a full frame of trail
    # (the loop runs at 15.6 ms and a drag covers ~1500 px/s, so ~24 px) plus
    # slack; anything beyond that is the defect the user is reporting.
    limit = 60

    proc = None
    try:
        proc = start_app()
        time.sleep(3.5)

        # ---- rest state: the circle must be exactly on the pointer -----
        user32.SetCursorPos(x_from, y)
        time.sleep(0.8)
        img = grab(x_from - 300, y - 200, 600, 400)
        c = ring_centre(img)
        img.save(os.path.join(SHOTS, "63_sync_rest.png"))
        check("at rest the circle sits on the pointer",
              c is not None and abs(c[0] - 300) <= 4 and abs(c[1] - 200) <= 4,
              "not found" if c is None else f"offset {c[0]-300:+.0f},{c[1]-200:+.0f}")

        # ---- phase 1: no annotation overlay ---------------------------
        print()
        print("-- 1. 浮标 alone --")
        off1, lost1 = sweep(x_from, x_to, y, 10, 320, 220)
        report("spot alone, dragging left", off1, lost1, limit)
        back1, backlost1 = sweep(x_to, x_from, y, 10, 320, 220)
        report("spot alone, dragging right", back1, backlost1, limit)

        # ---- phase 2: with 画笔模式 on --------------------------------
        print()
        print("-- 2. 浮标 + 画笔模式 (annotation overlay) --")
        user32.SetCursorPos(sw // 2, y)
        time.sleep(0.4)
        tap(VK_D, (VK_CTRL, VK_ALT))
        time.sleep(1.2)

        # Confirm the overlay really opened, rather than silently doing nothing.
        hwnd = user32.FindWindowW(None, "ScreenPen Overlay")
        check("the annotation overlay is actually open", bool(hwnd),
              "ScreenPen Overlay not found" if not hwnd else f"hwnd=0x{hwnd:X}")

        img = grab(sw // 2 - 300, y - 200, 600, 400)
        img.save(os.path.join(SHOTS, "64_sync_overlay.png"))

        # Parked pointer, overlay up: separates a *spatial* offset (the circle
        # drawn somewhere other than the pointer) from a *temporal* one (the
        # circle drawn at the right place, late). A parked pointer cannot be
        # late, so any offset here is spatial.
        user32.SetCursorPos(sw // 2, y)
        time.sleep(0.9)
        c = ring_centre(grab(sw // 2 - 300, y - 200, 600, 400))
        check("with the overlay up, a parked circle still sits on the pointer",
              c is not None and abs(c[0] - 300) <= 6 and abs(c[1] - 200) <= 6,
              "not found" if c is None else f"offset {c[0]-300:+.0f},{c[1]-200:+.0f}")

        # Both directions: a lag reverses sign with the direction of travel,
        # a constant offset does not. One sweep alone cannot tell them apart.
        left, lostL = sweep(x_from, x_to, y, 10, 320, 220)
        right, lostR = sweep(x_to, x_from, y, 10, 320, 220)
        report("with 画笔模式, dragging left", left, lostL, limit)
        report("with 画笔模式, dragging right", right, lostR, limit)

        if left and right:
            ml = sorted(left)[len(left) // 2]          # signed medians
            mr = sorted(right)[len(right) // 2]
            print(f"        signed median: left drag {ml:+.0f}px, right drag {mr:+.0f}px")
            check("the trail reverses with the direction of travel (a lag, not an offset)",
                  ml * mr < 0 or (abs(ml) < 12 and abs(mr) < 12),
                  f"{ml:+.0f} / {mr:+.0f}")

        off2, lost2 = left, lostL
        report("with 画笔模式", off2, lost2, limit)

        # ---- the two phases must not differ materially ----------------
        print()
        if off1 and off2:
            m1 = sorted(abs(o) for o in off1)[len(off1) // 2]
            m2 = sorted(abs(o) for o in off2)[len(off2) // 2]
            check("turning 画笔模式 on does not make the circle trail further",
                  m2 <= max(m1 * 2.0, m1 + 12),
                  f"{m1:.0f}px alone -> {m2:.0f}px with the overlay")

        # Close the overlay so the next phase is clean.
        tap(VK_D, (VK_CTRL, VK_ALT))
        time.sleep(0.8)
    finally:
        if proc is not None:
            stop_app(proc)
        user32.SetCursorPos(origin.x, origin.y)
        if had:
            shutil.copyfile(backup, SETTINGS)
            os.remove(backup)
        elif os.path.exists(SETTINGS):
            os.remove(SETTINGS)

    print()
    if fails:
        print(f"=== FAILED: {checks - len(fails)}/{checks} passed ===")
        for f in fails:
            print("   " + f)
        return 1
    print(f"=== {checks}/{checks} spot sync checks passed ===")
    return 0


if __name__ == "__main__":
    sys.exit(main())

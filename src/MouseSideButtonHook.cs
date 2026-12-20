using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace ScreenPen
{
    /// <summary>What a mouse side button should do.</summary>
    public enum SideButtonAction
    {
        None = 0,
        Copy = 1,
        Paste = 2
    }

    /// <summary>
    /// Pure decision logic for the side-button remap, kept free of P/Invoke so
    /// build/mouse_side_probe.cs can exercise every branch without a real
    /// mouse, a real hook, or a desktop session.
    /// </summary>
    public static class MouseSideButtonLogic
    {
        public const int WM_XBUTTONDOWN = 0x020B;
        public const int WM_XBUTTONUP = 0x020C;
        public const int WM_XBUTTONDBLCLK = 0x020D;

        /// <summary>mouseData high word value for the back (rear) thumb button.</summary>
        public const int XBUTTON1 = 0x0001;
        /// <summary>mouseData high word value for the forward (front) thumb button.</summary>
        public const int XBUTTON2 = 0x0002;

        /// <summary>MSLLHOOKSTRUCT.flags bit: the event was injected, not physical.</summary>
        public const uint LLMHF_INJECTED = 0x00000001;
        /// <summary>MSLLHOOKSTRUCT.flags bit: injected by a lower-integrity process.</summary>
        public const uint LLMHF_LOWER_IL_INJECTED = 0x00000002;

        /// <summary>
        /// Which physical button an MSLLHOOKSTRUCT.mouseData describes, or 0
        /// when it is not a side button at all. The button identity lives in
        /// the HIGH word; the low word is wheel/button state noise here.
        /// </summary>
        public static int ButtonOf(uint mouseData)
        {
            int hi = (int)((mouseData >> 16) & 0xFFFF);
            if (hi == XBUTTON1 || hi == XBUTTON2) return hi;
            return 0;
        }

        public static bool IsXButtonMessage(int msg)
        {
            return msg == WM_XBUTTONDOWN || msg == WM_XBUTTONUP ||
                   msg == WM_XBUTTONDBLCLK;
        }

        /// <summary>
        /// The action for one side button. Default mapping: back (XButton1)
        /// copies, forward (XButton2) pastes - copy is the one you reach for
        /// first and the rear button is the easier thumb target. Swapped
        /// exchanges them for mice whose buttons sit the other way round.
        /// </summary>
        public static SideButtonAction ActionFor(int button, bool swapped)
        {
            if (button == XBUTTON1) return swapped ? SideButtonAction.Paste : SideButtonAction.Copy;
            if (button == XBUTTON2) return swapped ? SideButtonAction.Copy : SideButtonAction.Paste;
            return SideButtonAction.None;
        }

        /// <summary>
        /// Whether one hook event should be swallowed and turned into
        /// copy/paste. Every "no" here is deliberate:
        ///
        ///  - disabled / not a side button: obviously not ours.
        ///  - injected events: another remapper (or our own synthesis, if it
        ///    ever grew a mouse path) already decided what this means;
        ///    re-mapping it would double-trigger.
        ///  - our own window in the foreground: the settings test pad needs to
        ///    *see* the raw side buttons, and inside the annotation overlay a
        ///    side button must not turn into Ctrl+C/Ctrl+V against the canvas
        ///    (Ctrl+C there already means "copy the annotated image", which is
        ///    a different promise).
        ///  - Alt, Win or Shift held: those chords are meaningful in other
        ///    apps, and synthesising Ctrl+C while Alt/Shift is physically
        ///    down would deliver Alt+Ctrl+C / Ctrl+Shift+C, which is
        ///    neither copy nor the user's chord. Pass the original through.
        /// </summary>
        public static bool ShouldHandle(bool enabled, int msg, uint mouseData,
                                        uint flags, bool foregroundIsOwnProcess,
                                        bool modifierChordDown)
        {
            if (!enabled) return false;
            if (!IsXButtonMessage(msg)) return false;
            if (ButtonOf(mouseData) == 0) return false;
            if ((flags & (LLMHF_INJECTED | LLMHF_LOWER_IL_INJECTED)) != 0) return false;
            if (foregroundIsOwnProcess) return false;
            if (modifierChordDown) return false;
            return true;
        }

        /// <summary>Virtual-key code for an action's letter key, or 0.</summary>
        public static int VirtualKeyFor(SideButtonAction action)
        {
            if (action == SideButtonAction.Copy) return 0x43;   // VK_C
            if (action == SideButtonAction.Paste) return 0x56;  // VK_V
            return 0;
        }
    }

    /// <summary>
    /// Global WH_MOUSE_LL hook that remaps the two mouse side buttons to
    /// copy (Ctrl+C) and paste (Ctrl+V).
    ///
    /// Why a hook and not polling (the CursorSpot approach): polling
    /// GetAsyncKeyState can *observe* a side button but cannot stop the
    /// browser from also treating it as Back/Forward. Suppressing the
    /// original behaviour requires returning non-zero from a low-level hook
    /// callback, so a hook is the only mechanism that satisfies "side button
    /// copies instead of navigating".
    ///
    /// The callback does the minimum possible work - classify, remember,
    /// post - because Windows silently removes a low-level hook whose
    /// callback exceeds LowLevelHooksTimeout. SendInput runs afterwards on
    /// the UI thread. Both the down and the up are swallowed: delivering an
    /// up whose down was eaten leaves some apps with a stuck button state.
    ///
    /// Known limits, documented for the user rather than hidden:
    ///  - A foreground app running elevated (as administrator) will not
    ///    receive the synthesised Ctrl+C/V from a non-elevated ScreenPen
    ///    (UIPI). The side button is still swallowed, so in that one case
    ///    the press does nothing; running ScreenPen elevated fixes it.
    ///  - Mice whose vendor driver already remaps the side buttons in
    ///    firmware/software never deliver WM_XBUTTON* to Windows, so there
    ///    is nothing here to intercept.
    /// </summary>
    sealed class MouseSideButtonHook : IDisposable
    {
        const int WH_MOUSE_LL = 14;
        const int VK_CONTROL = 0x11;
        const int VK_MENU = 0x12;    // Alt
        const int VK_SHIFT = 0x10;
        const int VK_LWIN = 0x5B;
        const int VK_RWIN = 0x5C;
        const uint KEYEVENTF_KEYUP = 0x0002;
        const uint INPUT_KEYBOARD = 1;

        /// <summary>Stamped into dwExtraInfo so our own keystrokes are recognisable.</summary>
        static readonly IntPtr ExtraInfoTag = new IntPtr(0x53504E31); // "SPN1"

        [StructLayout(LayoutKind.Sequential)]
        struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        // INPUT is a union whose size and field offsets differ between x86
        // (28 bytes, keyboard arm at offset 4) and x64 (40 bytes, arm at
        // offset 8). Rather than an explicit-layout struct that is only
        // correct on one architecture, SendCopyPaste builds the native
        // buffer byte by byte from IntPtr.Size, so the same source is right
        // on both. Getting cbSize wrong makes SendInput fail outright.

        delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll", SetLastError = true)]
        static extern uint SendInput(uint nInputs, byte[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        IntPtr _handle;

        /// <summary>
        /// Held in a field: native code is the only other reference, and the
        /// GC does not trace it. A local delegate would be collected and the
        /// next side-button press would jump into freed memory.
        /// </summary>
        HookProc _proc;

        SynchronizationContext _ctx;
        volatile bool _enabled;
        volatile bool _swapped;
        readonly uint _ownPid;

        public MouseSideButtonHook()
        {
            _ownPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        }

        public bool IsInstalled { get { return _handle != IntPtr.Zero; } }
        public bool Enabled { get { return _enabled; } }

        /// <summary>
        /// Applies the settings: installs the hook when enabling, removes it
        /// when disabling (no hook at all while the feature is off, so the
        /// common case costs nothing and observes nothing). Returns false
        /// only when enabling was requested but the hook could not be placed,
        /// so the caller can tell the user instead of silently doing nothing.
        /// </summary>
        public bool ApplySettings(Settings cfg)
        {
            if (cfg == null) return true;
            _swapped = cfg.MouseSideButtonsSwapped;
            if (!cfg.MouseSideButtonsEnabled)
            {
                _enabled = false;
                Uninstall();
                return true;
            }
            _enabled = true;
            return Install();
        }

        bool Install()
        {
            if (_handle != IntPtr.Zero) return true;
            try
            {
                _ctx = SynchronizationContext.Current;
                _proc = new HookProc(Callback);
                _handle = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
                if (_handle == IntPtr.Zero) _proc = null;
                return _handle != IntPtr.Zero;
            }
            catch
            {
                _handle = IntPtr.Zero;
                _proc = null;
                return false;
            }
        }

        void Uninstall()
        {
            IntPtr h = _handle;
            _handle = IntPtr.Zero;
            if (h == IntPtr.Zero) return;
            try { UnhookWindowsHookEx(h); }
            catch { }
            _proc = null;
            _ctx = null;
        }

        IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (MouseSideButtonLogic.IsXButtonMessage(msg))
                {
                    try
                    {
                        MSLLHOOKSTRUCT m = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(
                            lParam, typeof(MSLLHOOKSTRUCT));
                        int button = MouseSideButtonLogic.ButtonOf(m.mouseData);
                        bool isDown = msg == MouseSideButtonLogic.WM_XBUTTONDOWN;
                        bool handle;
                        if (!isDown && button >= 1 && button <= 2 &&
                            _swallowedDown[button])
                        {
                            handle = true;   // pair with the swallowed down
                            if (msg == MouseSideButtonLogic.WM_XBUTTONUP)
                                _swallowedDown[button] = false;
                        }
                        else
                        {
                            handle = MouseSideButtonLogic.ShouldHandle(
                                _enabled, msg, m.mouseData, m.flags,
                                ForegroundIsOwnProcess(), ModifierChordDown());
                            if (isDown && button >= 1 && button <= 2)
                                _swallowedDown[button] = handle;
                        }
                        if (handle)
                        {
                            if (isDown)
                            {
                                SideButtonAction action = MouseSideButtonLogic.ActionFor(
                                    button, _swapped);
                                if (action != SideButtonAction.None)
                                    PostAction(action);
                            }
                            // Swallow down, up and double-click alike.
                            return (IntPtr)1;
                        }
                    }
                    catch
                    {
                        // A throwing hook callback is worse than a missed
                        // remap: fall through and let the original event live.
                    }
                }
            }
            return CallNextHookEx(_handle, nCode, wParam, lParam);
        }

        bool ForegroundIsOwnProcess()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                uint pid;
                GetWindowThreadProcessId(fg, out pid);
                return pid == _ownPid;
            }
            catch { return false; }
        }

        static bool KeyDown(int vk)
        {
            try { return (GetAsyncKeyState(vk) & 0x8000) != 0; }
            catch { return false; }
        }

        static bool ModifierChordDown()
        {
            return KeyDown(VK_MENU) || KeyDown(VK_LWIN) ||
                   KeyDown(VK_RWIN) || KeyDown(VK_SHIFT);
        }

        // Buttons whose DOWN we swallowed. The matching UP must be
        // swallowed too even if modifiers/foreground changed meanwhile,
        // and an UP whose DOWN passed through must pass through as well -
        // deciding each event independently produced unpaired XButton
        // events that left apps with stuck button state.
        readonly bool[] _swallowedDown = new bool[3];

        void PostAction(SideButtonAction action)
        {
            SynchronizationContext ctx = _ctx;
            if (ctx != null)
            {
                ctx.Post(delegate { SendCopyPaste(action); }, null);
            }
            else
            {
                // No UI context captured (should not happen: ApplySettings is
                // called from the UI thread). SendInput is thread-safe, so
                // doing it inline is still correct, just less tidy.
                SendCopyPaste(action);
            }
        }

        /// <summary>
        /// Synthesises Ctrl+C or Ctrl+V. When the user is already holding
        /// Ctrl physically, only the letter is sent - pressing and releasing
        /// a synthetic Ctrl would drop their real modifier mid-chord.
        /// </summary>
        internal static bool SendCopyPaste(SideButtonAction action)
        {
            int vk = MouseSideButtonLogic.VirtualKeyFor(action);
            if (vk == 0) return false;
            try
            {
                bool ctrlHeld = KeyDown(VK_CONTROL);
                int count = ctrlHeld ? 2 : 4;
                int size = NativeInputSize;
                byte[] buffer = new byte[size * count];
                int i = 0;
                if (!ctrlHeld) WriteKeyInput(buffer, i++ * size, VK_CONTROL, false);
                WriteKeyInput(buffer, i++ * size, vk, false);
                WriteKeyInput(buffer, i++ * size, vk, true);
                if (!ctrlHeld) WriteKeyInput(buffer, i++ * size, VK_CONTROL, true);
                uint sent = SendInput((uint)count, buffer, size);
                if (sent != (uint)count && !ctrlHeld && sent > 0)
                {
                    // Partial injection may have pressed Ctrl without its
                    // release; a stuck synthetic Ctrl would corrupt every
                    // later keystroke. Best-effort release.
                    byte[] release = new byte[size];
                    WriteKeyInput(release, 0, VK_CONTROL, true);
                    SendInput(1, release, size);
                }
                return sent == (uint)count;
            }
            catch { return false; }
        }

        /// <summary>Native sizeof(INPUT): 40 on x64, 28 on x86.</summary>
        static int NativeInputSize
        {
            get { return IntPtr.Size == 8 ? 40 : 28; }
        }

        /// <summary>
        /// Writes one keyboard INPUT at <paramref name="offset"/>:
        /// type (INPUT_KEYBOARD), then KEYBDINPUT { wVk, wScan, dwFlags,
        /// time, dwExtraInfo } at the union offset (pointer-sized).
        /// </summary>
        static void WriteKeyInput(byte[] buffer, int offset, int vk, bool up)
        {
            WriteU32(buffer, offset, INPUT_KEYBOARD);
            int ki = offset + IntPtr.Size;
            WriteU16(buffer, ki, (ushort)vk);
            WriteU16(buffer, ki + 2, 0);
            WriteU32(buffer, ki + 4, up ? KEYEVENTF_KEYUP : 0);
            WriteU32(buffer, ki + 8, 0);
            // dwExtraInfo follows the time field, pointer-aligned.
            int extra = ki + (IntPtr.Size == 8 ? 16 : 12);
            long tag = ExtraInfoTag.ToInt64();
            for (int b = 0; b < IntPtr.Size; b++)
                buffer[extra + b] = (byte)((tag >> (8 * b)) & 0xFF);
        }

        static void WriteU16(byte[] buffer, int offset, ushort v)
        {
            buffer[offset] = (byte)(v & 0xFF);
            buffer[offset + 1] = (byte)((v >> 8) & 0xFF);
        }

        static void WriteU32(byte[] buffer, int offset, uint v)
        {
            buffer[offset] = (byte)(v & 0xFF);
            buffer[offset + 1] = (byte)((v >> 8) & 0xFF);
            buffer[offset + 2] = (byte)((v >> 16) & 0xFF);
            buffer[offset + 3] = (byte)((v >> 24) & 0xFF);
        }

        /// <summary>
        /// Test seam: byte size of the INPUT struct as marshalled, so a probe
        /// can prove it matches the native union (40 bytes on x64, 28 on x86)
        /// instead of trusting the layout above.
        /// </summary>
        internal static int InputStructSizeForTest
        {
            get { return NativeInputSize; }
        }

        public void Dispose()
        {
            _enabled = false;
            Uninstall();
        }
    }
}

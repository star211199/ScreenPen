using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScreenPen
{
    /// <summary>
    /// ScreenPen design system (v1.3.0).
    ///
    /// The visual language is modelled on modern desktop consoles such as
    /// MiraiHub's admin UI: a cool-grey canvas, a deep ink-blue navigation
    /// rail, one indigo brand colour, a strict radius scale (cards 14,
    /// controls 8, chips 6, pills fully round), a 4px spacing rhythm and
    /// 120/180/260ms motion tokens. Floating surfaces that sit on top of
    /// arbitrary screen content (tray menu, draw HUD, region toolbar, pin
    /// chrome) stay dark "islands" so they read on any background and never
    /// fight the annotation colours.
    ///
    /// Every colour in the app comes from here. Before v1.2.0 colours were
    /// scattered as one-off Color.FromArgb calls; v1.2.0 centralised them
    /// into an amber-on-dark palette; v1.3.0 replaces that palette and adds
    /// the shared drawing helpers + owner-drawn controls below so buttons,
    /// toggles, cards and menus all speak the same language.
    ///
    /// Compiled with the .NET Framework csc (C# 5): no interpolation, no
    /// null-conditional operators, no expression-bodied members.
    /// </summary>
    static class Theme
    {
        // ---- light canvas (settings window, result dialogs) ---------------
        public static readonly Color Bg = Color.FromArgb(255, 243, 245, 248);          // #F3F5F8
        public static readonly Color Card = Color.FromArgb(255, 255, 255, 255);        // #FFFFFF
        public static readonly Color CardAlt = Color.FromArgb(255, 247, 248, 250);     // #F7F8FA
        public static readonly Color CardHover = Color.FromArgb(255, 241, 243, 247);   // #F1F3F7
        public static readonly Color Border = Color.FromArgb(255, 227, 230, 236);      // #E3E6EC
        public static readonly Color BorderSoft = Color.FromArgb(255, 237, 239, 243);  // #EDEFF3
        public static readonly Color BorderStrong = Color.FromArgb(255, 205, 210, 219);// #CDD2DB
        public static readonly Color TextMain = Color.FromArgb(255, 23, 26, 33);       // #171A21
        public static readonly Color TextSub = Color.FromArgb(255, 91, 100, 114);      // #5B6472
        public static readonly Color TextFaint = Color.FromArgb(255, 154, 161, 173);   // #9AA1AD
        public static readonly Color InputBg = Color.FromArgb(255, 247, 248, 250);     // #F7F8FA
        public static readonly Color InputFocusBg = Color.FromArgb(255, 255, 255, 255);

        // ---- brand + semantics ---------------------------------------------
        public static readonly Color Accent = Color.FromArgb(255, 49, 72, 200);         // #3148C8
        public static readonly Color AccentHover = Color.FromArgb(255, 40, 57, 166);   // #2839A6
        public static readonly Color AccentPressed = Color.FromArgb(255, 31, 46, 133); // #1F2E85
        public static readonly Color AccentSoft = Color.FromArgb(255, 232, 235, 250);  // #E8EBFA
        public static readonly Color AccentRing = Color.FromArgb(255, 199, 205, 242);  // #C7CDF2
        public static readonly Color AccentBright = Color.FromArgb(255, 125, 143, 255);// #7D8FFF
        public static readonly Color AccentGradientEnd = Color.FromArgb(255, 91, 108, 240); // #5B6CF0
        public static readonly Color OnAccent = Color.FromArgb(255, 255, 255, 255);
        public static readonly Color Success = Color.FromArgb(255, 20, 134, 106);      // #14866A
        public static readonly Color SuccessSoft = Color.FromArgb(255, 227, 243, 238);
        public static readonly Color Warning = Color.FromArgb(255, 183, 121, 31);      // #B7791F
        public static readonly Color WarningSoft = Color.FromArgb(255, 250, 241, 222);
        public static readonly Color Danger = Color.FromArgb(255, 200, 56, 43);        // #C8382B
        public static readonly Color DangerSoft = Color.FromArgb(255, 250, 233, 231);  // #FAE9E7

        // ---- navigation rail (always deep ink blue) ------------------------
        public static readonly Color NavBg = Color.FromArgb(255, 18, 24, 41);          // #121829
        public static readonly Color NavBgDeep = Color.FromArgb(255, 13, 18, 32);      // #0D1220
        public static readonly Color NavText = Color.FromArgb(255, 231, 234, 243);     // #E7EAF3
        public static readonly Color NavMuted = Color.FromArgb(255, 140, 148, 171);    // #8C94AB
        public static readonly Color NavFaint = Color.FromArgb(255, 104, 113, 138);
        public static readonly Color NavHover = Color.FromArgb(255, 28, 36, 56);       // #1C2438
        public static readonly Color NavActive = Color.FromArgb(255, 42, 51, 80);      // #2A3350
        public static readonly Color NavInputBg = Color.FromArgb(255, 27, 35, 56);    // #1B2338
        public static readonly Color NavBorder = Color.FromArgb(255, 35, 44, 68);      // #232C44

        // ---- floating islands (tray / HUD / toolbar / pin / picker) --------
        public static readonly Color IslandBg = Color.FromArgb(255, 20, 27, 46);       // #141B2E
        public static readonly Color IslandBgAlpha = Color.FromArgb(242, 18, 24, 41);
        public static readonly Color IslandBorder = Color.FromArgb(255, 46, 56, 82);   // #2E3852
        public static readonly Color IslandText = Color.FromArgb(255, 231, 234, 243);
        public static readonly Color IslandMuted = Color.FromArgb(255, 140, 148, 171);
        public static readonly Color IslandHover = Color.FromArgb(255, 35, 44, 68);    // #232C44
        public static readonly Color IslandActive = Color.FromArgb(255, 44, 55, 96);   // #2C3760
        public static readonly Color IslandSeparator = Color.FromArgb(255, 38, 47, 71);// #262F47

        // ---- radius + motion tokens -----------------------------------------
        public const float RadiusCard = 14f;
        public const float RadiusControl = 8f;
        public const float RadiusChip = 6f;
        public const int MotionHoverMs = 120;
        public const int MotionFloatMs = 180;
        public const int MotionWindowMs = 260;

        public const string UiFontName = "Microsoft YaHei UI";
        public const string MonoFontName = "Consolas";

        /// <summary>
        /// A fresh Font every call. Sharing one static Font across controls
        /// is a use-after-dispose trap: a control disposes the font it owns
        /// when it is destroyed, which would blank every other control still
        /// referencing the shared instance.
        /// </summary>
        public static Font Ui(float size)
        {
            return new Font(UiFontName, size);
        }

        public static Font Ui(float size, FontStyle style)
        {
            return new Font(UiFontName, size, style);
        }

        public static Font Mono(float size)
        {
            return new Font(MonoFontName, size);
        }

        // ---- drawing helpers -------------------------------------------------

        /// <summary>Rounded-rectangle path; caller owns and disposes it.</summary>
        public static GraphicsPath RoundPath(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            GraphicsPath gp = new GraphicsPath();
            if (d <= 0.5f)
            {
                gp.AddRectangle(r);
                return gp;
            }
            gp.AddArc(r.X, r.Y, d, d, 180, 90);
            gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        public static void FillRounded(Graphics g, RectangleF r, float radius, Color color)
        {
            using (GraphicsPath gp = RoundPath(r, radius))
            using (SolidBrush b = new SolidBrush(color))
                g.FillPath(b, gp);
        }

        public static void StrokeRounded(Graphics g, RectangleF r, float radius,
                                         Color color, float width)
        {
            using (GraphicsPath gp = RoundPath(r, radius))
            using (Pen p = new Pen(color, width))
                g.DrawPath(p, gp);
        }

        /// <summary>
        /// Soft drop shadow for a card: a few translucent rounded rects
        /// expanding downward. GDI+ has no blur, so layered alpha is the
        /// standard approximation; at these alphas it reads as one shadow.
        /// </summary>
        public static void SoftShadow(Graphics g, RectangleF r, float radius, float scale)
        {
            for (int i = 4; i >= 1; i--)
            {
                float grow = i * 1.6f * scale;
                int alpha = 5 + (4 - i) * 4;               // 5, 9, 13, 17
                RectangleF s = new RectangleF(
                    r.X - grow * 0.4f, r.Y + i * 1.1f * scale,
                    r.Width + grow * 0.8f, r.Height + grow * 0.5f);
                FillRounded(g, s, radius + grow * 0.5f,
                            Color.FromArgb(alpha, 16, 24, 40));
            }
        }

        /// <summary>Linear colour interpolation, t in [0,1].</summary>
        public static Color Lerp(Color a, Color b, float t)
        {
            if (t <= 0f) return a;
            if (t >= 1f) return b;
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        /// <summary>cubic-bezier(.16,1,.3,1) approximated by ease-out cubic.</summary>
        public static float EaseOut(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float u = 1f - t;
            return 1f - u * u * u;
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hWnd, string subAppName, string subIdList);

        /// <summary>
        /// Dark scrollbars for a control that lives on a dark surface
        /// (the nav search results). Best-effort: older Windows simply
        /// keeps the default scrollbar.
        /// </summary>
        public static void DarkScrollbars(Control c)
        {
            if (c == null) return;
            EventHandler apply = delegate
            {
                try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); }
                catch { }
            };
            if (c.IsHandleCreated) apply(c, EventArgs.Empty);
            else c.HandleCreated += apply;
        }
    }

    /// <summary>
    /// Owner-drawn button in the design language: 8px radius, brand-filled
    /// primary with a top highlight, white secondary with a strong border,
    /// ghost and danger variants, hover/press feedback and a focus ring.
    /// Replaces the flat square WinForms button, which was the single most
    /// dated-looking element in the old dialog.
    /// </summary>
    sealed class ModernButton : Button
    {
        bool _hover;
        bool _pressed;

        public bool Primary { get; set; }
        public bool Danger { get; set; }
        public bool Ghost { get; set; }

        public ModernButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            BackColor = Color.Transparent;
            Font = Theme.Ui(9.5f);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
                     true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _pressed = false;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // The parent surface shows through the rounded corners.
            Color parentBg = Parent != null ? Parent.BackColor : Theme.Bg;
            if (parentBg.A < 255) parentBg = Theme.Bg;
            using (SolidBrush bg = new SolidBrush(parentBg))
                g.FillRectangle(bg, ClientRectangle);

            float scale = Math.Max(0.6f, Height / 34f);
            float radius = Theme.RadiusControl * scale;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            if (_pressed) r.Inflate(-0.7f * scale, -0.7f * scale);

            Color fill, fg, border;
            if (!Enabled)
            {
                fill = Theme.CardHover;
                fg = Theme.TextFaint;
                border = Theme.Border;
            }
            else if (Primary)
            {
                fill = _pressed ? Theme.AccentPressed
                     : _hover ? Theme.AccentHover : Theme.Accent;
                fg = Theme.OnAccent;
                border = fill;
            }
            else if (Danger)
            {
                fill = _hover || _pressed ? Theme.DangerSoft : Theme.Card;
                fg = Theme.Danger;
                border = _hover ? Theme.Danger : Theme.BorderStrong;
            }
            else if (Ghost)
            {
                fill = _pressed ? Theme.AccentSoft
                     : _hover ? Theme.CardHover : Color.Transparent;
                fg = Theme.TextSub;
                border = Color.Transparent;
            }
            else
            {
                fill = _pressed ? Theme.CardHover
                     : _hover ? Theme.CardAlt : Theme.Card;
                fg = Theme.TextMain;
                border = _hover ? Theme.BorderStrong : Theme.Border;
            }

            if (fill.A > 0)
            {
                if (Primary && Enabled)
                {
                    // Brand gradient + 1px top highlight, like the reference.
                    using (GraphicsPath gp = Theme.RoundPath(r, radius))
                    using (LinearGradientBrush grad = new LinearGradientBrush(
                               r, Theme.Lerp(fill, Theme.AccentGradientEnd, 0.35f),
                               fill, 55f))
                        g.FillPath(grad, gp);
                    using (Pen hi = new Pen(Color.FromArgb(36, 255, 255, 255)))
                        g.DrawLine(hi, r.X + radius, r.Y + 1f,
                                   r.Right - radius, r.Y + 1f);
                }
                else
                {
                    Theme.FillRounded(g, r, radius, fill);
                }
            }
            if (border.A > 0)
                Theme.StrokeRounded(g, r, radius, border, 1f);

            if (Focused && Enabled && ShowFocusCues)
            {
                RectangleF ring = r;
                ring.Inflate(2f * scale, 2f * scale);
                Theme.StrokeRounded(g, ring, radius + 2f * scale,
                                    Theme.AccentRing, 2f * scale);
            }

            TextRenderer.DrawText(g, Text, Font, Rectangle.Round(r), fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>
    /// Pill toggle switch that still IS a CheckBox: Checked, CheckedChanged,
    /// keyboard space toggling and BM_CLICK probe clicks all behave exactly
    /// as before, only the rendering changes (40x22 track, sliding knob,
    /// 150ms ease-out). Settings rows read as modern switches instead of
    /// 1995-style tick boxes.
    /// </summary>
    sealed class ToggleCheckBox : CheckBox
    {
        float _pos;                 // 0 = off, 1 = on (animated)
        float _from;
        float _to;
        int _animStart;
        readonly Timer _timer;

        public ToggleCheckBox()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            BackColor = Color.Transparent;
            ForeColor = Theme.TextMain;
            Font = Theme.Ui(9.5f);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            _timer = new Timer();
            _timer.Interval = 15;
            _timer.Tick += OnAnimTick;
        }

        float ScaleF
        {
            get
            {
                // Authored at 96 DPI; the settings dialog scales control
                // bounds, so derive the factor from the font's line height
                // (9.5pt is ~17px at 96 DPI, ~34px at 192 DPI).
                float s = Font.Height / 17f;
                if (s < 0.7f) s = 0.7f;
                if (s > 3f) s = 3f;
                return s;
            }
        }

        int TrackW { get { return (int)Math.Round(40 * ScaleF); } }
        int TrackH { get { return (int)Math.Round(22 * ScaleF); } }
        int Gap { get { return (int)Math.Round(10 * ScaleF); } }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size text = TextRenderer.MeasureText(Text ?? "", Font);
            int w = TrackW + Gap + text.Width + 4;
            int h = Math.Max(TrackH + 4, text.Height + 4);
            return new Size(w, h);
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            _from = _pos;
            _to = Checked ? 1f : 0f;
            if (!IsHandleCreated || !Visible)
            {
                _pos = _to;
                Invalidate();
                return;
            }
            _animStart = Environment.TickCount;
            _timer.Start();
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            float t = (Environment.TickCount - _animStart) / 150f;
            if (t >= 1f)
            {
                _pos = _to;
                _timer.Stop();
            }
            else
            {
                _pos = _from + (_to - _from) * Theme.EaseOut(t);
            }
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Transparent background: repaint the parent surface so the
            // rounded track corners blend into the card.
            Color parentBg = Parent != null ? Parent.BackColor : Theme.Card;
            if (parentBg.A < 255) parentBg = Theme.Card;
            using (SolidBrush bg = new SolidBrush(parentBg))
                g.FillRectangle(bg, ClientRectangle);

            float s = ScaleF;
            int tw = TrackW, th = TrackH;
            int ty = Math.Max(0, (Height - th) / 2);
            RectangleF track = new RectangleF(0.5f, ty + 0.5f, tw - 1f, th - 1f);

            Color off = Enabled ? Theme.BorderStrong : Theme.Border;
            Color on = Enabled ? Theme.Accent : Theme.TextFaint;
            Theme.FillRounded(g, track, th / 2f, Theme.Lerp(off, on, _pos));

            float knobD = th - 6f * s;
            float knobX = track.X + 3f * s + _pos * (tw - knobD - 6f * s);
            float knobY = ty + (th - knobD) / 2f;
            // Knob shadow, then the white knob itself.
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(46, 16, 24, 40)))
                g.FillEllipse(sh, knobX, knobY + 1.2f * s, knobD, knobD);
            using (SolidBrush knob = new SolidBrush(Color.White))
                g.FillEllipse(knob, knobX, knobY, knobD, knobD);

            if (Focused && ShowFocusCues)
            {
                RectangleF ring = track;
                ring.Inflate(2.5f * s, 2.5f * s);
                Theme.StrokeRounded(g, ring, ring.Height / 2f,
                                    Theme.AccentRing, 2f * s);
            }

            Color fg = Enabled ? ForeColor : Theme.TextFaint;
            Rectangle textRect = new Rectangle(
                tw + Gap, 0, Math.Max(0, Width - tw - Gap), Height);
            TextRenderer.DrawText(g, Text, Font, textRect, fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>
    /// A colour-setting button that actually shows its colour: a rounded
    /// swatch on the left, the #RRGGBB text (monospace) on the right.
    /// The Text property remains the data model, exactly as the plain
    /// Buttons it replaces behaved.
    /// </summary>
    sealed class ColorSwatchButton : Button
    {
        bool _hover;

        public ColorSwatchButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            BackColor = Color.Transparent;
            ForeColor = Theme.TextMain;
            Font = Theme.Mono(9.5f);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
                     true);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color parentBg = Parent != null ? Parent.BackColor : Theme.Card;
            if (parentBg.A < 255) parentBg = Theme.Card;
            using (SolidBrush bg = new SolidBrush(parentBg))
                g.FillRectangle(bg, ClientRectangle);

            float scale = Math.Max(0.6f, Height / 32f);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Theme.FillRounded(g, r, Theme.RadiusControl * scale,
                              Enabled && _hover ? Theme.CardAlt : Theme.InputBg);
            Theme.StrokeRounded(g, r, Theme.RadiusControl * scale,
                                Enabled && _hover ? Theme.BorderStrong : Theme.Border, 1f);

            Color c;
            if (!Settings.TryParseColor(Text, out c)) c = Color.Gray;
            if (!Enabled) c = Theme.Lerp(c, Theme.CardHover, 0.65f);

            int size = Math.Max(10, Height - (int)Math.Round(14 * scale));
            RectangleF swatch = new RectangleF(
                7 * scale, (Height - size) / 2f, size, size);
            Theme.FillRounded(g, swatch, Theme.RadiusChip * scale, c);
            Theme.StrokeRounded(g, swatch, Theme.RadiusChip * scale,
                                Color.FromArgb(46, 16, 24, 40), 1f);

            Color fg = Enabled ? Theme.TextMain : Theme.TextFaint;
            Rectangle textRect = new Rectangle(
                (int)(swatch.Right + 8 * scale), 0,
                Math.Max(0, Width - (int)(swatch.Right + 12 * scale)), Height);
            TextRenderer.DrawText(g, Text, Font, textRect, fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>
    /// ComboBox whose drop-down list matches the light theme: white surface,
    /// brand-soft selection with a brand bar. Items, order and
    /// SelectedIndex semantics are untouched.
    /// </summary>
    sealed class LightComboBox : ComboBox
    {
        public LightComboBox()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            BackColor = Theme.InputBg;
            ForeColor = Theme.TextMain;
            Font = Theme.Ui(9.5f);
            Cursor = Cursors.Hand;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool inList = (e.State & DrawItemState.ComboBoxEdit) == 0;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            Color bg = inList && selected ? Theme.AccentSoft : Theme.Card;
            Color fg = Enabled ? Theme.TextMain : Theme.TextFaint;
            using (SolidBrush brush = new SolidBrush(bg))
                e.Graphics.FillRectangle(brush, e.Bounds);
            string text = Convert.ToString(Items[e.Index]);
            TextRenderer.DrawText(e.Graphics, text, Font,
                new Rectangle(e.Bounds.X + 8, e.Bounds.Y,
                              e.Bounds.Width - 14, e.Bounds.Height),
                fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left |
                    TextFormatFlags.EndEllipsis);
            if (inList && selected)
            {
                using (SolidBrush bar = new SolidBrush(Theme.Accent))
                    e.Graphics.FillRectangle(bar, e.Bounds.X, e.Bounds.Y + 4, 3,
                                             e.Bounds.Height - 8);
            }
        }
    }

    /// <summary>
    /// Dark-island renderer for the tray context menu: deep ink surface,
    /// inset rounded hover pill, brand check pill, island separators.
    /// Shortcut text is drawn muted by the item itself.
    /// </summary>
    sealed class TrayMenuRenderer : ToolStripProfessionalRenderer
    {
        public TrayMenuRenderer() : base(new TrayColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(Theme.IslandBg))
                e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            ToolStripMenuItem mi = e.Item as ToolStripMenuItem;
            bool isShortcut = mi != null &&
                !string.IsNullOrEmpty(mi.ShortcutKeyDisplayString) &&
                e.Text == mi.ShortcutKeyDisplayString;
            if (isShortcut)
                e.TextColor = Theme.IslandMuted;
            else if (!e.Item.Enabled)
                e.TextColor = Theme.NavFaint;
            else
                e.TextColor = Theme.IslandText;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle full = new Rectangle(Point.Empty, e.Item.Size);
            using (SolidBrush b = new SolidBrush(Theme.IslandBg))
                g.FillRectangle(b, full);
            if (e.Item.Selected && e.Item.Enabled)
            {
                RectangleF pill = new RectangleF(6, 2, full.Width - 12, full.Height - 4);
                Theme.FillRounded(g, pill, 7f, Theme.IslandHover);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(Theme.IslandBg))
                e.Graphics.FillRectangle(b, new Rectangle(Point.Empty, e.Item.Size));
            using (Pen pen = new Pen(Theme.IslandSeparator))
            {
                int y = e.Item.Height / 2;
                e.Graphics.DrawLine(pen, 14, y, e.Item.Width - 14, y);
            }
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = e.ImageRectangle;
            RectangleF pill = new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
            Theme.FillRounded(g, pill, 5f, Theme.Accent);
            using (Pen tick = new Pen(Color.White, 2f))
            {
                tick.StartCap = LineCap.Round;
                tick.EndCap = LineCap.Round;
                tick.LineJoin = LineJoin.Round;
                g.DrawLines(tick, new Point[]
                {
                    new Point(r.X + 4, r.Y + r.Height / 2),
                    new Point(r.X + r.Width / 2 - 1, r.Bottom - 5),
                    new Point(r.Right - 4, r.Y + 4)
                });
            }
        }

        sealed class TrayColorTable : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.IslandBg; } }
            public override Color MenuBorder { get { return Theme.IslandBorder; } }
            public override Color MenuItemBorder { get { return Theme.IslandBorder; } }
            public override Color MenuItemSelected { get { return Theme.IslandHover; } }
            public override Color MenuItemSelectedGradientBegin { get { return Theme.IslandHover; } }
            public override Color MenuItemSelectedGradientEnd { get { return Theme.IslandHover; } }
            public override Color MenuItemPressedGradientBegin { get { return Theme.IslandActive; } }
            public override Color MenuItemPressedGradientEnd { get { return Theme.IslandActive; } }
            public override Color ImageMarginGradientBegin { get { return Theme.IslandBg; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.IslandBg; } }
            public override Color ImageMarginGradientEnd { get { return Theme.IslandBg; } }
            public override Color SeparatorDark { get { return Theme.IslandSeparator; } }
            public override Color SeparatorLight { get { return Theme.IslandSeparator; } }
            public override Color CheckBackground { get { return Theme.Accent; } }
            public override Color CheckSelectedBackground { get { return Theme.Accent; } }
            public override Color CheckPressedBackground { get { return Theme.Accent; } }
        }
    }
}

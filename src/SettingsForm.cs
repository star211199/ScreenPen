using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ScreenPen
{
    /// <summary>
    /// Visual settings window, styled after the reference desktop app:
    /// dark card layout, a left navigation rail and flat accent buttons.
    ///
    /// It edits a *clone* of the live settings so Cancel is genuinely
    /// non-destructive, and only reports back on OK.
    /// </summary>
    public sealed class SettingsForm : Form
    {
        // ---- palette --------------------------------------------------------
        // One palette for the whole app (settings + tray + custom controls);
        // see SettingsTheme.cs. These aliases keep the hundreds of existing
        // references below working while the values live in exactly one place.
        static readonly Color Bg = Theme.Bg;
        static readonly Color Card = Theme.Card;
        static readonly Color CardAlt = Theme.CardAlt;
        static readonly Color Border = Theme.Border;
        static readonly Color TextMain = Theme.TextMain;
        static readonly Color TextSub = Theme.TextSub;
        static readonly Color Accent = Theme.Accent;

        readonly Settings _cfg;
        readonly Func<HotKey, bool> _hotkeyTester;
        Settings _draft;

        // ---- live controls --------------------------------------------------
        Panel _nav;
        Panel _content;
        TextBox _searchBox;
        ListBox _searchResults;
        int _navCursorY;
        bool _dirty;
        readonly Dictionary<string, Point> _pageScroll = new Dictionary<string, Point>();
        readonly Dictionary<string, Label> _pageTitles = new Dictionary<string, Label>();
        readonly Dictionary<string, Label> _pageSubtitles = new Dictionary<string, Label>();
        readonly List<Button> _navButtons = new List<Button>();
        readonly Dictionary<string, Panel> _pages = new Dictionary<string, Panel>();
        string _currentPage = "快捷键";

        HotkeyBox _hkToggle, _hkLive, _hkShot, _hkCopyShot, _hkUndo, _hkSave, _hkCopy;
        HotkeyBox _hkZoomIn, _hkZoomOut;
        HotkeyBox _hkPen, _hkLine, _hkRect, _hkEllipse, _hkArrow, _hkTriangle, _hkDiamond, _hkEraser;
        HotkeyBox _hkText, _hkMosaic, _hkSpotlight, _hkClear, _hkFollow;
        HotkeyBox _hkHighlighter, _hkStep, _hkRedo;
        HotkeyBox _hkWindowShot, _hkPicker;
        HotkeyBox _hkOcr, _hkGif;
        // OCR
        CheckBox _chkOcrCopy, _chkOcrLines;
        NumericUpDown _numOcrUpscale;
        LightComboBox _cmbOcrLang;
        // GIF
        NumericUpDown _numGifFps, _numGifMax, _numGifCountdown;
        CheckBox _chkGifBorder, _chkGifLoop, _chkGifSkip;
        // 浮标 (cursor spot + click ripple)
        HotkeyBox _hkSpot;
        CheckBox _chkSpot, _chkRipple;
        NumericUpDown _numSpotRadius, _numSpotRing, _numSpotSmooth;
        NumericUpDown _numSpotFillAlpha, _numSpotRingAlpha, _numRippleSize;
        TrackBar _spotRadiusTrack;
        ColorSwatchButton _btnSpotFill, _btnSpotRing, _btnRippleLeft, _btnRippleRight, _btnRippleMiddle;
        // Mouse side buttons (copy/paste remap)
        CheckBox _chkSideButtons, _chkSideSwapped;
        Label _lblSideMapping, _sideTestLabel;
        Panel _sideTestPad;

        /// <summary>
        /// Every configurable key in dialog order. It is built while the pages
        /// are constructed and then drives BOTH the live readouts and the
        /// save-time validation, so the two can never disagree. (They used to:
        /// the readout happily said "单键可用" for a key that the save handler
        /// then rejected as a duplicate.)
        /// </summary>
        readonly List<KeyBinding> _bindings = new List<KeyBinding>();
        readonly Dictionary<HotkeyBox, Label> _readouts = new Dictionary<HotkeyBox, Label>();

        /// <summary>
        /// The box the user touched most recently; it wins a clash.
        /// </summary>
        HotkeyBox _lastTouched;
        bool _loading;

        /// <summary>
        /// Test seam. When set, message boxes are answered by this delegate
        /// instead of being shown.
        ///
        /// This exists because an automated probe that drives the real dialog
        /// would otherwise pop modal windows onto the user's desktop and hang
        /// waiting for a click that never comes. Tests must not be able to
        /// disturb the machine they run on.
        /// </summary>
        public Func<string, string, MessageBoxButtons, DialogResult> PromptOverride;

        /// <summary>Raised instead of showing a message box when overridden.</summary>
        DialogResult Prompt(string text, string caption, MessageBoxButtons buttons,
                            MessageBoxIcon icon)
        {
            if (PromptOverride != null) return PromptOverride(text, caption, buttons);
            return MessageBox.Show(this, text, caption, buttons, icon);
        }

        Panel _paletteHost;

        // ---------------------------------------------------------------------
        //  Test seams
        //
        //  The dialog is driven by probes that must not open modal windows or
        //  touch the user's saved settings. These expose just enough to check
        //  that the OCR/GIF controls are bound in both directions.
        // ---------------------------------------------------------------------

        /// <summary>Builds the dialog for a probe without showing it.</summary>
        internal static SettingsForm CreateForTest(Settings cfg)
        {
            return new SettingsForm(cfg, delegate { return true; });
        }

        internal string OcrHotkeyForTest { get { return _hkOcr.Text; } }
        internal string GifHotkeyForTest { get { return _hkGif.Text; } }
        internal int GifFpsForTest { get { return (int)_numGifFps.Value; } }
        internal int OcrUpscaleForTest { get { return (int)_numOcrUpscale.Value; } }
        internal string OcrLanguageForTest { get { return SelectedOcrLanguage(); } }
        internal int OcrLanguageCountForTest { get { return _cmbOcrLang.Items.Count; } }
        internal bool OcrCopyForTest { get { return _chkOcrCopy.Checked; } }

        internal void SetGifFpsForTest(int v) { _numGifFps.Value = Clamp(v, _numGifFps); }
        internal void SetOcrUpscaleForTest(int v) { _numOcrUpscale.Value = Clamp(v, _numOcrUpscale); }
        internal void SetGifCountdownForTest(int v) { _numGifCountdown.Value = Clamp(v, _numGifCountdown); }
        internal void SetOcrCopyForTest(bool v) { _chkOcrCopy.Checked = v; }

        // ---- 浮标 -----------------------------------------------------------

        internal string SpotHotkeyForTest { get { return _hkSpot.Text; } }
        internal bool SpotEnabledForTest { get { return _chkSpot.Checked; } }
        internal int SpotRadiusForTest { get { return (int)_numSpotRadius.Value; } }
        internal int SpotRadiusTrackForTest { get { return _spotRadiusTrack.Value; } }
        internal int SpotRingForTest { get { return (int)_numSpotRing.Value; } }
        internal int SpotSmoothForTest { get { return (int)_numSpotSmooth.Value; } }
        internal int SpotFillAlphaForTest { get { return (int)_numSpotFillAlpha.Value; } }
        internal string SpotFillColorForTest { get { return _btnSpotFill.Text; } }
        internal string SpotRingColorForTest { get { return _btnSpotRing.Text; } }
        internal bool RippleEnabledForTest { get { return _chkRipple.Checked; } }
        internal int RippleSizeForTest { get { return (int)_numRippleSize.Value; } }
        internal string RippleLeftColorForTest { get { return _btnRippleLeft.Text; } }

        internal void SetSpotEnabledForTest(bool v) { _chkSpot.Checked = v; }
        internal void SetSpotRadiusForTest(int v) { _numSpotRadius.Value = Clamp(v, _numSpotRadius); }
        internal void SetSpotRingForTest(int v) { _numSpotRing.Value = Clamp(v, _numSpotRing); }
        internal void SetSpotSmoothForTest(int v) { _numSpotSmooth.Value = Clamp(v, _numSpotSmooth); }
        internal void SetSpotFillAlphaForTest(int v) { _numSpotFillAlpha.Value = Clamp(v, _numSpotFillAlpha); }
        internal void SetSpotFillColorForTest(string hex) { _btnSpotFill.Text = hex; }
        internal void SetRippleEnabledForTest(bool v) { _chkRipple.Checked = v; }
        internal void SetRippleSizeForTest(int v) { _numRippleSize.Value = Clamp(v, _numRippleSize); }
        internal void SetSpotHotkeyForTest(string k) { _hkSpot.Text = k; }

        // ---- 鼠标侧键 -------------------------------------------------------
        internal bool SideButtonsEnabledForTest { get { return _chkSideButtons.Checked; } }
        internal bool SideButtonsSwappedForTest { get { return _chkSideSwapped.Checked; } }
        internal void SetSideButtonsEnabledForTest(bool v) { _chkSideButtons.Checked = v; }
        internal void SetSideButtonsSwappedForTest(bool v) { _chkSideSwapped.Checked = v; }

        /// <summary>Test seam: whether a nav entry with this caption exists.</summary>
        internal bool HasPageForTest(string name) { return _pages.ContainsKey(name); }

        /// <summary>Test seam: number of nav rail entries.</summary>
        internal int NavCountForTest { get { return _navButtons.Count; } }

        /// <summary>Test seam: the draft as currently bound to the controls.</summary>
        internal Settings DraftForTest { get { return _draft; } }

        /// <summary>
        /// Runs the dialog's real save path and returns the resulting settings.
        ///
        /// OnSave both validates and persists, so a probe must restore the
        /// settings file afterwards; the wiring probe does exactly that.
        /// </summary>
        internal Settings RunSaveForTest()
        {
            OnSave();
            return _draft;
        }

        // Footer chrome, kept so the buttons can be re-laid-out once the form
        // has its real width.
        Panel _footer;
        Button _btnOk, _btnCancel, _btnReset;

        NumericUpDown _numWidth, _numMin, _numMax, _numStep;
        NumericUpDown _numTextSize, _numMosaic, _numBrushSize;
        Label _widthPreview;
        TrackBar _widthTrack;
        CheckBox _chkSmooth, _chkMagnifier;
        NumericUpDown _numMinZoom, _numMaxZoom;
        CheckBox _chkRegionDim, _chkRegionSize;
        CheckBox _chkModCtrl, _chkModTab, _chkModShift, _chkModCtrlShift;
        CheckBox _chkBrushCursor, _chkScrollFollow, _chkWheelScroll, _chkClickThrough;

        CheckBox _chkStartup, _chkTray, _chkMinimized;
        CheckBox _chkAutoSave, _chkSound;
        TextBox _txtFolder;
        LightComboBox _cmbFormat;

        // Tier-1 additions.
        NumericUpDown _numHighlightAlpha, _numStepBadge, _numPickerLoupe, _numPickerZoom;
        LightComboBox _cmbArrowStyle;
        CheckBox _chkStepPersistent;
        CheckBox _chkBeautify, _chkBeautifyShadow;
        NumericUpDown _numBeautifyPad, _numBeautifyRadius;
        ColorSwatchButton _btnBeautifyColor1, _btnBeautifyColor2;
        Button _btnBeautifySwap;
        Button _btnBrowse;

        Label _status;

        /// <summary>
        /// Fires whenever a 浮标 control changes, carrying the draft so the
        /// caller can draw it on the real desktop straight away.
        ///
        /// Tuning a circle you cannot see is guesswork: the values only take
        /// effect on 保存, and the feature is usually still off while the user
        /// is setting it up. The controller answers this by putting the overlay
        /// into preview mode for the duration of the dialog.
        /// </summary>
        public Action<Settings> SpotPreviewChanged;

        public Settings Result { get; private set; }

        public SettingsForm(Settings cfg, Func<HotKey, bool> hotkeyTester)
        {
            _cfg = cfg;
            _hotkeyTester = hotkeyTester;
            _draft = cfg.Clone();

            Text = "ScreenPen 设置 - 屏幕画笔";
            // Sizable since the "panel cannot be resized by hand" fix. The
            // dialog is still placed with explicit pixel bounds and does not
            // reflow (that is what keeps the card column and every measured
            // child stable), so extra width stays background and a narrower
            // window scrolls - but the user can now drag an edge or maximize
            // instead of being locked to one size. MinimumSize, which used to
            // be pointless under FixedSingle, is set from ApplyMinimumSize().
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            // AutoScaleMode.None is deliberate: every control below is placed
            // with explicit pixel bounds, and the default Font-based scaling
            // would rescale those bounds a second time (shrinking the whole
            // layout and clipping Chinese text).
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Bg;
            ForeColor = TextMain;
            Font = new Font("Microsoft YaHei UI", 9f);
            Icon = IconLibrary.App;
            DoubleBuffered = true;

            BuildChrome();
            BuildPages();
            ShowPage("快捷键");
            LoadDraftIntoControls();
            StyleControlsRecursive(this);
            AttachDirtyTracking();
            RefreshEnabledStates();
            RefreshStatusLine();

            // Size is applied *after* the control tree exists. Setting it
            // earlier lets docked/auto-scrolled children reflow the form back
            // down to their preferred size. MinimumSize is deliberately set
            // last (inside ApplyDpiScale) so it can never clamp this ClientSize.
            ClientSize = new Size(DialogWidth, DialogHeight);
            LayoutChrome();

            // Now that the real width is known, place the footer buttons. Doing
            // it here (rather than in BuildChrome) is what keeps them on screen
            // and clear of the nav panel.
            LayoutFooter();

            // Last step: reconcile the 96-DPI design above with the DPI the
            // monitor actually runs at. See ApplyDpiScale() for why this cannot
            // be left to AutoScaleMode.
            ApplyDpiScale();

            // Only now - with the final size known - is a floor meaningful.
            ApplyMinimumSize();

            // From here on a resize is a user action, so re-place the anchored
            // footer and re-measure the page extents. Before this point OnResize
            // fires during construction, when the tree is still half-built.
            _ready = true;
        }

        /// <summary>
        /// True once the control tree, the authored ClientSize and the DPI pass
        /// are all done, i.e. once a WM_SIZE can only come from the user.
        /// </summary>
        bool _ready;

        /// <summary>
        /// Authored 96-DPI floor for the client area. Wide enough that the nav
        /// rail (212px), the footer buttons (~322px including the 18px right pad)
        /// and the status text still fit without overlapping.
        /// </summary>
        const int MinClientWidth = 560;

        /// <summary>
        /// Authored 96-DPI floor for the client area: header + a card + footer.
        /// </summary>
        const int MinClientHeight = 460;

        /// <summary>
        /// Applies the resize floor, converted from the authored 96-DPI metrics
        /// to the running DPI, plus the window's own non-client frame.
        ///
        /// MinimumSize is set here rather than in the constructor body on
        /// purpose: it clamps Size, so assigning it before ClientSize would
        /// shrink the freshly authored (and possibly DPI-scaled) layout.
        /// </summary>
        void ApplyMinimumSize()
        {
            Size minClient = ScaleSize(new Size(MinClientWidth, MinClientHeight));
            int frameW = Math.Max(0, Width - ClientSize.Width);
            int frameH = Math.Max(0, Height - ClientSize.Height);
            MinimumSize = new Size(minClient.Width + frameW, minClient.Height + frameH);
        }

        /// <summary>
        /// Converts an authored 96-DPI size to the running DPI. The authored
        /// metrics in this file are pixels at 96 DPI; _dpiScale is 1.0 unless a
        /// high-DPI monitor was detected (see ApplyDpiScale).
        /// </summary>
        Size ScaleSize(Size authored)
        {
            if (_dpiScale <= 1.01f) return authored;
            return new Size(
                (int)Math.Round(authored.Width * _dpiScale),
                (int)Math.Round(authored.Height * _dpiScale));
        }

        /// <summary>
        /// DPI factor the layout was built at; 1.0f until ApplyDpiScale runs.
        /// </summary>
        float _dpiScale = 1f;

        /// <summary>
        /// Keeps the window chrome correct while the user drags an edge or
        /// maximizes.
        ///
        /// The dialog deliberately does NOT reflow: the card column, the header
        /// and every measured child keep the size the DPI pass gave them, so
        /// widening the window adds background rather than stretching the cards
        /// (re-running Scale() here would be wrong twice over - it is not
        /// idempotent, and the card widths are asserted against the DPI factor).
        /// Only the two pieces that are genuinely width-dependent are redone:
        /// the anchored footer buttons and each page's scrollable extent.
        /// </summary>
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (!_ready) return;
            LayoutChrome();
            LayoutFooter();
            Panel current;
            if (_pages.TryGetValue(_currentPage, out current))
                CenterCardColumn(current);
            RefreshScrollExtents();
        }

        /// <summary>
        /// Reconciles the 96 DPI design above with the DPI the monitor actually
        /// runs at (2.0 on a 200% display).
        ///
        /// This dialog deliberately uses <see cref="AutoScaleMode.None"/> and
        /// hand-placed pixel bounds. That is fine for geometry, but it silently
        /// breaks text: WinForms converts a point size to pixels using the monitor
        /// DPI, so a 9pt font renders ~31px tall at 192 DPI while every hard-coded
        /// box stays at its 96 DPI size (a 32px button). The result is exactly the
        /// "文字被遮挡" the user kept reporting - captions clipped through the
        /// middle.
        ///
        /// WinForms' own AutoScaleMode cannot fix it here: measured on a 192 DPI
        /// display, AutoScaleMode.Dpi and .Font both leave ClientSize, control
        /// bounds and font size untouched on this form (they only rescale when
        /// AutoScaleDimensions differs from the design-time value, which the
        /// explicit AutoScaleMode.None suppresses). Scaling explicitly is the only
        /// reliable route.
        /// </summary>
        void ApplyDpiScale()
        {
            float s = SystemDpiScale();
            _dpiScale = s;
            if (s <= 1.01f) return;   // already at the authored scale

            // Pages other than the visible one are deliberately detached from
            // _content (see ShowPage: they are Dock=Fill siblings, so a hidden
            // page left parented would paint over the selected one). Scale()
            // walks the *parented* tree only, so those detached pages would keep
            // their 96 DPI geometry - measured: the 画笔 card stayed 780px wide
            // inside a 1880px page while the visible page doubled correctly.
            //
            // So: detach EVERY page first, let the form scale its own chrome,
            // then scale each page exactly once by hand. Detaching first is what
            // prevents the visible page from being scaled twice.
            foreach (Panel p in _pages.Values)
            {
                if (_content.Controls.Contains(p)) _content.Controls.Remove(p);
            }

            // Control.Scale walks the tree and multiplies Bounds,
            // MinimumSize/MaximumSize, Padding and Margin by the factor. It does
            // NOT touch Font, which is exactly what is wanted: the font is
            // already rendering at the correct physical size for this DPI, so
            // only the boxes around it need to grow.
            Scale(new SizeF(s, s));

            foreach (Panel p in _pages.Values)
            {
                p.Scale(new SizeF(s, s));
            }

            // Re-derive card heights now that the boxes are scaled.
            //
            // FinishPage() measured them at 96 DPI, and Scale() then multiplied
            // those heights verbatim. That is wrong for any card whose text
            // wraps: the description label's MaximumSize *width* is scaled too,
            // so the same sentence needs fewer lines at 192 DPI - while the
            // height reserved for it was based on the 96 DPI line count. The
            // result was a card up to twice as tall as its content, which read
            // as a large empty band under the heading.
            ReflowCardHeights();

            // Re-attach the page that was showing.
            ShowPage(_currentPage);

            // The footer buttons were anchored, and anchoring follows the width
            // change, but their sizes were also scaled; re-place them so the
            // right-hand padding is exact.
            LayoutChrome();
            LayoutFooter();

            // Scroll extents are a plain Size property, and whether Scale()
            // propagates into AutoScrollMinSize is an implementation detail not
            // worth depending on. Recompute them from the (now scaled) children
            // so every page still scrolls to its full content.
            RefreshScrollExtents();

            // Keep the window inside the working area if doubling it overflowed.
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            if (Width > wa.Width || Height > wa.Height)
            {
                int w = Math.Min(Width, wa.Width);
                int h = Math.Min(Height, wa.Height);
                ClientSize = new Size(
                    Math.Max(320, w - (Width - ClientSize.Width)),
                    Math.Max(240, h - (Height - ClientSize.Height)));
                LayoutFooter();
            }
        }

        /// <summary>
        /// Re-measures every page's scrollable extent from its children.
        ///
        /// Safe to call repeatedly; used after the DPI scale pass, which may or
        /// may not have adjusted AutoScrollMinSize on its own.
        /// </summary>
        void RefreshScrollExtents()
        {
            foreach (Panel page in _pages.Values)
            {
                int bottom = 0;
                int right = 0;
                foreach (Control c in page.Controls)
                {
                    if (c.Bottom > bottom) bottom = c.Bottom;
                    if (c.Right > right) right = c.Right;
                }
                // Width matters once the column is centred: at the minimum
                // window width the cards are wider than the viewport and
                // must remain reachable by horizontal scrolling.
                page.AutoScrollMinSize = new Size(right + PagePadX, bottom + PagePadY);
            }
        }

        /// <summary>
        /// The primary monitor's DPI divided by 96. Falls back to 1.0 (the
        /// authored scale) if the query is unavailable, so a failure degrades to
        /// today's layout rather than to a broken one.
        /// </summary>
        static float SystemDpiScale()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    float d = g.DpiX;
                    if (d <= 0) return 1f;
                    return d / 96f;
                }
            }
            catch
            {
                return 1f;
            }
        }

        /// <summary>Bottom padding below the last card on a page.</summary>
        const int PagePadY = 8;

        /// <summary>
        /// Places the footer action buttons flush against the right edge.
        ///
        /// Called after ClientSize is applied. The buttons are also Anchored so
        /// a later resize keeps them correct, but the initial position must be
        /// computed here: anchoring only preserves the offset a control already
        /// has, and at build time that offset was measured against the wrong
        /// width.
        /// </summary>
        void LayoutFooter()
        {
            if (_footer == null || _btnOk == null) return;

            const int pad = 18;         // gap from the right edge
            const int gap = 10;         // gap between buttons

            int right = _footer.ClientSize.Width - pad;

            _btnOk.Left = right - _btnOk.Width;
            right = _btnOk.Left - gap;

            _btnCancel.Left = right - _btnCancel.Width;
            right = _btnCancel.Left - gap;

            _btnReset.Left = right - _btnReset.Width;

            _btnOk.Top = _btnCancel.Top = _btnReset.Top = 14;

            // The status text runs from the left; if it would reach the buttons,
            // shorten it rather than letting the two overlap.
            if (_status != null)
            {
                int available = _btnReset.Left - _status.Left - 12;
                _status.AutoSize = false;
                _status.AutoEllipsis = true;
                _status.Width = Math.Max(80, available);
                _status.Height = 22;
                _status.Top = 21;
            }
        }

        // =====================================================================
        //  Dialog metrics
        // =====================================================================

        /// <summary>
        /// Dialog width. Deliberately generous: the previous 880 px window left
        /// the card column too narrow, so Chinese descriptions wrapped into the
        /// controls underneath them.
        /// </summary>
        const int DialogWidth = 1180;

        /// <summary>
        /// Dialog height. Tall enough for the longest page (快捷键) to show every
        /// card without scrolling or clipping.
        /// </summary>
        const int DialogHeight = 830;

        // =====================================================================
        //  Chrome: deep-ink nav rail, light content, footer action bar
        //
        //  v1.3.0 layout, modelled on modern console UIs (MiraiHub): the
        //  brand, search and grouped navigation live in a full-height dark
        //  rail on the left; the content area is a cool-grey canvas holding
        //  white cards; a slim footer carries status + actions. There is no
        //  separate top header bar any more - the page title inside the
        //  content area is the heading.
        // =====================================================================

        void BuildChrome()
        {
            // ---- footer (added first so the nav rail spans full height) ----
            Panel footer = new Panel { Height = 62, BackColor = Card };
            footer.Paint += (s, e) =>
            {
                using (Pen p = new Pen(Theme.BorderSoft))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };
            Controls.Add(footer);

            _status = new Label
            {
                ForeColor = TextSub,
                Font = Theme.Ui(9f),
                AutoSize = true,
                Location = new Point(24, 22),
                BackColor = Color.Transparent,
                Text = "提示：设置保存在 EXE 同目录的 settings.json，绿色免安装。"
            };
            footer.Controls.Add(_status);

            // Anchored to the RIGHT edge; LayoutFooter places them once the
            // real width is known (see constructor).
            _btnCancel = MakeButton("取消", false);
            _btnCancel.Size = new Size(88, 36);
            _btnCancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnCancel.Click += (s, e) => CancelWithConfirm();
            footer.Controls.Add(_btnCancel);

            _btnOk = MakeButton("保存设置", true);
            _btnOk.Size = new Size(104, 36);
            _btnOk.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnOk.Click += (s, e) => OnSave();
            footer.Controls.Add(_btnOk);

            _btnReset = MakeButton("恢复默认", false);
            _btnReset.Size = new Size(96, 36);
            _btnReset.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnReset.Click += (s, e) => ResetDefaults();
            footer.Controls.Add(_btnReset);

            _footer = footer;

            // ---- left nav rail ----
            // Buttons are positioned explicitly rather than docked: Dock=Top
            // combined with z-order changes makes the visual order reverse and
            // reliably breaks hit-testing.
            _nav = new Panel { Width = 232, BackColor = Theme.NavBg };
            _nav.Paint += (s, e) =>
            {
                // Subtle vertical gradient + hairline on the right edge.
                Rectangle r = _nav.ClientRectangle;
                using (LinearGradientBrush grad = new LinearGradientBrush(
                           r, Theme.NavBg, Theme.NavBgDeep, 90f))
                    e.Graphics.FillRectangle(grad, r);
                using (Pen p = new Pen(Theme.NavBorder))
                    e.Graphics.DrawLine(p, r.Width - 1, 0, r.Width - 1, r.Height);
            };
            Controls.Add(_nav);

            // Brand block: gradient logo tile + name + version pill.
            Panel logoTile = new Panel
            {
                Bounds = new Rectangle(18, 18, 40, 40),
                BackColor = Color.Transparent
            };
            logoTile.Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF tile = new RectangleF(0.5f, 0.5f,
                    logoTile.Width - 1f, logoTile.Height - 1f);
                using (GraphicsPath gp = Theme.RoundPath(tile, 11f))
                using (LinearGradientBrush grad = new LinearGradientBrush(
                           tile, Theme.Accent, Theme.AccentGradientEnd, 45f))
                    g.FillPath(grad, gp);
                using (Pen hi = new Pen(Color.FromArgb(48, 255, 255, 255)))
                    g.DrawLine(hi, 11f, 1.5f, logoTile.Width - 11f, 1.5f);
                // Pen nib glyph, drawn as vector lines (no emoji font risk).
                float cx = logoTile.Width / 2f, cy = logoTile.Height / 2f;
                using (Pen nib = new Pen(Color.White, 2.4f))
                {
                    nib.StartCap = LineCap.Round;
                    nib.EndCap = LineCap.Round;
                    nib.LineJoin = LineJoin.Round;
                    g.DrawLines(nib, new PointF[]
                    {
                        new PointF(cx + 8, cy - 9),
                        new PointF(cx - 7, cy + 6),
                        new PointF(cx - 9, cy + 10),
                        new PointF(cx - 4, cy + 8),
                        new PointF(cx + 9, cy - 5)
                    });
                }
                using (SolidBrush dot = new SolidBrush(Color.White))
                    g.FillEllipse(dot, cx - 2f, cy - 2f, 4f, 4f);
            };
            _nav.Controls.Add(logoTile);

            Label brand = new Label
            {
                Text = "ScreenPen",
                Font = Theme.Ui(13.5f, FontStyle.Bold),
                ForeColor = Theme.NavText,
                AutoSize = true,
                Location = new Point(68, 17),
                BackColor = Color.Transparent
            };
            _nav.Controls.Add(brand);

            Label brandSub = new Label
            {
                Text = "屏幕画笔 · 截图 · 缩放",
                Font = Theme.Ui(8.5f),
                ForeColor = Theme.NavMuted,
                AutoSize = true,
                Location = new Point(69, 42),
                BackColor = Color.Transparent
            };
            _nav.Controls.Add(brandSub);

            Label version = new Label
            {
                Text = "v1.3.0",
                Font = Theme.Mono(8f),
                ForeColor = Theme.AccentBright,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new Rectangle(18, 68, 52, 20),
                BackColor = Color.Transparent
            };
            version.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF pill = new RectangleF(0.5f, 0.5f,
                    version.Width - 1f, version.Height - 1f);
                Theme.FillRounded(e.Graphics, pill, pill.Height / 2f, Theme.NavActive);
            };
            _nav.Controls.Add(version);

            Label navHint = new Label
            {
                Text = "设置",
                Font = Theme.Ui(8.5f),
                ForeColor = Theme.NavFaint,
                AutoSize = true,
                Location = new Point(78, 71),
                BackColor = Color.Transparent
            };
            _nav.Controls.Add(navHint);

            // Search across every setting by name/keyword and jump to its
            // page. With ~97 settings, "which page was that on?" was the
            // single most common navigation cost in the old dialog.
            _searchBox = new TextBox
            {
                Bounds = new Rectangle(16, 102, 200, 34),
                BackColor = Theme.NavInputBg,
                ForeColor = Theme.NavText,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Ui(9.5f)
            };
            SetCueBanner(_searchBox, "搜索设置，如：侧键 / 复制");
            _searchBox.TextChanged += (s, e) => RefreshSearchResults();
            _searchBox.KeyDown += SearchBoxKeyDown;
            _searchBox.Leave += (s, e) =>
            {
                if (!_searchResults.Focused) _searchResults.Visible = false;
            };
            _nav.Controls.Add(_searchBox);

            _searchResults = new ListBox
            {
                Bounds = new Rectangle(16, 140, 200, 252),
                BackColor = Theme.IslandBg,
                ForeColor = Theme.IslandText,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Ui(9f),
                ItemHeight = 28,
                Visible = false
            };
            _searchResults.Click += (s, e) => ActivateSearchResult();
            _searchResults.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) ActivateSearchResult();
            };
            _nav.Controls.Add(_searchResults);
            _searchResults.BringToFront();
            Theme.DarkScrollbars(_searchResults);
            _navCursorY = 152;

            // ---- content host ----
            // AutoScroll is off here because each page scrolls itself (see
            // NewPage). Leaving it on as well would give the dialog two nested
            // vertical scrollbars for the same content.
            _content = new Panel
            {
                BackColor = Bg,
                Padding = new Padding(14, 14, 14, 8),
                AutoScroll = false
            };
            Controls.Add(_content);
            _content.BringToFront();
            _footer.BringToFront();
            _nav.BringToFront();
            LayoutChrome();
        }

        /// <summary>
        /// Places nav rail / content / footer explicitly instead of docking:
        /// the rail must span the full height while the footer only spans
        /// the content width, and WinForms dock ordering makes that depend
        /// on z-order subtleties. Explicit rectangles behave the same
        /// everywhere, including after the DPI scale pass (which scales
        /// _nav.Width and _footer.Height in place).
        /// </summary>
        void LayoutChrome()
        {
            if (_nav == null || _content == null || _footer == null) return;
            int navW = _nav.Width;
            int footH = _footer.Height;
            _nav.Bounds = new Rectangle(0, 0, navW, ClientSize.Height);
            _footer.Bounds = new Rectangle(navW, ClientSize.Height - footH,
                                           Math.Max(0, ClientSize.Width - navW), footH);
            _content.Bounds = new Rectangle(navW, 0,
                Math.Max(0, ClientSize.Width - navW),
                Math.Max(0, ClientSize.Height - footH));
        }


        /// <summary>
        /// Adds one navigation entry.
        ///
        /// Icons are drawn as vector strokes in NavButtonPaint, never as
        /// emoji text: emoji come from a fallback font whose advance width
        /// GDI+ badly overestimates, which is how an earlier version ended
        /// up clipping every label to its first character. Stroke icons in
        /// the Lucide style (2px round-cap lines on a small grid) have no
        /// font dependency at all.
        /// </summary>
        void AddNavGroup(string text)
        {
            Label g = new Label
            {
                Text = text,
                Font = Theme.Ui(8f, FontStyle.Bold),
                ForeColor = Theme.NavFaint,
                Location = new Point(20, _navCursorY + 8),
                AutoSize = true,
                BackColor = Color.Transparent
            };
            _nav.Controls.Add(g);
            _navCursorY += 30;
        }

        void AddNav(string name, string description)
        {
            Button b = new Button
            {
                Text = name,
                AccessibleName = name,
                AccessibleDescription = description,
                TextAlign = ContentAlignment.TopLeft,
                Padding = new Padding(46, 8, 0, 0),
                FlatStyle = FlatStyle.Flat,
                Bounds = new Rectangle(16, _navCursorY, NavButtonWidth, 52),
                BackColor = Color.Transparent,
                ForeColor = Theme.NavMuted,
                Font = Theme.Ui(10.5f),
                Cursor = Cursors.Hand,
                Tag = name,
                UseVisualStyleBackColor = false
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Theme.NavHover;
            b.FlatAppearance.MouseDownBackColor = Theme.NavActive;
            b.Click += (s, e) => ShowPage(name);
            b.Paint += NavButtonPaint;
            _nav.Controls.Add(b);
            b.BringToFront();
            _navButtons.Add(b);
            _navCursorY += 56;
        }

        /// <summary>Width of one navigation button.</summary>
        const int NavButtonWidth = 200;

        /// <summary>
        /// Paints a nav entry: rounded active/hover surface, 3px bright
        /// bar on the selected entry, stroke icon, title and description.
        /// Button.Paint fires after the background and text are drawn, so
        /// the surface is repainted here and the text drawn again on top.
        /// </summary>
        void NavButtonPaint(object sender, PaintEventArgs e)
        {
            Button b = sender as Button;
            if (b == null) return;
            bool on = (string)b.Tag == _currentPage;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = Math.Max(0.6f, b.Height / 52f);

            // Rail background shows through the rounded corners.
            using (SolidBrush bg = new SolidBrush(Theme.NavBg))
                g.FillRectangle(bg, b.ClientRectangle);

            bool hover = b.ClientRectangle.Contains(b.PointToClient(Cursor.Position));
            if (on || hover)
            {
                RectangleF pill = new RectangleF(0.5f, 0.5f, b.Width - 1f, b.Height - 1f);
                Theme.FillRounded(g, pill, 10f * scale,
                                  on ? Theme.NavActive : Theme.NavHover);
            }
            if (on)
            {
                RectangleF bar = new RectangleF(0, 12f * scale,
                                                3f * scale, b.Height - 24f * scale);
                Theme.FillRounded(g, bar, 1.5f * scale, Theme.AccentBright);
            }

            Color iconColor = on ? Theme.AccentBright : Theme.NavMuted;
            DrawNavIcon(g, (string)b.Tag,
                        new RectangleF(14f * scale, (b.Height - 22f * scale) / 2f,
                                       22f * scale, 22f * scale),
                        iconColor, scale);

            int textX = (int)Math.Round(46 * scale);
            TextRenderer.DrawText(g, b.Text, b.Font,
                new Rectangle(textX, (int)Math.Round(7 * scale),
                              b.Width - textX - 8, (int)Math.Round(24 * scale)),
                on ? Theme.NavText : Theme.NavMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            string desc = b.AccessibleDescription;
            if (!string.IsNullOrEmpty(desc))
            {
                using (Font f = Theme.Ui(8f))
                {
                    TextRenderer.DrawText(g, desc, f,
                        new Rectangle(textX, (int)Math.Round(30 * scale),
                                      b.Width - textX - 8, (int)Math.Round(18 * scale)),
                        on ? Theme.NavMuted : Theme.NavFaint,
                        TextFormatFlags.Left | TextFormatFlags.EndEllipsis |
                        TextFormatFlags.NoPrefix);
                }
            }
        }

        /// <summary>Stroke icons for the seven settings pages.</summary>
        static void DrawNavIcon(Graphics g, string page, RectangleF r,
                                Color color, float scale)
        {
            using (Pen pen = new Pen(color, 1.9f * scale))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                float x = r.X, y = r.Y, w = r.Width, h = r.Height;
                if (page == "快捷键")
                {
                    // Keyboard: rounded slab + key dots.
                    Theme.StrokeRounded(g, new RectangleF(x + 1, y + h * 0.22f,
                        w - 2, h * 0.56f), 4f * scale, color, 1.9f * scale);
                    using (SolidBrush dot = new SolidBrush(color))
                    {
                        for (int i = 0; i < 3; i++)
                            g.FillEllipse(dot, x + w * (0.24f + i * 0.22f),
                                          y + h * 0.38f, 2.6f * scale, 2.6f * scale);
                        g.FillRectangle(dot, x + w * 0.3f, y + h * 0.6f,
                                        w * 0.4f, 2.4f * scale);
                    }
                }
                else if (page == "画笔")
                {
                    g.DrawLines(pen, new PointF[]
                    {
                        new PointF(x + w * 0.78f, y + h * 0.1f),
                        new PointF(x + w * 0.22f, y + h * 0.72f),
                        new PointF(x + w * 0.1f, y + h * 0.92f),
                        new PointF(x + w * 0.3f, y + h * 0.8f),
                        new PointF(x + w * 0.9f, y + h * 0.24f)
                    });
                    g.DrawLine(pen, x + w * 0.62f, y + h * 0.26f,
                               x + w * 0.76f, y + h * 0.4f);
                }
                else if (page == "截图")
                {
                    // Crop corners.
                    float c = w * 0.3f;
                    g.DrawLines(pen, new PointF[] {
                        new PointF(x + c, y + 1), new PointF(x + 1, y + 1),
                        new PointF(x + 1, y + c) });
                    g.DrawLines(pen, new PointF[] {
                        new PointF(x + w - c, y + 1), new PointF(x + w - 1, y + 1),
                        new PointF(x + w - 1, y + c) });
                    g.DrawLines(pen, new PointF[] {
                        new PointF(x + 1, y + h - c), new PointF(x + 1, y + h - 1),
                        new PointF(x + c, y + h - 1) });
                    g.DrawLines(pen, new PointF[] {
                        new PointF(x + w - 1, y + h - c),
                        new PointF(x + w - 1, y + h - 1),
                        new PointF(x + w - c, y + h - 1) });
                }
                else if (page == "鼠标")
                {
                    Theme.StrokeRounded(g, new RectangleF(x + w * 0.24f, y + 1,
                        w * 0.52f, h - 2), w * 0.26f, color, 1.9f * scale);
                    g.DrawLine(pen, x + w * 0.5f, y + h * 0.2f,
                               x + w * 0.5f, y + h * 0.38f);
                }
                else if (page == "缩放")
                {
                    g.DrawEllipse(pen, x + 2, y + 2, w * 0.62f, h * 0.62f);
                    g.DrawLine(pen, x + w * 0.62f, y + h * 0.62f,
                               x + w - 2, y + h - 2);
                    g.DrawLine(pen, x + w * 0.2f, y + h * 0.33f,
                               x + w * 0.46f, y + h * 0.33f);
                    g.DrawLine(pen, x + w * 0.33f, y + h * 0.2f,
                               x + w * 0.33f, y + h * 0.46f);
                }
                else if (page == "常规")
                {
                    // Sliders.
                    float[] rows = new float[] { 0.28f, 0.5f, 0.72f };
                    float[] knobs = new float[] { 0.68f, 0.34f, 0.55f };
                    for (int i = 0; i < 3; i++)
                    {
                        float yy = y + h * rows[i];
                        g.DrawLine(pen, x + 2, yy, x + w - 2, yy);
                        using (SolidBrush knob = new SolidBrush(Theme.NavBg))
                            g.FillEllipse(knob, x + w * knobs[i] - 3.4f * scale,
                                          yy - 3.4f * scale,
                                          6.8f * scale, 6.8f * scale);
                        g.DrawEllipse(pen, x + w * knobs[i] - 3.4f * scale,
                                      yy - 3.4f * scale,
                                      6.8f * scale, 6.8f * scale);
                    }
                }
                else
                {
                    // 关于: info circle.
                    g.DrawEllipse(pen, x + 2, y + 2, w - 4, h - 4);
                    g.DrawLine(pen, x + w * 0.5f, y + h * 0.44f,
                               x + w * 0.5f, y + h * 0.7f);
                    using (SolidBrush dot = new SolidBrush(color))
                        g.FillEllipse(dot, x + w * 0.5f - 1.6f * scale,
                                      y + h * 0.26f, 3.2f * scale, 3.2f * scale);
                }
            }
        }

        void ShowPage(string name)
        {
            // Remember where the user was scrolled to on the page they are
            // leaving; detaching/reattaching used to reset every page to the
            // top, which made comparing two settings on long pages painful.
            Panel leaving;
            if (_currentPage != null && _pages.TryGetValue(_currentPage, out leaving)
                && _content.Controls.Contains(leaving))
            {
                _pageScroll[_currentPage] = leaving.AutoScrollPosition;
            }
            _currentPage = name;
            Panel target;
            bool found = _pages.TryGetValue(name, out target);

            // Pages must not remain parented while hidden: they are all
            // Dock=Fill siblings occupying the same rectangle, so a later-added
            // page paints over the selected one. Detach every other page and
            // attach only the target.
            foreach (KeyValuePair<string, Panel> kv in _pages)
            {
                if (kv.Value != target && _content.Controls.Contains(kv.Value))
                    _content.Controls.Remove(kv.Value);
            }
            if (found && target != null)
            {
                if (!_content.Controls.Contains(target)) _content.Controls.Add(target);
                target.Visible = true;
                target.BringToFront();
                CenterCardColumn(target);
                Point saved;
                if (_pageScroll.TryGetValue(name, out saved))
                {
                    // AutoScrollPosition reads negative and writes positive.
                    target.AutoScrollPosition = new Point(-saved.X, -saved.Y);
                }
            }

            foreach (Button b in _navButtons)
            {
                bool on = (string)b.Tag == name;
                b.BackColor = Color.Transparent;
                b.ForeColor = on ? Theme.NavText : Theme.NavMuted;
                b.Invalidate();     // repaint the accent bar + description
            }
            RefreshStatusLine();
        }

        /// <summary>
        /// Centres the card column in the visible page instead of pinning it
        /// to the left with a growing band of dead background on the right
        /// when the window is widened or maximised.
        /// </summary>
        void CenterCardColumn(Panel page)
        {
            if (page == null) return;
            int pageW = page.ClientSize.Width;
            if (pageW <= 0) return;
            foreach (Control c in page.Controls)
            {
                Panel card = c as Panel;
                if (card == null) continue;
                int left = (pageW - card.Width) / 2;
                int minLeft = (int)Math.Round(PagePadX * _dpiScale);
                card.Left = Math.Max(minLeft, left);
            }
            Label title, sub;
            if (_pageTitles.TryGetValue(_currentPage, out title) && title != null)
            {
                int left = Math.Max((int)Math.Round(PagePadX * _dpiScale),
                                    (pageW - (int)Math.Round(CardWidth * _dpiScale)) / 2);
                title.Left = left + 4;
                if (_pageSubtitles.TryGetValue(_currentPage, out sub) && sub != null)
                    sub.Left = left + 4;
            }
        }

        /// <summary>
        /// Creates a page holding an inner card column.
        ///
        /// AutoScroll is ON. An earlier version had it off, reasoning that the
        /// window was fixed-size and every page fit. Measurement disproved that:
        /// the 快捷键 page needs 1477px of cards in a 684px viewport, and
        /// 画笔/截图/常规 overflowed too, so their last cards were simply
        /// unreachable. Scrolling is the only fix that keeps working as content
        /// grows, and a ScrollableControl also handles the mouse wheel itself.
        ///
        /// The page keeps Dock=Fill and cards keep explicit Y offsets: the card
        /// column (780px + 8px pad) is far narrower than the viewport, so the
        /// scrollbar that appears cannot force a horizontal scrollbar.
        /// </summary>
        Panel NewPage(string name)
        {
            return NewPage(name, "");
        }

        Panel NewPage(string name, string description)
        {
            // Cards are parented straight to the page: an extra container Panel
            // adds no value here and brings a class of clipping/docking bugs.
            Panel page = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Bg,
                AutoScroll = true,
                Visible = false
            };

            _pages[name] = page;
            _currentBuildingPage = page;

            // Page heading inside the scroll area: the window header never
            // changes, so without this the only "where am I" signal was the
            // nav highlight. Title + one-line summary, aligned with the
            // card column by CenterCardColumn.
            Label title = new Label
            {
                Text = name,
                Font = Theme.Ui(17f, FontStyle.Bold),
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(PagePadX + 4, 4),
                BackColor = Color.Transparent
            };
            page.Controls.Add(title);
            _pageTitles[name] = title;

            int top = 4 + title.PreferredHeight + 2;
            if (!string.IsNullOrEmpty(description))
            {
                Label sub = new Label
                {
                    Text = description,
                    Font = Theme.Ui(9f),
                    ForeColor = TextSub,
                    AutoSize = true,
                    MaximumSize = new Size(CardWidth - 16, 0),
                    Location = new Point(PagePadX + 4, top),
                    BackColor = Color.Transparent
                };
                page.Controls.Add(sub);
                _pageSubtitles[name] = sub;
                top += sub.PreferredHeight + 4;
            }
            _currentPageTop = top + 10;
            _cardCursorY = _currentPageTop;
            _cards = new List<Panel>();
            _cardContentTop = 52;

            // Cards are stacked with explicit Y offsets. Docking inside a
            // Dock=Fill host is fragile: children can land in zero-height slots
            // and never repaint. This dialog is fixed-size, so absolute
            // placement is simpler and reliably painted.
            //
            // Heights are provisional: FinishPage() measures each card's real
            // content afterwards, so a card can never be too short for its text.
            _cardHost = delegate(Panel card)
            {
                card.Dock = DockStyle.None;
                card.Left = PagePadX;
                card.Width = CardWidth;
                card.Top = _cardCursorY;
                page.Controls.Add(card);
                card.BringToFront();
                _cards.Add(card);
            };
            return page;
        }

        /// <summary>Width of the card column, in pixels.</summary>
        const int CardWidth = 780;

        /// <summary>Left padding of the card column inside a page.</summary>
        const int PagePadX = 8;

        /// <summary>Vertical gap between two cards.</summary>
        const int CardGap = 14;

        /// <summary>Next free Y inside the current page's card column.</summary>
        int _cardCursorY;

        /// <summary>Cards of the page currently being built, in creation order.</summary>
        List<Panel> _cards = new List<Panel>();

        /// <summary>
        /// Y offset inside the current card at which its content may start,
        /// derived from the real measured height of the heading and description.
        /// Page builders use this instead of hard-coded offsets so a long
        /// description can never overlap the controls below it.
        /// </summary>
        int _cardContentTop = 52;

        /// <summary>Bottom margin reserved inside a card below its content.</summary>
        const int CardBottomPad = 16;

        /// <summary>
        /// Sizes every card of the page to fit its children and re-stacks them.
        ///
        /// This is what makes the dialog robust: the previous version used
        /// hard-coded card heights, so a description that wrapped to three lines
        /// — or a font that rendered taller than assumed — drew straight over the
        /// controls underneath. Measuring after the fact cannot be wrong.
        /// </summary>
        void FinishPage()
        {
            int y = _currentPageTop;
            foreach (Panel card in _cards)
            {
                int needed = 0;
                foreach (Control c in card.Controls)
                {
                    int bottom = c.Bottom + c.Margin.Bottom;
                    if (bottom > needed) needed = bottom;
                }
                needed += CardBottomPad;

                // Never shrink below the height the author asked for, so a card
                // that is mostly empty keeps the intended breathing room.
                int authored = card.Tag is int ? (int)card.Tag : 0;
                // The authored height is a hint, not a floor to defend: when
                // the content measures shorter, keep at most a little
                // breathing room instead of a tall empty band.
                int floor = Math.Min(authored, needed + 28);
                card.Height = Math.Max(Math.Max(needed, floor), 60);
                card.Top = y;
                y += card.Height + CardGap;
            }
            _cardCursorY = y;

            // Give the page an explicit virtual height so AutoScroll knows how
            // far it can scroll. Without this the page keeps the docked
            // viewport height and the cards past the fold stay unreachable.
            // AutoScrollMinSize rather than Size: the page is Dock=Fill, so its
            // real height is owned by the layout engine; only the *scrollable*
            // extent should be larger.
            Panel page = _currentBuildingPage;
            if (page != null)
                page.AutoScrollMinSize = new Size(0, y);

            _cards = new List<Panel>();
        }

        /// <summary>
        /// Re-measures and re-stacks every card on every page after the DPI
        /// scale pass, and rewrites each page's scroll extent.
        ///
        /// Why this is needed: FinishPage() runs during BuildPages(), i.e.
        /// before ApplyDpiScale(). At that moment a description Label's
        /// MaximumSize width is still the authored 96 DPI value while the text
        /// itself already renders at the monitor's real DPI, so the label wraps
        /// to far more lines than it will actually need. FinishPage() faithfully
        /// reserves room for those lines, and Scale() then multiplies that
        /// generous height verbatim - producing cards with a large empty band
        /// under the heading once the widened label collapsed back to its real
        /// line count.
        ///
        /// Re-measuring here, against the scaled geometry, is the only place the
        /// true wrapped height is knowable.
        /// </summary>
        void ReflowCardHeights()
        {
            foreach (Panel page in _pages.Values)
            {
                // Cards were added Dock=None with explicit Top offsets, so the
                // authored stacking order is recovered by sorting on Top - which
                // Scale() has already multiplied along with everything else.
                List<Panel> cards = new List<Panel>();
                foreach (Control c in page.Controls)
                {
                    Panel card = c as Panel;
                    if (card != null) cards.Add(card);
                }
                cards.Sort(delegate(Panel a, Panel b) { return a.Top.CompareTo(b.Top); });

                int y = 0;
                foreach (Control c in page.Controls)
                {
                    if (c is Panel) continue;
                    if (c.Bottom + 12 > y) y = c.Bottom + 12;
                }
                foreach (Panel card in cards)
                {
                    int needed = 0;
                    foreach (Control c in card.Controls)
                    {
                        int bottom = c.Bottom + c.Margin.Bottom;
                        if (bottom > needed) needed = bottom;
                    }
                    needed += CardBottomPad;

                    // The authored floor is a 96 DPI figure, so it scales too.
                    int authored = card.Tag is int
                        ? (int)Math.Round((int)card.Tag * _dpiScale) : 0;
                    int floor = Math.Min(authored,
                        needed + (int)Math.Round(28 * _dpiScale));

                    card.Height = Math.Max(Math.Max(needed, floor), 60);
                    card.Top = y;
                    y += card.Height + (int)Math.Round(CardGap * _dpiScale);
                }

                page.AutoScrollMinSize = new Size(0, y + PagePadY);
            }
        }

        /// <summary>The page whose cards are currently being built.</summary>
        Panel _currentBuildingPage;

        /// <summary>Y where the first card starts on the page being built
        /// (below its heading).</summary>
        int _currentPageTop;

        // =====================================================================
        //  Reusable widgets
        // =====================================================================

        static Button MakeButton(string text, bool primary)
        {
            ModernButton b = new ModernButton
            {
                Text = text,
                Primary = primary,
                Font = Theme.Ui(9.5f, primary ? FontStyle.Bold : FontStyle.Regular)
            };
            return b;
        }

        /// <summary>
        /// Width a button needs to show <paramref name="text"/> without clipping
        /// its caption, including the border/inset padding WinForms adds.
        /// </summary>
        static int ButtonWidthFor(string text, Font font)
        {
            // FlatStyle buttons inset the caption; 22px covers the standard
            // 3px border plus the ~8px text margin on each side.
            return TextRenderer.MeasureText(text, font).Width + 22;
        }

        /// <summary>
        /// Grows <paramref name="b"/> to fit its caption, never shrinking it
        /// below its current width or <paramref name="minWidth"/>.
        ///
        /// Several buttons were authored with a hand-picked width that was too
        /// small for their Chinese caption ("恢复默认颜色" in 130px), so the text
        /// was cut off mid-character.
        /// </summary>
        static Button FitButton(Button b, int minWidth)
        {
            int need = ButtonWidthFor(b.Text, b.Font);
            b.Width = Math.Max(Math.Max(minWidth, need), 24);
            return b;
        }

        /// <summary>
        /// Lays out a horizontal row of buttons left to right, each sized to its
        /// own caption, with a uniform gap. Replaces hand-picked x offsets and
        /// widths, which is how the palette row ended up with captions wider
        /// than their buttons.
        /// </summary>
        static void LayoutButtonRow(int x, int y, int gap, int height, params Button[] row)
        {
            foreach (Button b in row)
            {
                FitButton(b, 88);
                b.Height = height;
                b.Left = x;
                b.Top = y;
                x = b.Right + gap;
            }
        }

        /// <summary>
        /// Creates a titled card. The heading and description are laid out with
        /// measured positions and <see cref="_cardContentTop"/> is set so page
        /// builders can place their controls below the description without
        /// guessing at its height.
        /// </summary>
        Panel Card2(string heading, string description, int height)
        {
            Panel card = new Panel
            {
                // Remember the authored height as a floor; FinishPage() may grow
                // it, never shrink it.
                Tag = height,
                Height = height,
                BackColor = Card,
                Padding = new Padding(16, 14, 16, 14),
                Margin = new Padding(0, 0, 0, 12)
            };
            // White card on the grey canvas: soft shadow, 14px radius,
            // hairline border. Painted explicitly (rather than relying on
            // BackColor) so the rounded corners show canvas, not card colour.
            card.Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                using (SolidBrush bg = new SolidBrush(Bg))
                    g.FillRectangle(bg, 0, 0, card.Width, card.Height);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF r = new RectangleF(0.5f, 0.5f,
                                              card.Width - 1, card.Height - 1);
                Theme.SoftShadow(g, r, Theme.RadiusCard * _dpiScale, _dpiScale);
                Theme.FillRounded(g, r, Theme.RadiusCard * _dpiScale, Card);
                Theme.StrokeRounded(g, r, Theme.RadiusCard * _dpiScale, Border, 1f);
            };
            _cardHost(card);

            int y = 16;

            Label h = new Label
            {
                Text = heading,
                Font = Theme.Ui(11.5f, FontStyle.Bold),
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent
            };
            card.Controls.Add(h);
            // Use the rendered height rather than the font's nominal line height.
            y += h.PreferredHeight + 4;

            if (!string.IsNullOrEmpty(description))
            {
                Label d = new Label
                {
                    Text = description,
                    Font = Theme.Ui(9f),
                    ForeColor = TextSub,
                    AutoSize = true,
                    MaximumSize = new Size(CardWidth - 48, 0),
                    Location = new Point(16, y),
                    BackColor = Color.Transparent
                };
                card.Controls.Add(d);
                y += d.PreferredHeight + 10;
            }
            else
            {
                y += 6;
            }

            _cardContentTop = y;
            return card;
        }

        /// <summary>
        /// Measures a label the way WinForms will actually render it, including
        /// wrapping. Used for the multi-line hint labels inside cards.
        /// </summary>
        static int MeasureTextHeight(string text, int width, float size, FontStyle style)
        {
            using (Font f = new Font("Microsoft YaHei UI", size, style))
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                SizeF sz = g.MeasureString(text, f, Math.Max(40, width));
                return (int)Math.Ceiling(sz.Height);
            }
        }

        /// <summary>
        /// Adds a wrapping hint label inside a card and returns the Y coordinate
        /// immediately below it, so callers can keep stacking content safely.
        /// </summary>
        int AddHint(Panel card, string text, int x, int y, int width)
        {
            Label l = new Label
            {
                Text = text,
                ForeColor = TextSub,
                Font = new Font("Microsoft YaHei UI", 9f),
                AutoSize = true,
                MaximumSize = new Size(Math.Max(80, width), 0),
                Location = new Point(x, y),
                BackColor = Color.Transparent
            };
            card.Controls.Add(l);
            return y + l.PreferredHeight + 8;
        }

        /// <summary>Set per-page by Card2 so cards land in the right container.</summary>
        Action<Panel> _cardHost = delegate { };

        static Label RowLabel(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(x, y),
                BackColor = Color.Transparent
            };
        }

        /// <summary>A hotkey capture box plus a "test availability" button.</summary>
        sealed class HotkeyBox : TextBox
        {
            public HotkeyBox()
            {
                ReadOnly = true;
                // Keycap look: white cap, strong border, mono legend.
                BackColor = Theme.Card;
                ForeColor = TextMain;
                BorderStyle = BorderStyle.FixedSingle;
                Font = Theme.Mono(10f);
                TextAlign = HorizontalAlignment.Center;
                Cursor = Cursors.Hand;
                ShortcutsEnabled = false;
            }

            /// <summary>
            /// Tab, Enter and the arrow keys are "dialog keys" to a TextBox: the
            /// container intercepts them for focus navigation and OnKeyDown never
            /// fires. That made it impossible to record combos such as Ctrl+Up,
            /// which this app actually uses by default. Claiming them as input
            /// keys routes them here instead.
            /// </summary>
            protected override bool IsInputKey(Keys keyData)
            {
                Keys code = keyData & Keys.KeyCode;
                if (code == Keys.Tab || code == Keys.Enter ||
                    code == Keys.Up || code == Keys.Down ||
                    code == Keys.Left || code == Keys.Right ||
                    code == Keys.Escape)
                    return true;
                return base.IsInputKey(keyData);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;

                if (e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete)
                {
                    Text = "";
                    return;
                }
                Keys code = e.KeyCode;
                // Ignore modifier-only presses so the user can build a combo.
                if (code == Keys.ControlKey || code == Keys.ShiftKey ||
                    code == Keys.Menu || code == Keys.LWin || code == Keys.RWin) return;

                // A bare Tab must not navigate away from the box while the user
                // is trying to bind it.
                if (code == Keys.Tab && (ModifierKeys & (Keys.Control | Keys.Alt)) == 0
                                     && (ModifierKeys & Keys.Shift) == 0)
                {
                    Text = "Tab";
                    return;
                }

                HotKey hk = new HotKey
                {
                    Key = code,
                    Ctrl = (ModifierKeys & Keys.Control) == Keys.Control,
                    Alt = (ModifierKeys & Keys.Alt) == Keys.Alt,
                    Shift = (ModifierKeys & Keys.Shift) == Keys.Shift
                };
                Text = hk.ToString();
            }

            protected override void OnEnter(EventArgs e)
            {
                base.OnEnter(e);
                BackColor = Theme.AccentSoft;
            }

            protected override void OnLeave(EventArgs e)
            {
                base.OnLeave(e);
                BackColor = Theme.Card;
            }
        }

        // =====================================================================
        //  Pages
        // =====================================================================

        void BuildPages()
        {
            AddNavGroup("常用");
            AddNav("快捷键", "全局与工具按键");
            AddNav("画笔", "笔宽、颜色与工具");
            AddNav("截图", "保存、美化、OCR、GIF");
            AddNavGroup("工具");
            AddNav("鼠标", "侧键复制粘贴 · 浮标");
            AddNav("缩放", "实时放大镜");
            AddNavGroup("系统");
            AddNav("常规", "启动与跟随滚动");
            AddNav("关于", "版本与说明");

            BuildHotkeyPage();
            BuildBrushPage();
            BuildShotPage();
            BuildMousePage();
            BuildZoomPage();
            BuildGeneralPage();
            BuildAboutPage();
        }

        void BuildHotkeyPage()
        {
            NewPage("快捷键", "点击输入框后直接按下组合键即可录制；冲突会即时提示。");

            Card2("全局快捷键",
                "点击输入框后直接按下想要的组合键即可录制。按 Backspace/Delete 清空。\n" +
                "快捷键为全局生效（软件在后台运行时也能触发）。若某个组合被系统或其它软件占用，" +
                "保存时会明确提示。", 60);

            // ---- global action hotkeys ----------------------------------------
            // The authored height is only a floor for cards that have not been
            // laid out yet; the real height always comes from measuring the rows
            // below, so this stays deliberately small.
            Panel hot = Card2("功能快捷键", "这些组合键在任何程序中都能触发。", 120);

            int y = _cardContentTop;
            const int gap = 38;

            _hkToggle = AddHotkeyRow(hot, "开关画笔（进入绘制模式）", "开关画笔", ref y, gap);
            _hkLive = AddHotkeyRow(hot, "实时缩放（放大镜）", "实时缩放", ref y, gap);
            _hkShot = AddHotkeyRow(hot, "区域截图", "区域截图", ref y, gap);
            _hkCopyShot = AddHotkeyRow(hot, "区域截图并复制", "区域截图并复制", ref y, gap);
            _hkWindowShot = AddHotkeyRow(hot, "窗口截图（整个前台窗口）", "窗口截图", ref y, gap);
            _hkPicker = AddHotkeyRow(hot, "屏幕取色器", "取色器", ref y, gap);
            _hkOcr = AddHotkeyRow(hot, "识别选区文字（OCR）", "文字识别", ref y, gap);
            _hkGif = AddHotkeyRow(hot, "录制选区为 GIF", "录制 GIF", ref y, gap);
            _hkZoomIn = AddHotkeyRow(hot, "放大画面", "放大", ref y, gap);
            _hkZoomOut = AddHotkeyRow(hot, "缩小画面", "缩小", ref y, gap);

            // ---- in-overlay tool keys ----------------------------------------
            Panel tools = Card2("绘制中的工具快捷键",
                "在画笔模式下按键切换工具。这些都是单键，不会被注册为全局热键，" +
                "因此不会影响你在其它程序里打字。", 420);

            y = _cardContentTop;
            _hkPen = AddToolKeyRow(tools, "画笔", "画笔", ref y, gap);
            _hkLine = AddToolKeyRow(tools, "直线", "直线", ref y, gap);
            _hkRect = AddToolKeyRow(tools, "矩形", "矩形", ref y, gap);
            _hkEllipse = AddToolKeyRow(tools, "椭圆", "椭圆", ref y, gap);
            _hkArrow = AddToolKeyRow(tools, "箭头", "箭头", ref y, gap);
            _hkTriangle = AddToolKeyRow(tools, "三角形", "三角形", ref y, gap);
            _hkDiamond = AddToolKeyRow(tools, "菱形", "菱形", ref y, gap);
            _hkEraser = AddToolKeyRow(tools, "橡皮擦（点击或拖动擦除标注）", "橡皮擦", ref y, gap);
            _hkText = AddToolKeyRow(tools, "文字标注", "文字标注", ref y, gap);
            _hkMosaic = AddToolKeyRow(tools, "马赛克", "马赛克", ref y, gap);
            _hkSpotlight = AddToolKeyRow(tools, "聚光灯", "聚光灯", ref y, gap);
            _hkHighlighter = AddToolKeyRow(tools, "荧光笔", "荧光笔", ref y, gap);
            _hkStep = AddToolKeyRow(tools, "序号标记", "序号标记", ref y, gap);

            // ---- other single keys -------------------------------------------
            Panel other = Card2("其它单键操作", "同样可以自定义。", 280);

            y = _cardContentTop;
            _hkClear = AddToolKeyRow(other, "清空所有标注", "清空标注", ref y, gap);
            _hkFollow = AddToolKeyRow(other, "跟随滚动模式开/关", "跟随滚动", ref y, gap);
            _hkUndo = AddToolKeyRow(other, "撤销上一笔", "撤销", ref y, gap);
            _hkRedo = AddToolKeyRow(other, "重做（恢复被撤销的标注）", "重做", ref y, gap);
            _hkSave = AddToolKeyRow(other, "保存标注图", "保存标注图", ref y, gap);
            _hkCopy = AddToolKeyRow(other, "复制到剪贴板", "复制到剪贴板", ref y, gap);

            _cardContentTop = AddHint(other,
                "提示：撤销 / 重做 / 保存 / 复制需要带 Ctrl（例如 Ctrl+Z、Ctrl+Y），这样才不会和打字冲突。",
                16, y + 2, CardWidth - 48);

            FinishPage();
        }

        /// <summary>
        /// One configurable key: which box holds it, what to call it in a
        /// message, and whether it is registered globally with Windows.
        /// </summary>
        sealed class KeyBinding
        {
            public HotkeyBox Box;
            public string Name;
            public bool Global;

            public KeyBinding(HotkeyBox box, string name, bool global)
            {
                Box = box;
                Name = name;
                Global = global;
            }
        }

        /// <summary>
        /// One hotkey row: label, capture box, and a live availability readout.
        /// The label is allowed to wrap into the space left of the box instead of
        /// being clipped.
        /// </summary>
        HotkeyBox AddHotkeyRow(Panel host, string label, string shortName,
                               ref int y, int gap)
        {
            HotkeyBox box = AddKeyRow(host, label, ref y, gap, 370, 180);
            _bindings.Add(new KeyBinding(box, shortName, true));
            return box;
        }

        /// <summary>A row for a single (non-modifier) tool key.</summary>
        HotkeyBox AddToolKeyRow(Panel host, string label, string shortName,
                                ref int y, int gap)
        {
            HotkeyBox box = AddKeyRow(host, label, ref y, gap, 370, 90);
            _bindings.Add(new KeyBinding(box, shortName, false));
            return box;
        }

        /// <summary>
        /// Shared row builder. Both row kinds differ only in how wide the
        /// capture box is, and every row must end up in <see cref="_bindings"/>
        /// or the save-time validation would silently skip it.
        /// </summary>
        HotkeyBox AddKeyRow(Panel host, string label, ref int y, int gap,
                            int boxX, int boxW)
        {
            Label l = new Label
            {
                Text = label,
                ForeColor = TextMain,
                AutoSize = true,
                MaximumSize = new Size(330, 0),
                Location = new Point(16, y + 4),
                BackColor = Color.Transparent
            };
            host.Controls.Add(l);

            HotkeyBox box = new HotkeyBox { Bounds = new Rectangle(boxX, y, boxW, 28) };
            host.Controls.Add(box);

            AttachKeyReadout(host, box, boxX + boxW + 16, y + 4);
            y += gap;
            return box;
        }

        void AttachKeyReadout(Panel host, HotkeyBox box, int x, int y)
        {
            Label state = new Label
            {
                ForeColor = TextSub,
                AutoSize = true,
                Location = new Point(x, y),
                BackColor = Color.Transparent,
                Text = ""
            };
            host.Controls.Add(state);
            _readouts[box] = state;

            box.TextChanged += (s, e) =>
            {
                if (!_loading) _lastTouched = box;
                RefreshReadouts();
            };

            // Remembering which box was edited last is what lets a clash be
            // resolved in the user's favour: the freshly typed key keeps its
            // binding and the *other* row is the one reported as conflicting.
            box.GotFocus += (s, e) => { if (!_loading) _lastTouched = box; };
        }

        /// <summary>
        /// Recomputes every key readout from scratch. Doing all of them at once
        /// (rather than just the edited row) is the whole point: a duplicate is
        /// only detectable by comparing rows, and previously the readout for the
        /// edited row said "单键可用" while the save handler later refused it.
        /// </summary>
        void RefreshReadouts()
        {
            // First pass: normalise and group the current contents.
            var parsed = new Dictionary<HotkeyBox, HotKey>();
            var groups = new Dictionary<string, List<HotkeyBox>>();
            foreach (KeyBinding b in _bindings)
            {
                string txt = (b.Box.Text ?? "").Trim();
                HotKey hk = HotKey.Parse(txt);
                parsed[b.Box] = hk;
                if (hk.IsEmpty || hk.Key == Keys.None) continue;
                string norm = hk.ToString();
                List<HotkeyBox> list;
                if (!groups.TryGetValue(norm, out list))
                {
                    list = new List<HotkeyBox>();
                    groups[norm] = list;
                }
                list.Add(b.Box);
            }

            foreach (KeyBinding b in _bindings)
            {
                Label state;
                if (!_readouts.TryGetValue(b.Box, out state)) continue;

                string txt = (b.Box.Text ?? "").Trim();
                if (txt.Length == 0)
                {
                    state.Text = b.Global ? "✗ 不能为空" : "未设置";
                    state.ForeColor = Theme.Warning;
                    continue;
                }

                HotKey hk = parsed[b.Box];
                if (hk.IsEmpty || hk.Key == Keys.None)
                {
                    state.Text = "✗ 无法识别";
                    state.ForeColor = Theme.Danger;
                    continue;
                }

                // Duplicate keys: the last box the user touched keeps the key,
                // every other holder is flagged so the clash is visible before
                // saving rather than only in a modal box afterwards.
                List<HotkeyBox> same = groups[hk.ToString()];
                if (same.Count > 1)
                {
                    bool mine = b.Box == _lastTouched ||
                                (_lastTouched == null && same[0] == b.Box);
                    if (mine)
                    {
                        state.Text = "⚠ 与其它项重复";
                        state.ForeColor = Theme.Warning;
                    }
                    else
                    {
                        state.Text = "✗ 已被占用";
                        state.ForeColor = Theme.Danger;
                    }
                    continue;
                }

                if (b.Global && hk.Modifiers() == 0 && !ModifierlessAllowed(hk.Key))
                {
                    state.Text = "✗ 全局需加修饰键";
                    state.ForeColor = Theme.Danger;
                    continue;
                }

                if (hk.Modifiers() == 0)
                {
                    state.Text = "✓ 单键可用";
                    state.ForeColor = Theme.Success;
                    continue;
                }
                bool ok = _hotkeyTester != null && _hotkeyTester(hk);
                state.Text = ok ? "✓ 可用" : "⚠ 可能被占用";
                state.ForeColor = ok ? Theme.Success
                                     : Theme.Warning;
            }

            RefreshStatusLine();
        }

        /// <summary>
        /// A one-line summary at the bottom of the hotkey page. Without it the
        /// only feedback was a modal dialog on save, which is why a duplicate
        /// could sit unnoticed in a page the user was not even looking at.
        /// </summary>

        // =====================================================================
        //  Search, dirty tracking, dependency states (v1.2.0)
        // =====================================================================

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessageW(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        static void SetCueBanner(TextBox box, string text)
        {
            // EM_SETCUEBANNER = 0x1501; placeholder text without a custom control.
            try { SendMessageW(box.Handle, 0x1501, (IntPtr)1, text); }
            catch { }
        }

        sealed class SearchEntry
        {
            public string Label;
            public string Page;
            public string Keywords;
            public override string ToString() { return Label + "  ·  " + Page; }
        }

        static readonly SearchEntry[] SearchCatalog = new SearchEntry[]
        {
            new SearchEntry { Label = "鼠标侧键复制 / 粘贴", Page = "鼠标", Keywords = "侧键 复制 粘贴 xbutton 前进 后退 copy paste" },
            new SearchEntry { Label = "交换两个侧键", Page = "鼠标", Keywords = "侧键 交换 对调" },
            new SearchEntry { Label = "鼠标浮标", Page = "鼠标", Keywords = "浮标 圆圈 指针 录屏 演示" },
            new SearchEntry { Label = "点击涟漪", Page = "鼠标", Keywords = "涟漪 点击 光环" },
            new SearchEntry { Label = "全局快捷键", Page = "快捷键", Keywords = "热键 快捷键 标注 截图 缩放" },
            new SearchEntry { Label = "工具快捷键", Page = "快捷键", Keywords = "画笔 直线 矩形 箭头 文字 橡皮" },
            new SearchEntry { Label = "笔宽与调色板", Page = "画笔", Keywords = "笔宽 颜色 调色板 荧光笔 序号" },
            new SearchEntry { Label = "箭头样式", Page = "画笔", Keywords = "箭头 实心 空心" },
            new SearchEntry { Label = "区域截图保存方式", Page = "截图", Keywords = "截图 保存 复制 钉图 文件夹 格式 png jpg" },
            new SearchEntry { Label = "截图美化", Page = "截图", Keywords = "美化 渐变 圆角 阴影 边距" },
            new SearchEntry { Label = "取色器", Page = "截图", Keywords = "取色 颜色 hex" },
            new SearchEntry { Label = "OCR 文字识别", Page = "截图", Keywords = "ocr 识别 文字 语言" },
            new SearchEntry { Label = "GIF 录制", Page = "截图", Keywords = "gif 录制 帧率 倒计时" },
            new SearchEntry { Label = "实时缩放", Page = "缩放", Keywords = "缩放 放大镜 倍率 步进" },
            new SearchEntry { Label = "跟随滚动", Page = "常规", Keywords = "滚动 跟随 滚轮 穿透" },
            new SearchEntry { Label = "开机启动 / 托盘图标", Page = "常规", Keywords = "开机 启动 托盘 最小化" },
            new SearchEntry { Label = "版本与关于", Page = "关于", Keywords = "版本 关于 1.3.0" },
        };

        void RefreshSearchResults()
        {
            if (_searchBox == null || _searchResults == null) return;
            string q = (_searchBox.Text ?? "").Trim().ToLowerInvariant();
            _searchResults.Items.Clear();
            if (q.Length == 0)
            {
                _searchResults.Visible = false;
                return;
            }
            foreach (SearchEntry entry in SearchCatalog)
            {
                if (entry.Label.ToLowerInvariant().Contains(q) ||
                    entry.Keywords.Contains(q) || entry.Page.Contains(q))
                    _searchResults.Items.Add(entry);
            }
            _searchResults.Visible = _searchResults.Items.Count > 0;
            if (_searchResults.Visible)
            {
                _searchResults.BringToFront();
                _searchResults.SelectedIndex = 0;
            }
        }

        void SearchBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                ActivateSearchResult();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Down && _searchResults.Visible)
            {
                _searchResults.Focus();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                _searchBox.Text = "";
                e.Handled = true;
            }
        }

        void ActivateSearchResult()
        {
            SearchEntry entry = _searchResults.SelectedItem as SearchEntry;
            if (entry == null) return;
            ShowPage(entry.Page);
            _searchBox.Text = "";
            _searchResults.Visible = false;
        }

        /// <summary>
        /// Uniform control styling pass. Doing it in one recursive walk -
        /// instead of at 80 creation sites - is what keeps a newly added
        /// control from quietly shipping with system colours.
        /// </summary>
        void StyleControlsRecursive(Control root)
        {
            foreach (Control c in root.Controls)
            {
                CheckBox chk = c as CheckBox;
                if (chk != null && !(chk is ToggleCheckBox))
                {
                    chk.FlatStyle = FlatStyle.Flat;
                    chk.FlatAppearance.BorderColor = Theme.BorderStrong;
                    chk.FlatAppearance.CheckedBackColor = Accent;
                    chk.FlatAppearance.MouseOverBackColor = Theme.CardHover;
                    chk.Cursor = Cursors.Hand;
                    if (chk.Font == null || chk.Font.Name != Theme.UiFontName)
                        chk.Font = Theme.Ui(9.5f);
                }
                NumericUpDown num = c as NumericUpDown;
                if (num != null)
                {
                    num.BackColor = Theme.InputBg;
                    num.ForeColor = TextMain;
                    num.BorderStyle = BorderStyle.FixedSingle;
                    num.Font = Theme.Ui(9.5f);
                }
                TextBox txt = c as TextBox;
                if (txt != null && !(txt is HotkeyBox) && txt != _searchBox)
                {
                    txt.BackColor = Theme.InputBg;
                    txt.ForeColor = TextMain;
                    txt.BorderStyle = BorderStyle.FixedSingle;
                }
                TrackBar track = c as TrackBar;
                if (track != null)
                {
                    track.BackColor = Card;
                    track.Cursor = Cursors.Hand;
                }
                StyleControlsRecursive(c);
            }
            // Pages other than the visible one are detached from the form, so
            // the walk above misses them; style each page explicitly.
            if (root == this)
            {
                foreach (Panel page in _pages.Values)
                    StyleControlsRecursive(page);
            }
        }

        void AttachDirtyTracking()
        {
            // The visible page is parented to the form AND in _pages, so a
            // naive two-pass walk subscribed its controls twice.
            HashSet<Control> seen = new HashSet<Control>();
            AttachDirtyRecursive(this, seen);
            foreach (Panel page in _pages.Values)
                AttachDirtyRecursive(page, seen);
        }

        void AttachDirtyRecursive(Control root, HashSet<Control> seen)
        {
            foreach (Control c in root.Controls)
            {
                if (!seen.Add(c)) continue;
                CheckBox chk = c as CheckBox;
                if (chk != null) chk.CheckedChanged += (s, e) => MarkDirty();
                NumericUpDown num = c as NumericUpDown;
                if (num != null) num.ValueChanged += (s, e) => MarkDirty();
                ComboBox cmb = c as ComboBox;
                if (cmb != null) cmb.SelectedIndexChanged += (s, e) => MarkDirty();
                TrackBar track = c as TrackBar;
                if (track != null) track.ValueChanged += (s, e) => MarkDirty();
                TextBox txt = c as TextBox;
                if (txt != null && txt != _searchBox)
                    txt.TextChanged += (s, e) => MarkDirty();
                ColorSwatchButton swatch = c as ColorSwatchButton;
                if (swatch != null) swatch.TextChanged += (s, e) => MarkDirty();
                AttachDirtyRecursive(c, seen);
            }
        }

        void MarkDirty()
        {
            if (_loading) return;
            if (!_dirty)
            {
                _dirty = true;
                RefreshStatusLine();
            }
            RefreshEnabledStates();
        }

        /// <summary>
        /// Greys out the settings that only apply while a parent switch is
        /// on. Previously every control stayed editable, so users changed
        /// beautify padding with beautify off and concluded it was broken.
        /// </summary>
        void RefreshEnabledStates()
        {
            if (_chkBeautify != null)
            {
                bool on = _chkBeautify.Checked;
                SetEnabled(on, _numBeautifyPad, _numBeautifyRadius,
                           _chkBeautifyShadow, _btnBeautifyColor1,
                           _btnBeautifyColor2, _btnBeautifySwap);
            }
            if (_chkSideButtons != null && _chkSideSwapped != null)
                _chkSideSwapped.Enabled = _chkSideButtons.Checked;
            if (_chkSpot != null)
            {
                bool on = _chkSpot.Checked;
                SetEnabled(on, _spotRadiusTrack, _numSpotRadius, _numSpotRing,
                           _numSpotSmooth, _btnSpotFill, _numSpotFillAlpha,
                           _btnSpotRing, _numSpotRingAlpha);
            }
            if (_chkRipple != null)
            {
                bool on = _chkRipple.Checked;
                SetEnabled(on, _numRippleSize, _btnRippleLeft,
                           _btnRippleRight, _btnRippleMiddle);
            }
            if (_chkScrollFollow != null)
            {
                bool on = _chkScrollFollow.Checked;
                SetEnabled(on, _chkWheelScroll, _chkClickThrough);
            }
            if (_chkAutoSave != null)
            {
                SetEnabled(_chkAutoSave.Checked, _txtFolder, _btnBrowse);
            }
        }

        static void SetEnabled(bool on, params Control[] controls)
        {
            foreach (Control c in controls)
                if (c != null) c.Enabled = on;
        }

        void CancelWithConfirm()
        {
            if (_dirty && PromptOverride == null)
            {
                DialogResult r = MessageBox.Show(this,
                    "有未保存的修改，确定要放弃吗？", "ScreenPen 设置",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) return;
            }
            DialogResult = DialogResult.Cancel;
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Ctrl+S saves; Ctrl+1..7 jumps pages. While a HotkeyBox has
            // focus every key belongs to the recorder - ProcessCmdKey runs
            // before OnKeyDown, so without this guard Ctrl+S could never
            // be recorded as a binding (it saved the dialog instead).
            if (ActiveControl is HotkeyBox)
                return base.ProcessCmdKey(ref msg, keyData);
            if (keyData == (Keys.Control | Keys.S))
            {
                OnSave();
                return true;
            }
            if ((keyData & Keys.Modifiers) == Keys.Control)
            {
                int n = (int)(keyData & Keys.KeyCode) - (int)Keys.D1;
                if (n >= 0 && n < _navButtons.Count)
                {
                    ShowPage((string)_navButtons[n].Tag);
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void RefreshStatusLine()
        {
            if (_status == null) return;
            if (_dirty)
            {
                SetStatus("● 有未保存的修改（Ctrl+S 保存，Esc 取消）", false);
                return;
            }
            if (_currentPage != "快捷键")
            {
                SetStatus("设置保存在 EXE 同目录的 settings.json，保存后立即生效。", true);
                return;
            }
            int clashes = 0, blanks = 0;
            foreach (KeyBinding b in _bindings)
            {
                string txt = (b.Box.Text ?? "").Trim();
                if (txt.Length == 0) { blanks++; continue; }
                HotKey hk = HotKey.Parse(txt);
                if (hk.IsEmpty || hk.Key == Keys.None) continue;
                foreach (KeyBinding o in _bindings)
                {
                    if (o == b) continue;
                    if (o.Box.Text != null && o.Box.Text.Trim().Length > 0 &&
                        HotKey.Parse(o.Box.Text).ToString() == hk.ToString())
                    { clashes++; break; }
                }
            }
            if (clashes > 0)
                SetStatus("有 " + clashes + " 个快捷键重复，重复的键只有其中一个能用。", false);
            else if (blanks > 0)
                SetStatus("有 " + blanks + " 项快捷键为空。", false);
            else
                SetStatus("快捷键没有冲突，可以保存。", true);
        }

        void BuildBrushPage()
        {
            NewPage("画笔", "笔宽、调色板与各标注工具的尺寸和样式。");

            Panel size = Card2("笔宽与工具尺寸", "滚轮也可在绘制时实时调整笔宽（Ctrl+滚轮）。", 190);

            int y = _cardContentTop;
            size.Controls.Add(RowLabel("当前笔宽", 16, y + 4));
            _numWidth = new NumericUpDown
            {
                Bounds = new Rectangle(190, y, 80, 28),
                Minimum = 1, Maximum = 100,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            size.Controls.Add(_numWidth);

            size.Controls.Add(RowLabel("最小 / 最大", 300, y + 4));
            _numMin = new NumericUpDown
            {
                Bounds = new Rectangle(430, y, 70, 28),
                Minimum = 1, Maximum = 100,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            _numMax = new NumericUpDown
            {
                Bounds = new Rectangle(510, y, 70, 28),
                Minimum = 1, Maximum = 100,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            size.Controls.Add(_numMin);
            size.Controls.Add(_numMax);
            y += 36;

            _widthTrack = new TrackBar
            {
                Bounds = new Rectangle(186, y, 360, 34),
                Minimum = 1, Maximum = 40, Value = 3,
                TickStyle = TickStyle.None, BackColor = Card
            };
            size.Controls.Add(_widthTrack);

            _widthPreview = new Label
            {
                Bounds = new Rectangle(16, y + 2, 160, 40),
                BackColor = Color.Transparent
            };
            size.Controls.Add(_widthPreview);
            y += 44;

            // Text and mosaic sizes are per-tool, so they live here rather than
            // being buried in the tool pages.
            size.Controls.Add(RowLabel("文字大小 (px)", 16, y + 4));
            _numTextSize = new NumericUpDown
            {
                Bounds = new Rectangle(190, y, 80, 28),
                Minimum = 8, Maximum = 200, Increment = 2,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            size.Controls.Add(_numTextSize);

            size.Controls.Add(RowLabel("马赛克块大小 (px)", 300, y + 4));
            _numMosaic = new NumericUpDown
            {
                Bounds = new Rectangle(470, y, 80, 28),
                Minimum = 3, Maximum = 80,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            size.Controls.Add(_numMosaic);

            _numWidth.ValueChanged += (s, e) =>
            {
                _widthTrack.Value = Math.Max(_widthTrack.Minimum,
                    Math.Min(_widthTrack.Maximum, (int)_numWidth.Value));
                UpdateWidthPreview();
            };
            _widthTrack.ValueChanged += (s, e) =>
            {
                _numWidth.Value = _widthTrack.Value;
                UpdateWidthPreview();
            };

            Panel colors = Card2("调色板", "点击色块可修改颜色。第 1 个色块是默认颜色。数字键 1~8 对应顺序。", 230);

            _paletteHost = new Panel
            {
                Bounds = new Rectangle(16, _cardContentTop, 740, 92),
                BackColor = Color.Transparent
            };
            colors.Controls.Add(_paletteHost);

            int by = _cardContentTop + 104;
            Button add = MakeButton("+ 添加颜色", false);
            add.Click += (s, e) =>
            {
                if (_draft.Palette.Count >= 12) { Warn("最多 12 种颜色。"); return; }
                _draft.Palette.Add("#888888");
                MarkDirty();
                RebuildPalette();
            };
            colors.Controls.Add(add);

            Button del = MakeButton("- 删除末位", false);
            del.Click += (s, e) =>
            {
                if (_draft.Palette.Count <= 1) { Warn("至少需要保留 1 种颜色。"); return; }
                _draft.Palette.RemoveAt(_draft.Palette.Count - 1);
                MarkDirty();
                RebuildPalette();
            };
            colors.Controls.Add(del);

            Button resetColors = MakeButton("恢复默认颜色", false);
            resetColors.Click += (s, e) =>
            {
                _draft.Palette = new Settings().Palette;
                MarkDirty();
                RebuildPalette();
            };
            colors.Controls.Add(resetColors);

            // Size each button to its own caption and place them in one row.
            LayoutButtonRow(16, by, 10, 32, add, del, resetColors);

            Panel style = Card2("线条与指针", "", 200);
            int sy = _cardContentTop;

            _chkSmooth = new ToggleCheckBox
            {
                Text = "平滑线条（抗锯齿）",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, sy),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            style.Controls.Add(_chkSmooth);
            // The hint goes BELOW the checkbox, not beside it. It used to sit at
            // the checkbox's own Y with x=34, which put the hint straight on top
            // of the label the user was meant to read.
            sy += _chkSmooth.PreferredSize.Height + 4;
            sy = AddHint(style, "关闭后线条呈像素感，适合在放大画面中做精确标注。", 34, sy, CardWidth - 90);
            sy += 12;

            _chkBrushCursor = new ToggleCheckBox
            {
                Text = "使用画笔图标作为鼠标指针",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, sy),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            style.Controls.Add(_chkBrushCursor);
            sy += 30;

            style.Controls.Add(RowLabel("指针大小", 34, sy + 4));
            _numBrushSize = new NumericUpDown
            {
                Bounds = new Rectangle(190, sy, 80, 28),
                Minimum = 16, Maximum = 128, Increment = 4,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            style.Controls.Add(_numBrushSize);

            sy += 38;
            _chkModCtrl = ModBox(style, "按住 Ctrl 拖动画矩形", 16, sy);
            _chkModTab = ModBox(style, "按住 Tab 拖动画椭圆", 396, sy);
            sy += 28;
            _chkModShift = ModBox(style, "按住 Shift 拖动画直线", 16, sy);
            _chkModCtrlShift = ModBox(style, "按住 Ctrl+Shift 画箭头", 396, sy);

            _cardContentTop = AddHint(style,
                "工具键（默认 P/L/R/O/A/T/M/K/H/N）先选中工具；按住上面的修饰键时，" +
                "本次拖动会临时改用对应形状，松开后恢复原工具。",
                16, sy + 34, CardWidth - 48);

            BuildNewToolsCard();
            FinishPage();
        }

        /// <summary>
        /// Settings for the tools added in the tier-1 pass: the highlighter, the
        /// arrow shaft styles, and the numbered step badges. Grouped into one
        /// card because they are all "how the new tools draw" rather than
        /// "which key selects them".
        /// </summary>
        void BuildNewToolsCard()
        {
            Panel t = Card2("荧光笔与序号",
                "荧光笔用半透明色块压住文字，透明度独立于画笔颜色；" +
                "序号标记按点击顺序自动编号，适合写操作步骤。", 300);

            int y = _cardContentTop;

            t.Controls.Add(RowLabel("荧光笔透明度", 16, y + 4));
            _numHighlightAlpha = new NumericUpDown
            {
                Bounds = new Rectangle(220, y, 80, 28),
                Minimum = 16, Maximum = 220, Increment = 5,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            t.Controls.Add(_numHighlightAlpha);
            t.Controls.Add(RowLabel("数值越小越透明", 316, y + 4));
            y += 40;

            t.Controls.Add(RowLabel("箭头样式", 16, y + 4));
            _cmbArrowStyle = new LightComboBox
            {
                Bounds = new Rectangle(220, y, 160, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = CardAlt, ForeColor = TextMain, FlatStyle = FlatStyle.Flat
            };
            _cmbArrowStyle.Items.AddRange(new object[] { "直线箭头", "弧线箭头", "折线箭头" });
            t.Controls.Add(_cmbArrowStyle);
            t.Controls.Add(RowLabel("对新画的箭头生效", 396, y + 4));
            y += 40;

            t.Controls.Add(RowLabel("序号圆点大小 (px)", 16, y + 4));
            _numStepBadge = new NumericUpDown
            {
                Bounds = new Rectangle(220, y, 80, 28),
                Minimum = 16, Maximum = 120, Increment = 2,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            t.Controls.Add(_numStepBadge);
            y += 40;

            _chkStepPersistent = new ToggleCheckBox
            {
                Text = "序号跨截图连续编号（下一张图接着上一张的号码）",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            t.Controls.Add(_chkStepPersistent);

            _cardContentTop = AddHint(t,
                "在同一张截图里撤销一个序号后，它的号码会被下一个序号重新使用；" +
                "上面的选项只影响「关掉绘制模式再重新开始」时的起点。",
                16, y + 34, CardWidth - 48);
        }

        CheckBox ModBox(Panel host, string text, int x, int y)
        {
            CheckBox c = new ToggleCheckBox
            {
                Text = text,
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(x, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            host.Controls.Add(c);
            return c;
        }

        void BuildZoomPage()
        {
            NewPage("缩放", "实时放大镜的步进与倍率范围。");

            Panel z = Card2("实时缩放",
                "在实时缩放模式下移动鼠标到屏幕边缘即可平移画面；滚轮调整倍率。", 240);

            int y = _cardContentTop;
            z.Controls.Add(RowLabel("每次滚轮步进 (%)", 16, y + 4));
            _numStep = new NumericUpDown
            {
                Bounds = new Rectangle(220, y, 80, 28),
                Minimum = 5, Maximum = 200, Increment = 5,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            z.Controls.Add(_numStep);
            y += 40;

            z.Controls.Add(RowLabel("最小倍率", 16, y + 4));
            _numMinZoom = new NumericUpDown
            {
                Bounds = new Rectangle(220, y, 80, 28),
                Minimum = 0.10m, Maximum = 1.00m, DecimalPlaces = 2, Increment = 0.05m,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            z.Controls.Add(_numMinZoom);

            z.Controls.Add(RowLabel("最大倍率", 340, y + 4));
            _numMaxZoom = new NumericUpDown
            {
                Bounds = new Rectangle(450, y, 80, 28),
                Minimum = 1.00m, Maximum = 32.00m, DecimalPlaces = 2, Increment = 0.5m,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            z.Controls.Add(_numMaxZoom);
            y += 42;

            _chkMagnifier = new ToggleCheckBox
            {
                Text = "缩放时显示鼠标位置指示圈",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            z.Controls.Add(_chkMagnifier);

            Panel tips = Card2("操作说明", "", 210);
            int ty = _cardContentTop;
            ty = AddHint(tips, "· 鼠标滚轮向上：放大；向下：缩小（以光标位置为锚点，视线不跳）", 16, ty, CardWidth - 48);
            ty = AddHint(tips, "· 光标靠近画面边缘：画面自动跟随滚动（边缘 24 像素内触发）", 16, ty, CardWidth - 48);
            ty = AddHint(tips, "· 按住鼠标右键拖动：自由平移画面", 16, ty, CardWidth - 48);
            ty = AddHint(tips, "· 按 Ctrl+↑ / Ctrl+↓：以外接键盘放大或缩小", 16, ty, CardWidth - 48);
            ty = AddHint(tips, "· 按 0：复位视图（回到 100% 并回到左上角）", 16, ty, CardWidth - 48);
            _cardContentTop = ty;

            FinishPage();
        }

        void BuildShotPage()
        {
            NewPage("截图", "区域截图的保存方式，以及美化、取色、OCR 与 GIF。");

            Panel s = Card2("截图方式",
                "上方热键（默认 Ctrl+Alt+S）会先让你在屏幕上框选区域，再保存。\n" +
                "框选时：拖动选择区域 · Enter 保存 · Ctrl+C 直接复制 · Esc 取消 · " +
                "双击选区内部直接保存 · 方向键微调（按住 Shift 加速）。", 200);

            int y = _cardContentTop;

            _chkRegionDim = new ToggleCheckBox
            {
                Text = "框选时压暗选区以外的部分",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            s.Controls.Add(_chkRegionDim);

            _chkRegionSize = new ToggleCheckBox
            {
                Text = "显示选区像素尺寸",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(396, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            s.Controls.Add(_chkRegionSize);

            Panel save = Card2("保存位置与格式",
                "默认每次截图都会弹出「另存为」对话框，由你自己选择路径。" +
                "如果勾选下面的选项，则静默保存到指定目录，不再弹窗。", 200);

            y = _cardContentTop;
            _chkAutoSave = new ToggleCheckBox
            {
                Text = "直接保存到指定目录（不弹出保存对话框）",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            save.Controls.Add(_chkAutoSave);
            y += 36;

            _txtFolder = new TextBox
            {
                Bounds = new Rectangle(16, y, 600, 28),
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            save.Controls.Add(_txtFolder);

            Button browse = MakeButton("浏览…", false);
            _btnBrowse = browse;
            browse.Bounds = new Rectangle(626, y - 1, 90, 30);
            FitButton(browse, 90);
            browse.Top = y - 1;
            browse.Height = 30;
            browse.Click += (s2, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    fbd.Description = "选择截图保存目录";
                    if (Directory.Exists(_txtFolder.Text)) fbd.SelectedPath = _txtFolder.Text;
                    if (fbd.ShowDialog(this) == DialogResult.OK) _txtFolder.Text = fbd.SelectedPath;
                }
            };
            save.Controls.Add(browse);
            y += 42;

            save.Controls.Add(RowLabel("格式", 16, y + 4));
            _cmbFormat = new LightComboBox
            {
                Bounds = new Rectangle(90, y, 130, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = CardAlt, ForeColor = TextMain, FlatStyle = FlatStyle.Flat
            };
            _cmbFormat.Items.AddRange(new object[] { "png", "jpg", "bmp" });
            save.Controls.Add(_cmbFormat);

            _chkSound = new ToggleCheckBox
            {
                Text = "截图后播放提示音",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(260, y + 4),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            save.Controls.Add(_chkSound);

            Panel scope = Card2("截图范围", "", 150);
            int sy = _cardContentTop;
            sy = AddHint(scope, "区域截图只包含你框选的那一块，不会截到整个桌面。", 16, sy, CardWidth - 48);
            sy = AddHint(scope, "如果先进入画笔模式再截图，标注会一并烤进图片里。", 16, sy, CardWidth - 48);
            _cardContentTop = AddHint(scope,
                "托盘菜单里也可以直接选择「整屏截图」或「复制整屏」。", 16, sy, CardWidth - 48);

            BuildBeautifyCard();
            BuildPickerCard();
            BuildOcrCard();
            BuildGifCard();
            FinishPage();
        }

        /// <summary>
        /// The "beautify" card: wraps saved screenshots in a padded gradient card
        /// with rounded corners and a soft shadow, the way CleanShot X / Shottr /
        /// Xnapper do. Off by default because it changes the saved file's
        /// dimensions, which would surprise anyone who just wants the pixels.
        /// </summary>
        void BuildBeautifyCard()
        {
            Panel b = Card2("美化截图",
                "开启后，保存的图片会自动加一圈渐变背景、圆角和柔和阴影，" +
                "适合直接发到聊天窗口或文档里。复制到剪贴板和贴图不受影响。", 120);

            int y = _cardContentTop;

            _chkBeautify = new ToggleCheckBox
            {
                Text = "保存时自动美化（图片尺寸会变大）",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            b.Controls.Add(_chkBeautify);
            y += 38;

            b.Controls.Add(RowLabel("内边距 (px)", 16, y + 4));
            _numBeautifyPad = new NumericUpDown
            {
                Bounds = new Rectangle(190, y, 80, 28),
                Minimum = 0, Maximum = 400, Increment = 4,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            b.Controls.Add(_numBeautifyPad);

            b.Controls.Add(RowLabel("圆角 (px)", 300, y + 4));
            _numBeautifyRadius = new NumericUpDown
            {
                Bounds = new Rectangle(430, y, 80, 28),
                Minimum = 0, Maximum = 200, Increment = 2,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            b.Controls.Add(_numBeautifyRadius);
            y += 40;

            _chkBeautifyShadow = new ToggleCheckBox
            {
                Text = "添加柔和阴影",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            b.Controls.Add(_chkBeautifyShadow);
            y += 38;

            b.Controls.Add(RowLabel("背景渐变", 16, y + 4));
            _btnBeautifyColor1 = new ColorSwatchButton { Text = "#6D5BFF" };
            _btnBeautifyColor1.Bounds = new Rectangle(120, y - 1, 130, 30);
            _btnBeautifyColor1.Click += (s, e) => PickColorFor(_btnBeautifyColor1);
            b.Controls.Add(_btnBeautifyColor1);

            _btnBeautifyColor2 = new ColorSwatchButton { Text = "#22B8CF" };
            _btnBeautifyColor2.Bounds = new Rectangle(260, y - 1, 130, 30);
            _btnBeautifyColor2.Click += (s, e) => PickColorFor(_btnBeautifyColor2);
            b.Controls.Add(_btnBeautifyColor2);

            Button swap = MakeButton("对调", false);
            _btnBeautifySwap = swap;
            swap.Click += (s, e) =>
            {
                string tmp = _btnBeautifyColor1.Text;
                _btnBeautifyColor1.Text = _btnBeautifyColor2.Text;
                _btnBeautifyColor2.Text = tmp;
            };
            b.Controls.Add(swap);
            LayoutButtonRow(400, y - 1, 10, 30, swap);

            _cardContentTop = AddHint(b,
                "颜色可以填 #RRGGBB 形式，也可以点按钮用屏幕取色器选取。",
                16, y + 34, CardWidth - 48);
        }

        /// <summary>Loupe geometry for the screen colour picker.</summary>
        void BuildPickerCard()
        {
            Panel p = Card2("屏幕取色器",
                "按下取色快捷键后，鼠标旁边会出现放大镜，点击左键取色，" +
                "右键或 Esc 取消。取到的颜色会替换当前调色板中选中的那一格，并复制色号。", 190);

            int y = _cardContentTop;

            p.Controls.Add(RowLabel("放大镜大小 (px)", 16, y + 4));
            _numPickerLoupe = new NumericUpDown
            {
                Bounds = new Rectangle(220, y, 80, 28),
                Minimum = 60, Maximum = 400, Increment = 10,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            p.Controls.Add(_numPickerLoupe);
            y += 40;

            p.Controls.Add(RowLabel("放大倍数", 16, y + 4));
            _numPickerZoom = new NumericUpDown
            {
                Bounds = new Rectangle(220, y, 80, 28),
                Minimum = 2, Maximum = 32, Increment = 1,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            p.Controls.Add(_numPickerZoom);

            _cardContentTop = AddHint(p,
                "放大镜里每个方块就是屏幕上的一个真实像素，中间十字对准的那个才会被取走。",
                16, y + 34, CardWidth - 48);
        }

        /// <summary>
        /// OCR settings. Recognition uses the OCR engine built into Windows, so
        /// there is nothing to install; the available languages depend on what the
        /// user has added under 设置 → 时间和语言 → 语言.
        /// </summary>
        void BuildOcrCard()
        {
            Panel p = Card2("文字识别（OCR）",
                "在区域选择界面按 O，或按 Ctrl+Alt+O，即可识别选区里的文字。" +
                "识别由 Windows 自带的 OCR 引擎完成，不联网、不上传任何内容。", 120);

            int y = _cardContentTop;

            string detail;
            string[] langs = Ocr.AvailableLanguages();
            bool avail = Ocr.IsAvailable(out detail);

            _chkOcrCopy = new ToggleCheckBox
            {
                Text = "识别后自动复制到剪贴板",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            p.Controls.Add(_chkOcrCopy);
            y += 34;

            _chkOcrLines = new ToggleCheckBox
            {
                Text = "保留原来的换行",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            p.Controls.Add(_chkOcrLines);
            y += 34;

            p.Controls.Add(RowLabel("小图放大倍数", 16, y + 4));
            _numOcrUpscale = new NumericUpDown
            {
                Bounds = new Rectangle(220, y, 80, 28),
                Minimum = 0, Maximum = 8, Increment = 1,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            p.Controls.Add(_numOcrUpscale);
            y += 40;

            p.Controls.Add(RowLabel("识别语言", 16, y + 4));
            _cmbOcrLang = new LightComboBox
            {
                Bounds = new Rectangle(220, y, 260, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = CardAlt, ForeColor = TextMain, FlatStyle = FlatStyle.Flat
            };
            _cmbOcrLang.Items.Add("跟随系统");
            foreach (string lg in langs) _cmbOcrLang.Items.Add(lg);
            p.Controls.Add(_cmbOcrLang);

            string hint;
            if (!avail)
                hint = "当前系统没有可用的识别语言，请在 Windows 设置里添加语言后重试。" + detail;
            else if (langs.Length == 0)
                hint = "没有检测到已安装的识别语言，请在 Windows 设置 → 时间和语言 → 语言 中添加。";
            else
                hint = "已安装的识别语言：" + string.Join("、", langs) +
                       "。选「跟随系统」时会用 Windows 的默认语言。";
            _cardContentTop = AddHint(p, hint, 16, y + 34, CardWidth - 48);
        }

        /// <summary>GIF recording settings.</summary>
        void BuildGifCard()
        {
            Panel p = Card2("录制 GIF 动图",
                "在区域选择界面按 G，或按 Ctrl+Alt+G，即可把选区录制成 GIF。" +
                "录制时选区周围会出现红框和状态条，按 Esc 结束；红框不会被录进画面。", 120);

            int y = _cardContentTop;

            p.Controls.Add(RowLabel("帧率 (帧/秒)", 16, y + 4));
            _numGifFps = new NumericUpDown
            {
                Bounds = new Rectangle(220, y, 80, 28),
                Minimum = 2, Maximum = 25, Increment = 1,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            p.Controls.Add(_numGifFps);
            y += 40;

            p.Controls.Add(RowLabel("最长录制 (秒)", 16, y + 4));
            _numGifMax = new NumericUpDown
            {
                Bounds = new Rectangle(220, y, 80, 28),
                Minimum = 1, Maximum = 300, Increment = 5,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            p.Controls.Add(_numGifMax);
            y += 40;

            p.Controls.Add(RowLabel("开始前倒计时 (秒)", 16, y + 4));
            _numGifCountdown = new NumericUpDown
            {
                Bounds = new Rectangle(220, y, 80, 28),
                Minimum = 0, Maximum = 10, Increment = 1,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            p.Controls.Add(_numGifCountdown);
            y += 40;

            _chkGifBorder = new ToggleCheckBox
            {
                Text = "录制时显示红框和状态条",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            p.Controls.Add(_chkGifBorder);
            y += 34;

            _chkGifLoop = new ToggleCheckBox
            {
                Text = "循环播放",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            p.Controls.Add(_chkGifLoop);
            y += 34;

            _chkGifSkip = new ToggleCheckBox
            {
                Text = "画面没变化时合并帧（文件更小）",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            p.Controls.Add(_chkGifSkip);

            _cardContentTop = AddHint(p,
                "帧率越高越流畅，文件也越大；10 帧/秒适合大多数演示。" +
                "「合并帧」会把连续相同的画面合成一帧，静态内容占用的空间会小很多。",
                16, y + 34, CardWidth - 48);
        }

        /// <summary>
        /// Selects the saved OCR language, falling back to 跟随系统 when the
        /// language is no longer installed (the user may have removed it since).
        /// </summary>
        void SelectOcrLanguage(string tag)
        {
            int idx = 0;   // "跟随系统"
            if (!string.IsNullOrEmpty(tag))
            {
                for (int i = 0; i < _cmbOcrLang.Items.Count; i++)
                    if (string.Equals(Convert.ToString(_cmbOcrLang.Items[i]), tag,
                                      StringComparison.OrdinalIgnoreCase))
                    { idx = i; break; }
            }
            if (idx < _cmbOcrLang.Items.Count) _cmbOcrLang.SelectedIndex = idx;
        }

        /// <summary>The chosen language, or "" for 跟随系统.</summary>
        string SelectedOcrLanguage()
        {
            int i = _cmbOcrLang.SelectedIndex;
            if (i <= 0) return "";
            return Convert.ToString(_cmbOcrLang.Items[i]);
        }

        /// <summary>
        /// Opens the app's own full-screen picker for a settings swatch. Reusing
        /// the real picker keeps one sampling implementation, and it is far more
        /// usable than typing hex for a colour the user is looking at.
        /// </summary>
        void PickColorFor(Button target)
        {
            Rectangle vs = Native.VirtualScreen();
            Bitmap frozen = Native.CaptureRegion(vs);
            if (frozen == null) { Warn("无法截取屏幕，请手动输入色号。"); return; }

            Color current;
            if (!Beautifier.TryParseColor(target.Text, out current)) current = Color.White;

            Color picked;
            using (ColorPickerForm picker = new ColorPickerForm(_draft, vs, frozen, true))
            {
                picker.ShowDialog(this);
                picked = picker.PickedColor;
            }
            if (!picked.IsEmpty) target.Text = Beautifier.FormatColor(picked);
        }

        // =====================================================================
        //  浮标页
        // =====================================================================

        /// <summary>
        /// Mouse side buttons remapped to copy/paste. The test pad works
        /// because the hook deliberately passes side buttons through while
        /// ScreenPen itself is in the foreground, so this window still sees
        /// the raw XButton1/XButton2 presses even after the feature is on.
        /// </summary>
        void BuildSideButtonsCard()
        {
            Panel card = Card2("鼠标侧键复制 / 粘贴",
                "把鼠标的两个侧键（通常是拇指处的前进/后退键）改成复制和粘贴，" +
                "在任何程序里都能用，原来的浏览器前进/后退会被抑制。默认关闭，保存后生效。", 300);

            int y = _cardContentTop;

            _chkSideButtons = new ToggleCheckBox
            {
                Text = "开启侧键复制 / 粘贴",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            card.Controls.Add(_chkSideButtons);
            y += 34;

            _chkSideSwapped = new ToggleCheckBox
            {
                Text = "交换两个侧键（前侧键复制、后侧键粘贴）",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            _chkSideSwapped.CheckedChanged += (s, e) => UpdateSideMappingLabel();
            card.Controls.Add(_chkSideSwapped);
            y += 36;

            _lblSideMapping = new Label
            {
                ForeColor = Accent,
                Font = Theme.Ui(9.5f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent
            };
            card.Controls.Add(_lblSideMapping);
            y += 32;

            _sideTestPad = new Panel
            {
                Bounds = new Rectangle(16, y, CardWidth - 48, 64),
                BackColor = Theme.CardAlt,
                Cursor = Cursors.Hand
            };
            _sideTestPad.Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF r = new RectangleF(1f, 1f,
                    _sideTestPad.Width - 2f, _sideTestPad.Height - 2f);
                Theme.FillRounded(g, r, 12f, Theme.CardAlt);
                using (Pen dash = new Pen(Theme.BorderStrong, 1.4f))
                {
                    dash.DashStyle = DashStyle.Dash;
                    using (GraphicsPath gp = Theme.RoundPath(r, 12f))
                        g.DrawPath(dash, gp);
                }
            };
            _sideTestLabel = new Label
            {
                Text = "测试区：把鼠标移到这里，按一下侧键试试（这里只检测，不会真的复制/粘贴）",
                ForeColor = TextSub,
                Font = Theme.Ui(9.5f),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent
            };
            _sideTestPad.Controls.Add(_sideTestLabel);
            _sideTestPad.MouseDown += SideTestPadMouseDown;
            _sideTestLabel.MouseDown += SideTestPadMouseDown;
            card.Controls.Add(_sideTestPad);
            y += 76;

            _cardContentTop = AddHint(card,
                "说明：按住 Alt 或 Win 键时侧键保持原样；在本程序自己的窗口和画笔模式下侧键不拦截。" +
                "如果某个程序以管理员身份运行而 ScreenPen 没有，粘贴可能被系统拦截（UIPI），" +
                "此时以管理员身份运行 ScreenPen 即可。鼠标驱动若已在驱动层改过侧键，Windows 收不到侧键信号，本功能也无从拦截。",
                16, y, CardWidth - 48);

            UpdateSideMappingLabel();
        }

        void UpdateSideMappingLabel()
        {
            if (_lblSideMapping == null) return;
            bool swapped = _chkSideSwapped != null && _chkSideSwapped.Checked;
            _lblSideMapping.Text = swapped
                ? "当前对应：前侧键 = 复制（Ctrl+C） · 后侧键 = 粘贴（Ctrl+V）"
                : "当前对应：后侧键 = 复制（Ctrl+C） · 前侧键 = 粘贴（Ctrl+V）";
        }

        void SideTestPadMouseDown(object sender, MouseEventArgs e)
        {
            bool swapped = _chkSideSwapped != null && _chkSideSwapped.Checked;
            string msg;
            if (e.Button == MouseButtons.XButton1)
                msg = "检测到后侧键（XButton1）→ 保存后将执行：" +
                      (swapped ? "粘贴 Ctrl+V" : "复制 Ctrl+C");
            else if (e.Button == MouseButtons.XButton2)
                msg = "检测到前侧键（XButton2）→ 保存后将执行：" +
                      (swapped ? "复制 Ctrl+C" : "粘贴 Ctrl+V");
            else
                msg = "这是" + (e.Button == MouseButtons.Left ? "左键" :
                       e.Button == MouseButtons.Right ? "右键" : "中键") +
                      "，不是侧键。侧键通常在鼠标左侧拇指处。";
            if (_sideTestLabel != null)
            {
                _sideTestLabel.Text = msg;
                _sideTestLabel.ForeColor = Accent;
            }
        }

        /// <summary>
        /// The cursor spot ("浮标"): a semi-transparent circle pinned to the
        /// pointer anywhere on the desktop, plus optional click ripples.
        ///
        /// Every control on this page funnels through <see cref="PushSpotPreview"/>,
        /// which writes the value into the draft and then asks the controller to
        /// draw it. Without that the user would be dragging sliders blind - the
        /// values only take effect on 保存, and the feature is normally still
        /// switched off while it is being set up.
        /// </summary>
        void BuildMousePage()
        {
            NewPage("鼠标", "侧键复制/粘贴、指针浮标与点击涟漪。");

            BuildSideButtonsCard();

            Panel spot = Card2("鼠标浮标",
                "在指针周围画一个半透明圆圈。录屏、演示或给别人讲操作时，观众能立刻" +
                "看到鼠标在哪。圆圈不挡点击、不抢焦点，也不会出现在本程序自己的截图和 GIF 里。", 300);

            int y = _cardContentTop;

            _chkSpot = new ToggleCheckBox
            {
                Text = "开启鼠标浮标",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            spot.Controls.Add(_chkSpot);
            y += 34;

            // Radius gets both a slider and a box: the slider is what you drag
            // while watching the circle, the box is what you type an exact
            // number into. They stay in sync in both directions.
            spot.Controls.Add(RowLabel("半径 (px)", 16, y + 4));
            _spotRadiusTrack = new TrackBar
            {
                Bounds = new Rectangle(150, y, 300, 34),
                Minimum = 6, Maximum = 400,
                TickStyle = TickStyle.None, BackColor = Card
            };
            spot.Controls.Add(_spotRadiusTrack);

            _numSpotRadius = new NumericUpDown
            {
                Bounds = new Rectangle(462, y, 80, 28),
                Minimum = 6, Maximum = 400,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            spot.Controls.Add(_numSpotRadius);
            y += 42;

            spot.Controls.Add(RowLabel("描边宽度 (px)", 16, y + 4));
            _numSpotRing = new NumericUpDown
            {
                Bounds = new Rectangle(150, y, 80, 28),
                Minimum = 0, Maximum = 24,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            spot.Controls.Add(_numSpotRing);

            spot.Controls.Add(RowLabel("跟随平滑（0 = 紧贴指针）", 300, y + 4));
            _numSpotSmooth = new NumericUpDown
            {
                Bounds = new Rectangle(560, y, 80, 28),
                Minimum = 0, Maximum = 90, Increment = 5,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            spot.Controls.Add(_numSpotSmooth);
            y += 40;

            spot.Controls.Add(RowLabel("填充颜色", 16, y + 4));
            _btnSpotFill = new ColorSwatchButton { Text = "#FFCC00" };
            _btnSpotFill.Bounds = new Rectangle(120, y - 1, 130, 30);
            _btnSpotFill.Click += (s, e) => { PickColorFor(_btnSpotFill); PushSpotPreview(); };
            spot.Controls.Add(_btnSpotFill);

            spot.Controls.Add(RowLabel("填充不透明度", 300, y + 4));
            _numSpotFillAlpha = new NumericUpDown
            {
                Bounds = new Rectangle(462, y, 80, 28),
                Minimum = 0, Maximum = 255, Increment = 5,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            spot.Controls.Add(_numSpotFillAlpha);
            y += 40;

            spot.Controls.Add(RowLabel("描边颜色", 16, y + 4));
            _btnSpotRing = new ColorSwatchButton { Text = "#FFFFFF" };
            _btnSpotRing.Bounds = new Rectangle(120, y - 1, 130, 30);
            _btnSpotRing.Click += (s, e) => { PickColorFor(_btnSpotRing); PushSpotPreview(); };
            spot.Controls.Add(_btnSpotRing);

            spot.Controls.Add(RowLabel("描边不透明度", 300, y + 4));
            _numSpotRingAlpha = new NumericUpDown
            {
                Bounds = new Rectangle(462, y, 80, 28),
                Minimum = 0, Maximum = 255, Increment = 5,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            spot.Controls.Add(_numSpotRingAlpha);
            y += 42;

            const int gap = 38;
            _hkSpot = AddHotkeyRow(spot, "开关浮标（在任何程序中都能用）", "浮标", ref y, gap);

            _cardContentTop = AddHint(spot,
                "不透明度为 0 表示不画：填充为 0 就只剩一圈描边，描边宽度或描边不透明度为 0 就只剩一个实心圆。\n" +
                "「跟随平滑」越大，圆圈追指针越慢，看起来越柔和，适合讲解；录屏想要精确对位就用 0。\n" +
                "修改本页任何一项都会立刻在桌面上生效，点「取消」则恢复原来的样子。",
                16, y + 2, CardWidth - 48);

            Panel ripple = Card2("点击涟漪",
                "按下鼠标时从点击位置扩散一圈彩色光环，让人看清你点了哪里。" +
                "光环留在点击时的位置，不会跟着指针跑。", 190);

            y = _cardContentTop;

            _chkRipple = new ToggleCheckBox
            {
                Text = "开启点击涟漪",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            ripple.Controls.Add(_chkRipple);
            y += 34;

            ripple.Controls.Add(RowLabel("最大直径 (px)", 16, y + 4));
            _numRippleSize = new NumericUpDown
            {
                Bounds = new Rectangle(150, y, 80, 28),
                Minimum = 40, Maximum = 600, Increment = 10,
                BackColor = CardAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle
            };
            ripple.Controls.Add(_numRippleSize);
            y += 40;

            ripple.Controls.Add(RowLabel("左键", 16, y + 4));
            _btnRippleLeft = new ColorSwatchButton { Text = "#1E90FF" };
            _btnRippleLeft.Bounds = new Rectangle(80, y - 1, 120, 30);
            _btnRippleLeft.Click += (s, e) => { PickColorFor(_btnRippleLeft); PushSpotPreview(); };
            ripple.Controls.Add(_btnRippleLeft);

            ripple.Controls.Add(RowLabel("右键", 220, y + 4));
            _btnRippleRight = new ColorSwatchButton { Text = "#FF4500" };
            _btnRippleRight.Bounds = new Rectangle(284, y - 1, 120, 30);
            _btnRippleRight.Click += (s, e) => { PickColorFor(_btnRippleRight); PushSpotPreview(); };
            ripple.Controls.Add(_btnRippleRight);

            ripple.Controls.Add(RowLabel("中键", 424, y + 4));
            _btnRippleMiddle = new ColorSwatchButton { Text = "#22C55E" };
            _btnRippleMiddle.Bounds = new Rectangle(488, y - 1, 120, 30);
            _btnRippleMiddle.Click += (s, e) => { PickColorFor(_btnRippleMiddle); PushSpotPreview(); };
            ripple.Controls.Add(_btnRippleMiddle);
            y += 40;

            _cardContentTop = AddHint(ripple,
                "涟漪会绘制在所有窗口之上，但完全不接收鼠标输入，因此不会影响你正在演示的程序。",
                16, y, CardWidth - 48);

            AttachSpotEvents();
            FinishPage();
        }

        /// <summary>
        /// Routes every 浮标 control to the live preview.
        ///
        /// Done in one place rather than on each control as it is created: a new
        /// slider added later is one line here instead of a forgotten event
        /// handler that silently leaves the preview stale.
        /// </summary>
        void AttachSpotEvents()
        {
            _chkSpot.CheckedChanged += (s, e) => PushSpotPreview();
            _chkRipple.CheckedChanged += (s, e) => PushSpotPreview();

            // Radius slider and box mirror each other; the guard stops the
            // round trip from recursing.
            _spotRadiusTrack.ValueChanged += (s, e) =>
            {
                if (_numSpotRadius.Value != _spotRadiusTrack.Value)
                    _numSpotRadius.Value = _spotRadiusTrack.Value;
            };
            _numSpotRadius.ValueChanged += (s, e) =>
            {
                if (_spotRadiusTrack.Value != (int)_numSpotRadius.Value)
                    _spotRadiusTrack.Value = (int)_numSpotRadius.Value;
                PushSpotPreview();
            };

            _numSpotRing.ValueChanged += (s, e) => PushSpotPreview();
            _numSpotSmooth.ValueChanged += (s, e) => PushSpotPreview();
            _numSpotFillAlpha.ValueChanged += (s, e) => PushSpotPreview();
            _numSpotRingAlpha.ValueChanged += (s, e) => PushSpotPreview();
            _numRippleSize.ValueChanged += (s, e) => PushSpotPreview();
        }

        /// <summary>
        /// Copies the 浮标 controls into the draft and asks the controller to
        /// draw the result. Called from every control on the page, so the
        /// desktop overlay tracks the sliders live.
        /// </summary>
        void PushSpotPreview()
        {
            if (_loading) return;
            CollectSpotDraft();
            Action<Settings> cb = SpotPreviewChanged;
            if (cb != null)
            {
                try { cb(_draft); }
                catch { }
            }
        }

        /// <summary>Reads the 浮标 page's controls into <see cref="_draft"/>.</summary>
        void CollectSpotDraft()
        {
            if (_chkSpot == null) return;   // page not built (should not happen)

            _draft.CursorSpotEnabled = _chkSpot.Checked;
            _draft.CursorSpotRadius = (int)_numSpotRadius.Value;
            _draft.CursorSpotRingWidth = (int)_numSpotRing.Value;
            _draft.CursorSpotSmoothing = (int)_numSpotSmooth.Value;
            _draft.CursorSpotFillColor = _btnSpotFill.Text.Trim();
            _draft.CursorSpotFillAlpha = (int)_numSpotFillAlpha.Value;
            _draft.CursorSpotRingColor = _btnSpotRing.Text.Trim();
            _draft.CursorSpotRingAlpha = (int)_numSpotRingAlpha.Value;
            _draft.CursorRippleEnabled = _chkRipple.Checked;
            _draft.CursorRippleSize = (int)_numRippleSize.Value;
            _draft.CursorRippleLeftColor = _btnRippleLeft.Text.Trim();
            _draft.CursorRippleRightColor = _btnRippleRight.Text.Trim();
            _draft.CursorRippleMiddleColor = _btnRippleMiddle.Text.Trim();
        }

        void BuildGeneralPage()
        {
            NewPage("常规", "启动方式、托盘与跟随滚动。");

            Panel g = Card2("启动与后台", "", 120);

            int y = _cardContentTop;
            _chkStartup = new ToggleCheckBox
            {
                Text = "开机自动启动（登录后自动在后台运行）",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            g.Controls.Add(_chkStartup);
            y += 34;

            _chkTray = new ToggleCheckBox
            {
                Text = "显示系统托盘图标",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            g.Controls.Add(_chkTray);
            y += 34;

            _chkMinimized = new ToggleCheckBox
            {
                Text = "启动时不自动打开本设置窗口",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            g.Controls.Add(_chkMinimized);
            y += 34;

            _cardContentTop = AddHint(g,
                "开机自启写入 HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run，" +
                "只影响当前用户，不需要管理员权限，可随时在此关闭。",
                16, y, CardWidth - 48);

            Panel follow = Card2("跟随滚动（在网页 / 文档上标注）",
                "开启后，在画笔模式下按 F 即可打开「跟随滚动」，此时滚动鼠标滚轮会真正滚动" +
                "下方的网页或文档，而你画好的标注会跟着内容一起移动，不会漂在原地。", 250);

            y = _cardContentTop;
            _chkScrollFollow = new ToggleCheckBox
            {
                Text = "允许使用跟随滚动模式（在画笔模式下按 F 开关）",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            follow.Controls.Add(_chkScrollFollow);
            y += 34;

            _chkWheelScroll = new ToggleCheckBox
            {
                Text = "滚轮滚动网页内容（关闭则滚轮改为调整笔宽）",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            follow.Controls.Add(_chkWheelScroll);
            y += 34;

            _chkClickThrough = new ToggleCheckBox
            {
                Text = "跟随期间让鼠标点击穿透到下方窗口（可滚动、点链接；此时无法再画新标注）",
                ForeColor = TextMain,
                AutoSize = true,
                Location = new Point(16, y),
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat
            };
            follow.Controls.Add(_chkClickThrough);
            y += 36;

            _cardContentTop = AddHint(follow,
                "工作方式：程序会在后台以低分辨率对比前后两帧画面，算出内容实际移动了多少像素，" +
                "再把所有标注平移相同距离。因此只有画面真的滚动了才会跟随，静止时不会漂移。\n" +
                "跟随滚动默认关闭：它需要持续截屏做比对，开启后会略微增加 CPU 占用。" +
                "如果窗口不支持滚轮（例如桌面或全屏视频），滚轮会自动回到调整笔宽。",
                16, y, CardWidth - 48);

            Panel data = Card2("数据与配置", "", 150);
            y = _cardContentTop;
            y = AddHint(data, "配置文件：" + Settings.SettingsPath(), 16, y, CardWidth - 48);

            Button open = MakeButton("打开配置目录", false);
            open.Bounds = new Rectangle(16, y, 140, 32);
            FitButton(open, 140);
            open.Left = 16;
            open.Top = y;
            open.Height = 32;
            open.Click += (s, e) =>
            {
                try
                {
                    System.Diagnostics.Process.Start("explorer.exe",
                        "/select,\"" + Settings.SettingsPath() + "\"");
                }
                catch { }
            };
            data.Controls.Add(open);
            _cardContentTop = y + 40;

            FinishPage();
        }

        void BuildAboutPage()
        {
            NewPage("关于", "版本、功能概览与当前快捷键。");
            Panel a = Card2("ScreenPen 屏幕画笔", "", 420);

            int y = _cardContentTop;
            y = AddHint(a, "版本 1.3.0", 16, y, CardWidth - 48);
            y = AddHint(a,
                "一款轻量的屏幕标注、实时缩放与区域截图工具，交互思路参照 Sysinternals ZoomIt。",
                16, y, CardWidth - 48);
            y += 4;
            y = AddHint(a, "绘图工具：画笔 · 直线 · 矩形 · 椭圆 · 箭头 · 文字标注 · 马赛克 · 聚光灯",
                        16, y, CardWidth - 48);
            y = AddHint(a, "修饰键：Ctrl=矩形 · Tab=椭圆 · Shift=直线 · Ctrl+Shift=箭头",
                        16, y, CardWidth - 48);
            y = AddHint(a, "视图：实时缩放（滚轮 + 边缘自动平移）· 右键拖动平移 · 0 复位",
                        16, y, CardWidth - 48);
            y = AddHint(a, "截图：区域框选，可保存到文件或直接复制到剪贴板",
                        16, y, CardWidth - 48);
            y = AddHint(a, "跟随滚动：滚轮滚动下方网页，标注随内容一起移动",
                        16, y, CardWidth - 48);
            y = AddHint(a, "浮标：指针旁的半透明圆圈 + 点击涟漪，可调大小 / 颜色 / 透明度",
                        16, y, CardWidth - 48);
            y += 6;

            Label hot = new Label
            {
                Text = "当前快捷键：" + _cfg.ToggleKey + " 开关画笔 · " +
                       _cfg.LiveZoomKey + " 实时缩放 · " + _cfg.ScreenshotKey + " 区域截图",
                ForeColor = Accent,
                AutoSize = true,
                MaximumSize = new Size(CardWidth - 48, 0),
                Location = new Point(16, y),
                BackColor = Color.Transparent
            };
            a.Controls.Add(hot);
            y += hot.PreferredHeight + 10;

            _cardContentTop = AddHint(a,
                "绿色免安装：不写注册表（除可选的开机自启项），配置保存在 EXE 同目录的 .settings.json。",
                16, y, CardWidth - 48);

            FinishPage();
        }

        // =====================================================================
        //  Palette editor
        // =====================================================================

        void RebuildPalette()
        {
            // Clear() alone leaks the old swatch/label handles until GC.
            while (_paletteHost.Controls.Count > 0)
            {
                Control old = _paletteHost.Controls[0];
                _paletteHost.Controls.Remove(old);
                old.Dispose();
            }

            // Swatch geometry is measured, not assumed. The caption under each
            // swatch ("默认" / "1".."12") previously got a fixed 52x16 box while
            // the font needs ~31px of height, so the captions were cut in half -
            // the visible "文字被遮挡" on the palette card.
            const int SwatchW = 52, SwatchH = 52, Gap = 8;
            int labelH = TextRenderer.MeasureText("默认", _paletteLabelFont).Height + 4;
            int step = SwatchW + Gap;

            int x = 0;
            for (int i = 0; i < _draft.Palette.Count; i++)
            {
                int idx = i;
                Color c;
                if (!Settings.TryParseColor(_draft.Palette[i], out c)) c = Color.Gray;

                Panel sw = new Panel
                {
                    Bounds = new Rectangle(x, 0, SwatchW, SwatchH),
                    BackColor = Color.Transparent,
                    Cursor = Cursors.Hand
                };
                bool isDefault = idx == 0;
                sw.Paint += (s, e) =>
                {
                    Graphics g = e.Graphics;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (SolidBrush bg = new SolidBrush(Theme.Card))
                        g.FillRectangle(bg, sw.ClientRectangle);
                    RectangleF r = new RectangleF(1.5f, 1.5f,
                                                  sw.Width - 3f, sw.Height - 3f);
                    Theme.FillRounded(g, r, 12f, c);
                    Theme.StrokeRounded(g, r, 12f,
                        Color.FromArgb(40, 16, 24, 40), 1f);
                    if (isDefault)
                    {
                        RectangleF ring = new RectangleF(0.5f, 0.5f,
                            sw.Width - 1f, sw.Height - 1f);
                        Theme.StrokeRounded(g, ring, 13f, Theme.Accent, 2f);
                    }
                };
                sw.Click += (s, e) =>
                {
                    using (ColorDialog cd = new ColorDialog())
                    {
                        cd.Color = c;
                        cd.FullOpen = true;
                        if (cd.ShowDialog(this) == DialogResult.OK)
                        {
                            _draft.Palette[idx] = Settings.ToHex(cd.Color);
                            MarkDirty();
                            RebuildPalette();
                        }
                    }
                };
                _paletteHost.Controls.Add(sw);

                string cap = (i == 0 ? "默认" : (i + 1).ToString(CultureInfo.InvariantCulture));
                Label n = new Label
                {
                    Text = cap,
                    Font = _paletteLabelFont,
                    ForeColor = TextSub,
                    AutoSize = false,
                    // Widen to the caption's real width so a two-character label
                    // is never squeezed, and give it the full line height.
                    Bounds = new Rectangle(x, SwatchH + 4,
                                           Math.Max(SwatchW, TextRenderer.MeasureText(cap, _paletteLabelFont).Width + 6),
                                           labelH),
                    TextAlign = ContentAlignment.MiddleCenter,
                    BackColor = Color.Transparent
                };
                _paletteHost.Controls.Add(n);
                x += step;
            }
        }

        /// <summary>Font shared by the palette captions (also used to measure them).</summary>
        readonly Font _paletteLabelFont = new Font("Microsoft YaHei UI", 8f);

        void UpdateWidthPreview()
        {
            int w = (int)_numWidth.Value;
            _widthPreview.Invalidate();
            if (_widthPreview.Tag == null || (int)_widthPreview.Tag != w)
            {
                _widthPreview.Tag = w;
                _widthPreview.Paint -= PreviewPaint;
                _widthPreview.Paint += PreviewPaint;
            }
            _widthPreview.Invalidate();
        }

        void PreviewPaint(object sender, PaintEventArgs e)
        {
            int w = _widthPreview.Tag is int ? (int)_widthPreview.Tag : 3;
            int cy = _widthPreview.Height / 2;
            Color c;
            if (!Settings.TryParseColor(_draft.Palette[0], out c)) c = Color.Red;
            using (Pen p = new Pen(c, Math.Max(1, w)))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawLine(p, 6, cy, _widthPreview.Width - 10, cy);
            }
            using (SolidBrush b = new SolidBrush(TextSub))
            using (Font f = new Font("Microsoft YaHei UI", 7.5f))
                e.Graphics.DrawString(w + " px", f, b, 6, 2);
        }

        // =====================================================================
        //  Load / save
        // =====================================================================

        void LoadDraftIntoControls()
        {
            // Setting Text fires TextChanged, which would mark the last box as
            // "touched by the user" and hand it priority in a clash. Suppress
            // that while the dialog is being populated, then refresh once.
            _loading = true;
            try
            {
            _hkToggle.Text = _draft.ToggleKey;
            _hkLive.Text = _draft.LiveZoomKey;
            _hkShot.Text = _draft.ScreenshotKey;
            _hkCopyShot.Text = _draft.CopyShotKey;
            _hkWindowShot.Text = _draft.WindowShotKey;
            _hkPicker.Text = _draft.ColorPickerKey;
            _hkOcr.Text = _draft.OcrKey;
            _hkGif.Text = _draft.GifKey;
            _hkZoomIn.Text = _draft.ZoomInKey;
            _hkZoomOut.Text = _draft.ZoomOutKey;

            _hkPen.Text = _draft.PenKey;
            _hkLine.Text = _draft.LineKey;
            _hkRect.Text = _draft.RectKey;
            _hkEllipse.Text = _draft.EllipseKey;
            _hkArrow.Text = _draft.ArrowKey;
            _hkTriangle.Text = _draft.TriangleKey;
            _hkDiamond.Text = _draft.DiamondKey;
            _hkEraser.Text = _draft.EraserKey;
            _hkText.Text = _draft.TextKey;
            _hkMosaic.Text = _draft.MosaicKey;
            _hkSpotlight.Text = _draft.SpotlightKey;
            _hkHighlighter.Text = _draft.HighlighterKey;
            _hkStep.Text = _draft.StepKey;

            _hkClear.Text = _draft.ClearKey;
            _hkFollow.Text = _draft.FollowKey;
            _hkUndo.Text = _draft.UndoKey;
            _hkRedo.Text = _draft.RedoKey;
            _hkSave.Text = _draft.SaveKey;
            _hkCopy.Text = _draft.CopyKey;

            _numWidth.Value = Clamp(_draft.PenWidth, _numWidth);
            _numMin.Value = Clamp(_draft.MinPenWidth, _numMin);
            _numMax.Value = Clamp(_draft.MaxPenWidth, _numMax);
            _widthTrack.Value = Math.Max(_widthTrack.Minimum,
                                Math.Min(_widthTrack.Maximum, _draft.PenWidth));
            UpdateWidthPreview();
            RebuildPalette();

            _numTextSize.Value = Clamp((decimal)_draft.TextSize, _numTextSize);
            _numMosaic.Value = Clamp((decimal)_draft.MosaicBlock, _numMosaic);
            _numBrushSize.Value = Clamp(_draft.BrushCursorSize, _numBrushSize);

            _chkSmooth.Checked = _draft.SmoothLines;
            _chkBrushCursor.Checked = _draft.ShowBrushCursor;
            _chkModCtrl.Checked = _draft.ModCtrlRectangle;
            _chkModTab.Checked = _draft.ModTabEllipse;
            _chkModShift.Checked = _draft.ModShiftLine;
            _chkModCtrlShift.Checked = _draft.ModCtrlShiftArrow;

            // Tier-1 controls.
            _numHighlightAlpha.Value = Clamp(_draft.HighlighterAlpha, _numHighlightAlpha);
            _cmbArrowStyle.SelectedIndex = Math.Max(0, Math.Min(2, _draft.ArrowStyleIndex));
            _numStepBadge.Value = Clamp((decimal)_draft.StepBadgeSize, _numStepBadge);
            _chkStepPersistent.Checked = _draft.StepNumberPersistent;

            _chkBeautify.Checked = _draft.BeautifyEnabled;
            _numBeautifyPad.Value = Clamp(_draft.BeautifyPadding, _numBeautifyPad);
            _numBeautifyRadius.Value = Clamp(_draft.BeautifyRadius, _numBeautifyRadius);
            _chkBeautifyShadow.Checked = _draft.BeautifyShadow;
            _btnBeautifyColor1.Text = _draft.BeautifyColor1;
            _btnBeautifyColor2.Text = _draft.BeautifyColor2;

            _numPickerLoupe.Value = Clamp(_draft.PickerLoupeSize, _numPickerLoupe);
            _numPickerZoom.Value = Clamp(_draft.PickerZoom, _numPickerZoom);

            _chkOcrCopy.Checked = _draft.OcrCopyToClipboard;
            _chkOcrLines.Checked = _draft.OcrKeepLineBreaks;
            _numOcrUpscale.Value = Clamp(_draft.OcrUpscaleSmall, _numOcrUpscale);
            SelectOcrLanguage(_draft.OcrLanguage);

            _numGifFps.Value = Clamp(_draft.GifFps, _numGifFps);
            _numGifMax.Value = Clamp(_draft.GifMaxSeconds, _numGifMax);
            _numGifCountdown.Value = Clamp(_draft.GifCountdownSeconds, _numGifCountdown);
            _chkGifBorder.Checked = _draft.GifShowBorder;
            _chkGifLoop.Checked = _draft.GifLoop;
            _chkGifSkip.Checked = _draft.GifSkipIdenticalFrames;

            // ---- 浮标 -------------------------------------------------------
            _hkSpot.Text = _draft.CursorSpotKey;
            _chkSpot.Checked = _draft.CursorSpotEnabled;
            _numSpotRadius.Value = Clamp(_draft.CursorSpotRadius, _numSpotRadius);
            _spotRadiusTrack.Value = Math.Max(_spotRadiusTrack.Minimum,
                Math.Min(_spotRadiusTrack.Maximum, _draft.CursorSpotRadius));
            _numSpotRing.Value = Clamp(_draft.CursorSpotRingWidth, _numSpotRing);
            _numSpotSmooth.Value = Clamp(_draft.CursorSpotSmoothing, _numSpotSmooth);
            _numSpotFillAlpha.Value = Clamp(_draft.CursorSpotFillAlpha, _numSpotFillAlpha);
            _numSpotRingAlpha.Value = Clamp(_draft.CursorSpotRingAlpha, _numSpotRingAlpha);
            _btnSpotFill.Text = _draft.CursorSpotFillColor;
            _btnSpotRing.Text = _draft.CursorSpotRingColor;
            _chkRipple.Checked = _draft.CursorRippleEnabled;
            _numRippleSize.Value = Clamp(_draft.CursorRippleSize, _numRippleSize);
            _btnRippleLeft.Text = _draft.CursorRippleLeftColor;
            _btnRippleRight.Text = _draft.CursorRippleRightColor;
            _btnRippleMiddle.Text = _draft.CursorRippleMiddleColor;

            _chkMagnifier.Checked = _draft.MagnifierDuringLiveZoom;
            _numStep.Value = Clamp(_draft.ZoomStepPercent, _numStep);
            _numMinZoom.Value = Clamp((decimal)_draft.MinZoom, _numMinZoom);
            _numMaxZoom.Value = Clamp((decimal)_draft.MaxZoom, _numMaxZoom);

            _chkRegionDim.Checked = _draft.RegionDimOutside;
            _chkRegionSize.Checked = _draft.RegionShowSize;

            _chkStartup.Checked = AutoStart.IsEnabled() || _draft.RunAtStartup;
            _chkTray.Checked = _draft.ShowTrayIcon;
            _chkMinimized.Checked = _draft.StartMinimized;

            _chkSideButtons.Checked = _draft.MouseSideButtonsEnabled;
            _chkSideSwapped.Checked = _draft.MouseSideButtonsSwapped;
            UpdateSideMappingLabel();

            _chkScrollFollow.Checked = _draft.ScrollFollowEnabled;
            _chkWheelScroll.Checked = _draft.WheelScrollsDocument;
            _chkClickThrough.Checked = _draft.ScrollFollowClickThrough;

            _chkAutoSave.Checked = _draft.SaveScreenshotsToDefaultFolder;
            _txtFolder.Text = _draft.ScreenshotFolder;
            _cmbFormat.SelectedItem = _draft.ScreenshotFormat;
            if (_cmbFormat.SelectedIndex < 0) _cmbFormat.SelectedIndex = 0;
            _chkSound.Checked = _draft.PlaySoundOnScreenshot;
            }
            finally
            {
                _loading = false;
            }

            // Every box now holds its real value, so the clash readouts and the
            // status line can be computed once for the whole page set.
            RefreshReadouts();
        }

        static decimal Clamp(int v, NumericUpDown n)
        {
            return Math.Max(n.Minimum, Math.Min(n.Maximum, v));
        }

        static decimal Clamp(decimal v, NumericUpDown n)
        {
            return Math.Max(n.Minimum, Math.Min(n.Maximum, v));
        }

        void ResetDefaults()
        {
            if (Prompt("确定要把所有设置恢复为默认值吗？", "恢复默认",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _dirty = true;
            _draft = new Settings();
            LoadDraftIntoControls();
            Info("已恢复默认，点击「保存设置」后生效。");
        }

        /// <summary>
        /// Keys that are safe to use as a global hotkey without any modifier.
        /// A bare letter would swallow that letter while typing everywhere in
        /// Windows, but F1-F24, Pause, ScrollLock and PrintScreen are not typing
        /// keys at all, so refusing them was simply wrong.
        /// </summary>
        static bool ModifierlessAllowed(Keys key)
        {
            if (key >= Keys.F1 && key <= Keys.F24) return true;
            if (key == Keys.Pause || key == Keys.Scroll || key == Keys.PrintScreen) return true;
            if (key == Keys.Insert || key == Keys.Delete) return true;
            if (key == Keys.Home || key == Keys.End ||
                key == Keys.PageUp || key == Keys.PageDown) return true;
            return false;
        }

        /// <summary>
        /// Keys that cannot be captured or registered as a global hotkey.
        /// </summary>
        static bool ReservedKey(Keys key)
        {
            return key == Keys.None ||
                   key == Keys.ShiftKey || key == Keys.LShiftKey || key == Keys.RShiftKey ||
                   key == Keys.ControlKey || key == Keys.LControlKey || key == Keys.RControlKey ||
                   key == Keys.Menu || key == Keys.LMenu || key == Keys.RMenu ||
                   key == Keys.LWin || key == Keys.RWin;
        }

        void OnSave()
        {
            // Every problem is collected and reported at once. The previous
            // version bailed out on the first issue, so the user could fix one
            // field, hit save, and be told about the next one - with nothing
            // ever being written.
            var problems = new List<string>();

            var seenGlobal = new Dictionary<string, string>();
            var seenLocal = new Dictionary<string, string>();

            // Walk exactly the rows the dialog built, so a newly added row can
            // never be forgotten here (the old hard-coded list had to be kept in
            // sync by hand).
            foreach (KeyBinding p in _bindings)
            {
                string txt = (p.Box.Text ?? "").Trim();

                // Single-key tool bindings may be left empty (feature disabled).
                if (txt.Length == 0)
                {
                    if (p.Global) problems.Add("「" + p.Name + "」的快捷键不能为空。");
                    continue;
                }

                HotKey hk = HotKey.Parse(txt);
                if (hk.IsEmpty || hk.Key == Keys.None || ReservedKey(hk.Key))
                {
                    problems.Add("「" + p.Name + "」无法识别：" + txt);
                    continue;
                }

                // Bare letters/digits only matter for *global* hotkeys, where
                // they would steal that key from every other program.
                if (p.Global && hk.Modifiers() == 0 && !ModifierlessAllowed(hk.Key))
                {
                    problems.Add("「" + p.Name + "」用的是单键 " + hk.Key +
                                 "，作为全局快捷键会抢走打字输入；\n" +
                                 "  请加上 Ctrl / Alt / Shift，或改用 F1~F24 等功能键。");
                    continue;
                }

                // A global hotkey must not collide with the tool keys, which are
                // only active while the overlay is up - otherwise the same key
                // would be ambiguous depending on state.
                string norm = hk.ToString();
                Dictionary<string, string> seen = p.Global ? seenGlobal : seenLocal;
                if (seen.ContainsKey(norm))
                {
                    problems.Add("快捷键冲突：「" + p.Name + "」与「" + seen[norm] + "」都是 " + norm + "。");
                    continue;
                }
                seen[norm] = p.Name;

                // Cross-check the two groups so a global hotkey and a tool key
                // are never the same combination.
                Dictionary<string, string> other = p.Global ? seenLocal : seenGlobal;
                if (other.ContainsKey(norm))
                {
                    problems.Add("快捷键冲突：「" + p.Name + "」与「" + other[norm] + "」都是 " + norm + "。");
                    continue;
                }
            }

            // Buttons that change meaning with modifiers are only usable when the
            // matching override is enabled; warn rather than silently ignore.
            if (!_chkModCtrlShift.Checked && _chkModCtrl.Checked && _chkModShift.Checked)
                problems.Add("提示：Ctrl 与 Shift 同时按下时，会优先按「矩形」或「直线」处理；\n" +
                             "  建议同时开启「按住 Ctrl+Shift 画箭头」以免歧义。");

            if (problems.Count > 0)
            {
                // Duplicate bindings are a *choice*, not an error: the runtime
                // resolves them deterministically (the first match wins), so the
                // user may legitimately keep two rows on one key. Blocking the
                // whole save for that threw away every other edit and left the
                // dialog looking as if nothing could be saved at all. Genuinely
                // broken entries (unparseable, or a bare letter as a global key)
                // still stop the save.
                var errors = new List<string>();
                var clashes = new List<string>();
                foreach (string s in problems)
                {
                    if (s.StartsWith("提示：")) continue;
                    if (s.StartsWith("快捷键冲突：")) clashes.Add(s);
                    else errors.Add(s);
                }

                if (errors.Count > 0)
                {
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("以下快捷键设置有问题，尚未保存：");
                    sb.AppendLine();
                    foreach (string s in errors) sb.AppendLine("  · " + s);
                    Warn(sb.ToString());
                    return;
                }

                if (clashes.Count > 0)
                {
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("有 " + clashes.Count + " 组快捷键重复：");
                    sb.AppendLine();
                    foreach (string s in clashes)
                        sb.AppendLine("  · " + s.Substring("快捷键冲突：".Length));
                    sb.AppendLine();
                    sb.AppendLine("重复的键在绘制时只会触发其中一项（列表靠前的那一项）。");
                    sb.AppendLine("仍然要保存这些设置吗？");
                    if (Prompt(sb.ToString(), "快捷键重复",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                        return;
                }
            }

            // ---- commit ----
            _draft.ToggleKey = _hkToggle.Text.Trim();
            _draft.LiveZoomKey = _hkLive.Text.Trim();
            _draft.ScreenshotKey = _hkShot.Text.Trim();
            _draft.CopyShotKey = _hkCopyShot.Text.Trim();
            _draft.WindowShotKey = _hkWindowShot.Text.Trim();
            _draft.ColorPickerKey = _hkPicker.Text.Trim();
            _draft.OcrKey = _hkOcr.Text.Trim();
            _draft.GifKey = _hkGif.Text.Trim();
            _draft.CursorSpotKey = _hkSpot.Text.Trim();
            _draft.ZoomInKey = _hkZoomIn.Text.Trim();
            _draft.ZoomOutKey = _hkZoomOut.Text.Trim();

            _draft.PenKey = _hkPen.Text.Trim();
            _draft.LineKey = _hkLine.Text.Trim();
            _draft.RectKey = _hkRect.Text.Trim();
            _draft.EllipseKey = _hkEllipse.Text.Trim();
            _draft.ArrowKey = _hkArrow.Text.Trim();
            _draft.TriangleKey = _hkTriangle.Text.Trim();
            _draft.DiamondKey = _hkDiamond.Text.Trim();
            _draft.EraserKey = _hkEraser.Text.Trim();
            _draft.TextKey = _hkText.Text.Trim();
            _draft.MosaicKey = _hkMosaic.Text.Trim();
            _draft.SpotlightKey = _hkSpotlight.Text.Trim();
            _draft.HighlighterKey = _hkHighlighter.Text.Trim();
            _draft.StepKey = _hkStep.Text.Trim();

            _draft.ClearKey = _hkClear.Text.Trim();
            _draft.FollowKey = _hkFollow.Text.Trim();
            _draft.UndoKey = _hkUndo.Text.Trim();
            _draft.RedoKey = _hkRedo.Text.Trim();
            _draft.SaveKey = _hkSave.Text.Trim();
            _draft.CopyKey = _hkCopy.Text.Trim();

            _draft.PenWidth = (int)_numWidth.Value;
            _draft.MinPenWidth = (int)_numMin.Value;
            _draft.MaxPenWidth = (int)_numMax.Value;
            _draft.SmoothLines = _chkSmooth.Checked;
            _draft.MagnifierDuringLiveZoom = _chkMagnifier.Checked;
            _draft.ZoomStepPercent = (int)_numStep.Value;
            _draft.MinZoom = (float)_numMinZoom.Value;
            _draft.MaxZoom = (float)_numMaxZoom.Value;

            _draft.TextSize = (float)_numTextSize.Value;
            _draft.MosaicBlock = (float)_numMosaic.Value;
            _draft.BrushCursorSize = (int)_numBrushSize.Value;
            _draft.ShowBrushCursor = _chkBrushCursor.Checked;
            _draft.ModCtrlRectangle = _chkModCtrl.Checked;
            _draft.ModTabEllipse = _chkModTab.Checked;
            _draft.ModShiftLine = _chkModShift.Checked;
            _draft.ModCtrlShiftArrow = _chkModCtrlShift.Checked;

            // Tier-1 controls.
            _draft.HighlighterAlpha = (int)_numHighlightAlpha.Value;
            _draft.ArrowStyleIndex = Math.Max(0, _cmbArrowStyle.SelectedIndex);
            _draft.StepBadgeSize = (float)_numStepBadge.Value;
            _draft.StepNumberPersistent = _chkStepPersistent.Checked;

            _draft.BeautifyEnabled = _chkBeautify.Checked;
            _draft.BeautifyPadding = (int)_numBeautifyPad.Value;
            _draft.BeautifyRadius = (int)_numBeautifyRadius.Value;
            _draft.BeautifyShadow = _chkBeautifyShadow.Checked;
            _draft.BeautifyColor1 = _btnBeautifyColor1.Text.Trim();
            _draft.BeautifyColor2 = _btnBeautifyColor2.Text.Trim();

            _draft.PickerLoupeSize = (int)_numPickerLoupe.Value;
            _draft.PickerZoom = (int)_numPickerZoom.Value;

            _draft.OcrCopyToClipboard = _chkOcrCopy.Checked;
            _draft.OcrKeepLineBreaks = _chkOcrLines.Checked;
            _draft.OcrUpscaleSmall = (int)_numOcrUpscale.Value;
            _draft.OcrLanguage = SelectedOcrLanguage();

            _draft.GifFps = (int)_numGifFps.Value;
            _draft.GifMaxSeconds = (int)_numGifMax.Value;
            _draft.GifCountdownSeconds = (int)_numGifCountdown.Value;
            _draft.GifShowBorder = _chkGifBorder.Checked;
            _draft.GifLoop = _chkGifLoop.Checked;
            _draft.GifSkipIdenticalFrames = _chkGifSkip.Checked;

            CollectSpotDraft();

            _draft.MouseSideButtonsEnabled = _chkSideButtons.Checked;
            _draft.MouseSideButtonsSwapped = _chkSideSwapped.Checked;

            _draft.RegionDimOutside = _chkRegionDim.Checked;
            _draft.RegionShowSize = _chkRegionSize.Checked;

            _draft.ScrollFollowEnabled = _chkScrollFollow.Checked;
            _draft.WheelScrollsDocument = _chkWheelScroll.Checked;
            _draft.ScrollFollowClickThrough = _chkClickThrough.Checked;

            _draft.ShowTrayIcon = _chkTray.Checked;
            _draft.StartMinimized = _chkMinimized.Checked;
            _draft.RunAtStartup = _chkStartup.Checked;

            _draft.SaveScreenshotsToDefaultFolder = _chkAutoSave.Checked;
            _draft.ScreenshotFolder = _txtFolder.Text.Trim();
            _draft.ScreenshotFormat = _cmbFormat.SelectedItem as string ?? "png";
            _draft.PlaySoundOnScreenshot = _chkSound.Checked;

            _draft.Clamp();

            if (_draft.SaveScreenshotsToDefaultFolder &&
                !string.IsNullOrEmpty(_draft.ScreenshotFolder) &&
                !Directory.Exists(_draft.ScreenshotFolder))
            {
                try { Directory.CreateDirectory(_draft.ScreenshotFolder); }
                catch
                {
                    Warn("无法创建截图目录：\n" + _draft.ScreenshotFolder);
                    return;
                }
            }

            // Autostart is a real system change, so report failure honestly.
            if (_draft.RunAtStartup && !AutoStart.Apply(true))
            {
                Warn("无法写入开机自启项（可能是注册表权限问题）。\n其它设置仍会保存。");
            }
            else if (!_draft.RunAtStartup && AutoStart.IsEnabled())
            {
                AutoStart.Apply(false);
            }

            Result = _draft;
            _dirty = false;
            DialogResult = DialogResult.OK;
            Close();
        }

        void Info(string m) { _status.Text = m; _status.ForeColor = Theme.Success; }
        void Warn(string m)
        {
            Prompt(m, "ScreenPen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        public void SetStatus(string m, bool good)
        {
            _status.Text = m;
            _status.ForeColor = good ? Theme.Success : Theme.Warning;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            BringToFront();
            Activate();
        }

        /// <summary>
        /// Releases the one Font this dialog owns directly.
        ///
        /// _paletteLabelFont is a field, not a local, so nothing else disposes
        /// it; without this override every open/close of the settings panel
        /// leaked one GDI font handle (the child controls dispose their own
        /// fonts through their parent, this one is not on any control's Font
        /// property once RebuildPalette has re-run).
        /// </summary>
        protected override void Dispose(bool disposing)
        {
            if (disposing && _paletteLabelFont != null) _paletteLabelFont.Dispose();
            base.Dispose(disposing);
        }
    }
}




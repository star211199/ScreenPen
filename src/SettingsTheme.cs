using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ScreenPen
{
    /// <summary>
    /// Shared visual language for the settings window and the tray menu.
    ///
    /// Before v1.2.0 every colour lived either as a private constant inside
    /// SettingsForm or as a one-off Color.FromArgb at the call site (the
    /// status green existed in two different shades, the warning orange in
    /// three). One palette here is what lets the tray menu, the settings
    /// cards and the custom controls below actually match each other.
    ///
    /// Compiled with the .NET Framework csc (C# 5): no interpolation, no
    /// null-conditional operators, no expression-bodied members.
    /// </summary>
    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(255, 20, 22, 28);
        public static readonly Color Card = Color.FromArgb(255, 30, 33, 41);
        public static readonly Color CardAlt = Color.FromArgb(255, 38, 43, 54);
        public static readonly Color CardHover = Color.FromArgb(255, 46, 52, 64);
        public static readonly Color Border = Color.FromArgb(255, 52, 59, 74);
        public static readonly Color TextMain = Color.FromArgb(255, 242, 244, 248);
        public static readonly Color TextSub = Color.FromArgb(255, 154, 163, 181);
        public static readonly Color TextFaint = Color.FromArgb(255, 112, 121, 140);
        public static readonly Color Accent = Color.FromArgb(255, 240, 165, 0);
        public static readonly Color AccentHover = Color.FromArgb(255, 255, 184, 33);
        public static readonly Color AccentPressed = Color.FromArgb(255, 214, 145, 0);
        public static readonly Color AccentSoft = Color.FromArgb(255, 48, 40, 22);
        public static readonly Color OnAccent = Color.FromArgb(255, 32, 26, 10);
        public static readonly Color Success = Color.FromArgb(255, 94, 201, 138);
        public static readonly Color Warning = Color.FromArgb(255, 240, 160, 90);
        public static readonly Color Danger = Color.FromArgb(255, 240, 106, 106);
        public static readonly Color InputBg = Color.FromArgb(255, 24, 27, 34);
        public static readonly Color InputFocusBg = Color.FromArgb(255, 34, 39, 50);

        public const string UiFontName = "Microsoft YaHei UI";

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
    }

    /// <summary>
    /// A colour-setting button that actually shows its colour: a swatch on
    /// the left, the #RRGGBB text on the right.
    ///
    /// The Text property remains the data model, exactly as the plain Buttons
    /// it replaces behaved, so Load / OnSave / CollectSpotDraft keep reading
    /// and writing Text and need no changes. The swatch is painted from
    /// whatever Text currently holds, so programmatic changes (取色器,
    /// 恢复默认) repaint correctly with no extra plumbing.
    /// </summary>
    sealed class ColorSwatchButton : Button
    {
        public ColorSwatchButton()
        {
            FlatStyle = FlatStyle.Flat;
            BackColor = Theme.CardAlt;
            ForeColor = Theme.TextMain;
            Font = Theme.Ui(9f);
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
            TextAlign = ContentAlignment.MiddleLeft;
            Padding = new Padding(30, 0, 0, 0);
            FlatAppearance.BorderColor = Theme.Border;
            FlatAppearance.MouseOverBackColor = Theme.CardHover;
            FlatAppearance.MouseDownBackColor = Theme.Border;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Color c;
            if (!Settings.TryParseColor(Text, out c)) c = Color.Gray;
            if (!Enabled) c = Color.FromArgb(255, 90, 96, 108);

            int size = Math.Max(10, Height - 14);
            Rectangle swatch = new Rectangle(8, (Height - size) / 2, size, size);
            Graphics g = e.Graphics;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath gp = OverlayForm.RoundRect(
                       new RectangleF(swatch.X, swatch.Y, swatch.Width, swatch.Height), 4))
            {
                using (SolidBrush fill = new SolidBrush(c))
                    g.FillPath(fill, gp);
                using (Pen pen = new Pen(Theme.Border))
                    g.DrawPath(pen, gp);
            }
            g.SmoothingMode = old;
        }
    }

    /// <summary>
    /// ComboBox whose drop-down list matches the dark theme. The closed box
    /// already honoured BackColor/ForeColor; the list did not, so opening one
    /// flashed a system-white rectangle in the middle of a dark card.
    /// Items, order and SelectedIndex semantics are untouched.
    /// </summary>
    sealed class DarkComboBox : ComboBox
    {
        public DarkComboBox()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            BackColor = Theme.InputBg;
            ForeColor = Theme.TextMain;
            Font = Theme.Ui(9f);
            Cursor = Cursors.Hand;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            Color bg = selected ? Theme.AccentSoft : Theme.CardAlt;
            Color fg = Enabled ? Theme.TextMain : Theme.TextFaint;
            using (SolidBrush brush = new SolidBrush(bg))
                e.Graphics.FillRectangle(brush, e.Bounds);
            string text = Convert.ToString(Items[e.Index]);
            TextRenderer.DrawText(e.Graphics, text, Font,
                new Rectangle(e.Bounds.X + 6, e.Bounds.Y,
                              e.Bounds.Width - 12, e.Bounds.Height),
                fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left |
                    TextFormatFlags.EndEllipsis);
            if (selected)
            {
                using (SolidBrush bar = new SolidBrush(Theme.Accent))
                    e.Graphics.FillRectangle(bar, e.Bounds.X, e.Bounds.Y + 3, 3,
                                             e.Bounds.Height - 6);
            }
        }
    }

    /// <summary>
    /// Dark renderer for the tray context menu, so right-clicking the tray
    /// icon no longer opens a system-white menu that belongs to a different
    /// application than the settings window it leads to.
    /// </summary>
    sealed class TrayMenuRenderer : ToolStripProfessionalRenderer
    {
        public TrayMenuRenderer() : base(new TrayColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.TextMain : Theme.TextFaint;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Rectangle r = new Rectangle(Point.Empty, e.Item.Size);
            Color bg = e.Item.Selected && e.Item.Enabled
                ? Theme.AccentSoft : Theme.Card;
            using (SolidBrush brush = new SolidBrush(bg))
                e.Graphics.FillRectangle(brush, r);
            if (e.Item.Selected && e.Item.Enabled)
            {
                using (SolidBrush bar = new SolidBrush(Theme.Accent))
                    e.Graphics.FillRectangle(bar, 0, 4, 3, r.Height - 8);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (Pen pen = new Pen(Theme.Border))
            {
                int y = e.Item.Height / 2;
                e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
            }
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            // A filled accent square with a dark tick, legible at menu size
            // where the system check glyph disappears into the dark ground.
            Rectangle r = e.ImageRectangle;
            using (SolidBrush fill = new SolidBrush(Theme.Accent))
                e.Graphics.FillRectangle(fill, r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4);
            using (Pen tick = new Pen(Theme.OnAccent, 2f))
            {
                e.Graphics.DrawLines(tick, new Point[]
                {
                    new Point(r.X + 4, r.Y + r.Height / 2),
                    new Point(r.X + r.Width / 2 - 1, r.Bottom - 5),
                    new Point(r.Right - 4, r.Y + 4)
                });
            }
        }

        sealed class TrayColorTable : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
            public override Color MenuBorder { get { return Theme.Border; } }
            public override Color MenuItemBorder { get { return Theme.Border; } }
            public override Color MenuItemSelected { get { return Theme.AccentSoft; } }
            public override Color MenuItemSelectedGradientBegin { get { return Theme.AccentSoft; } }
            public override Color MenuItemSelectedGradientEnd { get { return Theme.AccentSoft; } }
            public override Color MenuItemPressedGradientBegin { get { return Theme.CardAlt; } }
            public override Color MenuItemPressedGradientEnd { get { return Theme.CardAlt; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
            public override Color SeparatorDark { get { return Theme.Border; } }
            public override Color SeparatorLight { get { return Theme.Border; } }
            public override Color CheckBackground { get { return Theme.Accent; } }
            public override Color CheckSelectedBackground { get { return Theme.Accent; } }
            public override Color CheckPressedBackground { get { return Theme.Accent; } }
        }
    }
}

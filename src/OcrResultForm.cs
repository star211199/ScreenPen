using System;
using System.Drawing;
using System.Windows.Forms;

namespace ScreenPen
{
    /// <summary>
    /// Shows recognised text in a selectable, read-only box.
    ///
    /// A plain modal window rather than a balloon: the point of OCR is to get the
    /// text out, so the user needs to be able to select part of it, copy it again,
    /// and read it at their own pace.
    /// </summary>
    sealed class OcrResultForm : Form
    {
        readonly TextBox _box;

        OcrResultForm(string text, string languageTag, bool copied)
        {
            Text = "识别结果 - ScreenPen";
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = false;
            ShowInTaskbar = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            Font = Theme.Ui(9.5f);
            BackColor = Theme.Bg;
            ForeColor = Theme.TextMain;
            Icon = IconLibrary.App;
            ClientSize = new Size(560, 380);
            MinimumSize = new Size(360, 240);

            Label hint = new Label();
            hint.AutoSize = false;
            hint.Dock = DockStyle.Top;
            hint.Height = 34;
            hint.Padding = new Padding(10, 8, 10, 0);
            hint.ForeColor = Theme.TextSub;
            hint.Text = copied
                ? "已复制到剪贴板。" + LanguageSuffix(languageTag) + "  修改后按 Ctrl+C 可再次复制。"
                : "按 Ctrl+C 复制全部文字。" + LanguageSuffix(languageTag);
            Controls.Add(hint);

            _box = new TextBox();
            _box.Multiline = true;
            _box.ReadOnly = true;
            _box.ScrollBars = ScrollBars.Both;
            _box.WordWrap = false;
            _box.Dock = DockStyle.Fill;
            _box.BorderStyle = BorderStyle.FixedSingle;
            _box.BackColor = Theme.Card;
            _box.ForeColor = Theme.TextMain;
            _box.Font = Theme.Ui(10.5f);
            _box.Text = text;

            // The text area sits inside a padded panel so the borderless box does
            // not touch the window edge.
            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.Padding = new Padding(10, 0, 10, 8);
            body.Controls.Add(_box);
            Controls.Add(body);
            body.BringToFront();

            Panel footer = new Panel();
            footer.Dock = DockStyle.Bottom;
            footer.Height = 52;
            footer.BackColor = Theme.Card;
            footer.Padding = new Padding(10, 8, 10, 8);

            ModernButton copy = new ModernButton { Primary = true };
            copy.Text = "复制并关闭";
            copy.Width = 104;
            copy.Height = 34;
            copy.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            copy.Location = new Point(footer.Width - 114, 6);
            copy.Click += delegate
            {
                try
                {
                    Clipboard.SetText(_box.Text);
                    DialogResult = DialogResult.OK;
                    Close();
                }
                catch (Exception)
                {
                    // Stay open: closing here silently lost the text the
                    // user came to copy.
                    hint.Text = "复制失败：剪贴板被其它程序占用，请稍后重试。";
                }
            };

            ModernButton close = new ModernButton();
            close.Text = "关闭";
            close.Width = 84;
            close.Height = 34;
            close.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            close.Location = new Point(footer.Width - 206, 6);
            close.Click += delegate { Close(); };

            footer.Controls.Add(copy);
            footer.Controls.Add(close);
            footer.Resize += delegate
            {
                copy.Left = footer.ClientSize.Width - 114;
                close.Left = footer.ClientSize.Width - 206;
            };
            Controls.Add(footer);
            footer.BringToFront();

            CancelButton = close;
        }

        static string LanguageSuffix(string tag)
        {
            return string.IsNullOrEmpty(tag) ? "" : "  识别语言：" + tag;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; }
        }

        /// <summary>
        /// Shows the result. Kept as a single entry point so the caller does not
        /// own the form's lifetime and cannot leak it.
        /// </summary>
        public static void ShowResult(string text, string languageTag, bool copied)
        {
            using (OcrResultForm f = new OcrResultForm(text, languageTag, copied))
                f.ShowDialog();
        }

        /// <summary>Test seam: the text currently displayed.</summary>
        internal string TextForTest { get { return _box.Text; } }

        /// <summary>Test seam: build without showing, so probes can inspect it.</summary>
        internal static OcrResultForm CreateForTest(string text, string languageTag, bool copied)
        {
            return new OcrResultForm(text, languageTag, copied);
        }
    }
}

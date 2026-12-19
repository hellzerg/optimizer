using System;
using System.Drawing;
using System.Windows.Forms;

namespace Optimizer {
    public sealed partial class UpdateForm : Form {
        readonly bool _newUpdate;
        readonly Font _changelogFont;

        public UpdateForm(string message, bool newUpdate, string changelog, string latestVersion)
        {
            InitializeComponent();

            _newUpdate = newUpdate;
            _changelogFont = new Font("Consolas", 11.5f, FontStyle.Regular, GraphicsUnit.Point);
            txtInfo.Font = _changelogFont;

            Text = "Optimizer";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;
            SizeGripStyle = SizeGripStyle.Hide;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            Font = Typography.Get(9f, Typography.Weight.Regular);

            SetMessage(message);
            lblEyebrow.Text = GetTranslation("linkUpdate", "Update available");
            lblEyebrow.Visible = newUpdate;

            if (newUpdate)
            {
                ClientSize = new Size(Draw.SI(760), Draw.SI(650));
                FormBorderStyle = FormBorderStyle.Sizable;
                MaximizeBox = true;
                SizeGripStyle = SizeGripStyle.Show;
                MinimumSize = new Size(Draw.SI(680), Draw.SI(590));

                lblCurrentCaption.Text = GetVersionCaption("currentVersionM", "Current version: {CURRENT}", "{CURRENT}");
                lblLatestCaption.Text = GetVersionCaption("latestVersionM", "Latest version: {LATEST}", "{LATEST}");
                lblCurrentVersion.Text = Program.GetCurrentVersionTostring();
                lblLatestVersion.Text = latestVersion ?? string.Empty;
                lblChanges.Text = GetTranslation("btnChangelog", "View changes");
                txtInfo.Text = changelog ?? string.Empty;

                btnOK.Text = GetTranslation("btnYes", "Yes");
                btnNo.Text = GetTranslation("btnNo", "No");
                btnOK.DialogResult = DialogResult.Yes;
                btnNo.DialogResult = DialogResult.No;
                btnNo.Visible = true;
                pnlVersions.Visible = true;
                lblChanges.Visible = true;
                pnlChanges.Visible = true;
                AcceptButton = btnOK;
                CancelButton = btnNo;
            }
            else
            {
                ClientSize = new Size(Draw.SI(520), Draw.SI(230));
                btnOK.Text = GetTranslation("btnAbout", "OK");
                btnOK.DialogResult = DialogResult.OK;
                btnNo.Visible = false;
                pnlVersions.Visible = false;
                lblChanges.Visible = false;
                pnlChanges.Visible = false;
                lblMessageDetail.Visible = false;
                lblEyebrow.Visible = false;
                lblMessageTitle.TextAlign = ContentAlignment.MiddleCenter;
                AcceptButton = btnOK;
                CancelButton = btnOK;
            }

            OptionsHelper.ApplyTheme(this);
            if (_newUpdate)
            {
                Resize += (sender, args) => LayoutDialog();
            }
            LayoutDialog();

            if (_newUpdate)
            {
                ActiveControl = btnOK;
                Shown += (sender, args) =>
                {
                    txtInfo.SelectionStart = 0;
                    txtInfo.SelectionLength = 0;
                    btnOK.Focus();
                };
            }
        }

        private void SetMessage(string message)
        {
            string normalized = (message ?? string.Empty)
                .Replace("\r\n", "\n")
                .Replace('\r', '\n');
            int lineBreak = normalized.IndexOf('\n');

            if (lineBreak >= 0)
            {
                lblMessageTitle.Text = normalized.Substring(0, lineBreak).Trim();
                lblMessageDetail.Text = normalized.Substring(lineBreak + 1).Trim();
            }
            else
            {
                lblMessageTitle.Text = normalized.Trim();
                lblMessageDetail.Text = string.Empty;
            }
        }

        private void LayoutDialog()
        {
            int margin = Draw.SI(24);
            int contentWidth = ClientSize.Width - margin * 2;
            int buttonHeight = Draw.SI(38);
            int footerTop = ClientSize.Height - Draw.SI(22) - buttonHeight;

            lblEyebrow.SetBounds(margin, Draw.SI(18), contentWidth, Draw.SI(16));

            if (_newUpdate)
            {
                lblMessageTitle.TextAlign = ContentAlignment.MiddleLeft;
                lblMessageTitle.SetBounds(margin, Draw.SI(42), contentWidth, Draw.SI(36));
                lblMessageDetail.SetBounds(margin, Draw.SI(81), contentWidth, Draw.SI(22));

                pnlVersions.SetBounds(margin, Draw.SI(118), contentWidth, Draw.SI(92));
                LayoutVersionCard();

                lblChanges.SetBounds(margin, Draw.SI(224), contentWidth, Draw.SI(22));
                int changesTop = Draw.SI(252);
                pnlChanges.SetBounds(margin, changesTop, contentWidth, footerTop - Draw.SI(18) - changesTop);
                txtInfo.SetBounds(
                    Draw.SI(14),
                    Draw.SI(10),
                    Math.Max(0, pnlChanges.ClientSize.Width - Draw.SI(28)),
                    Math.Max(0, pnlChanges.ClientSize.Height - Draw.SI(20)));

                int noWidth = Draw.SI(120);
                int yesWidth = Draw.SI(168);
                btnNo.SetBounds(ClientSize.Width - margin - yesWidth - Draw.SI(12) - noWidth,
                    footerTop, noWidth, buttonHeight);
                btnOK.SetBounds(ClientSize.Width - margin - yesWidth, footerTop, yesWidth, buttonHeight);
            }
            else
            {
                lblMessageTitle.TextAlign = ContentAlignment.MiddleCenter;
                lblMessageTitle.SetBounds(margin, Draw.SI(56), contentWidth, Draw.SI(68));
                lblMessageDetail.SetBounds(margin, Draw.SI(124), contentWidth, Draw.SI(20));
                btnOK.SetBounds((ClientSize.Width - Draw.SI(132)) / 2,
                    footerTop, Draw.SI(132), buttonHeight);
            }
        }

        private void LayoutVersionCard()
        {
            int cardWidth = pnlVersions.ClientSize.Width;
            int horizontalPadding = Draw.SI(20);
            int columnGap = Draw.SI(24);
            int columnWidth = Math.Max(0, (cardWidth - horizontalPadding * 2 - columnGap) / 2);
            int leftX = horizontalPadding;
            int rightX = leftX + columnWidth + columnGap;

            lblCurrentCaption.SetBounds(leftX, Draw.SI(14), columnWidth, Draw.SI(18));
            lblCurrentVersion.SetBounds(leftX, Draw.SI(34), columnWidth, Draw.SI(36));
            lblLatestCaption.SetBounds(rightX, Draw.SI(14), columnWidth, Draw.SI(18));
            lblLatestVersion.SetBounds(rightX, Draw.SI(34), columnWidth, Draw.SI(36));
        }

        private static string GetVersionCaption(string key, string fallback, string placeholder)
        {
            string template = GetTranslation(key, fallback);
            int placeholderIndex = template.IndexOf(placeholder, StringComparison.Ordinal);
            string caption = placeholderIndex >= 0 ? template.Substring(0, placeholderIndex) : template;
            return caption.Trim().TrimEnd(':', '：').Trim();
        }

        private static string GetTranslation(string key, string fallback)
        {
            try
            {
                object value = OptionsHelper.TranslationList[key];
                if (value != null)
                {
                    string text = value.ToString();
                    if (!string.IsNullOrWhiteSpace(text)) return text;
                }
            }
            catch
            {
                // Keep the dialog usable if an older or custom translation file lacks the new key.
            }

            return fallback;
        }
    }
}

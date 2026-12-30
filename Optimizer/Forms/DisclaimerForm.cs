using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Optimizer {
    public sealed class DisclaimerForm : Form {
        const string FaqUrl = "https://github.com/hellzerg/optimizer/blob/master/FAQ.md";
        const string PayPalUrl = "https://www.paypal.com/paypalme/supportoptimizer";

        readonly FluentLabel _titleLabel;
        readonly FluentLabel _introLabel;
        readonly CardPanel _bodyPanel;
        readonly ScrollHost _bodyScrollHost;
        readonly FluentLabel _bodyLabel;
        readonly FluentButton _faqButton;
        readonly FluentButton _donateButton;
        readonly FluentButton _exitButton;
        readonly FluentButton _acceptButton;
        bool _layoutInProgress;

        public DisclaimerForm()
        {
            Text = "Optimizer";
            Name = "DisclaimerForm";
            AccessibleName = TextOf("disclaimerTitle", "Before you continue");
            AccessibleRole = AccessibleRole.Dialog;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(720, 500);
            MaximizeBox = false;
            MinimizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = true;
            SizeGripStyle = SizeGripStyle.Hide;

            bool rightToLeft = IsRightToLeftLanguage(OptionsHelper.CurrentOptions.LanguageCode);
            RightToLeft = rightToLeft ? System.Windows.Forms.RightToLeft.Yes : System.Windows.Forms.RightToLeft.No;
            RightToLeftLayout = false;

            _titleLabel = new FluentLabel(Typography.Get(21f, Typography.Weight.Display), LabelTone.Primary)
            {
                Name = "disclaimerTitleLabel",
                AutoSize = false,
                Text = TextOf("disclaimerTitle", "Before you continue"),
                TextAlign = rightToLeft ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft,
                AccessibleRole = AccessibleRole.StaticText
            };

            _introLabel = new FluentLabel(Typography.Get(9.5f, Typography.Weight.Regular), LabelTone.Secondary)
            {
                Name = "disclaimerIntroLabel",
                AutoSize = false,
                Text = TextOf("disclaimerIntro", "Please review this information before using Optimizer."),
                TextAlign = rightToLeft ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft
            };

            _bodyPanel = new CardPanel
            {
                Name = "disclaimerBodyPanel",
                Padding = new Padding(Draw.SI(22))
            };

            _bodyScrollHost = new ScrollHost
            {
                Name = "disclaimerBodyScrollHost",
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                TabStop = true,
                AccessibleName = TextOf("disclaimerTitle", "Disclaimer information"),
                AccessibleRole = AccessibleRole.Pane
            };

            _bodyLabel = new FluentLabel(Typography.Get(10f, Typography.Weight.Regular), LabelTone.Primary)
            {
                Name = "disclaimerBodyLabel",
                AutoSize = false,
                Text = TextOf("disclaimerBody", "Optimizer can change Windows settings, services, scheduled tasks and registry values. Use it responsibly and at your own risk.\n\nRead the description of every tweak before applying it, and check its compatibility with your Windows version, hardware and the features you rely on.\n\nCreate a restore point and back up important data before making changes."),
                TextAlign = rightToLeft ? ContentAlignment.TopRight : ContentAlignment.TopLeft,
                UseMnemonic = false,
                AccessibleRole = AccessibleRole.Text
            };
            _bodyScrollHost.Controls.Add(_bodyLabel);
            _bodyPanel.Controls.Add(_bodyScrollHost);

            _faqButton = CreateButton("disclaimerFaq", "Read the FAQ", ButtonKind.Subtle);
            _faqButton.Name = "disclaimerFaqButton";
            _faqButton.Glyph = SidebarNav.Glyph.Help;
            _faqButton.GlyphAndText = true;
            _faqButton.Click += (sender, args) => OpenExternalLink(FaqUrl, "DisclaimerForm.OpenFAQ");

            _donateButton = CreateButton("disclaimerDonate", "Donate via PayPal", ButtonKind.Subtle);
            _donateButton.Name = "disclaimerDonateButton";
            _donateButton.Glyph = SidebarNav.Glyph.Heart;
            _donateButton.GlyphAndText = true;
            _donateButton.Click += (sender, args) => OpenExternalLink(PayPalUrl, "DisclaimerForm.OpenPayPal");

            _exitButton = CreateButton("disclaimerExit", "Exit", ButtonKind.Standard);
            _exitButton.Name = "disclaimerExitButton";
            _exitButton.DialogResult = DialogResult.Cancel;
            _exitButton.Click += (sender, args) => Close();

            _acceptButton = CreateButton("disclaimerAccept", "Accept and Continue", ButtonKind.Primary);
            _acceptButton.Name = "disclaimerAcceptButton";
            _acceptButton.Click += AcceptButton_Click;

            Controls.Add(_titleLabel);
            Controls.Add(_introLabel);
            Controls.Add(_bodyPanel);
            Controls.Add(_faqButton);
            Controls.Add(_donateButton);
            Controls.Add(_exitButton);
            Controls.Add(_acceptButton);

            AcceptButton = _acceptButton;
            CancelButton = _exitButton;
            FormClosing += (sender, args) =>
            {
                if (DialogResult == DialogResult.None)
                    DialogResult = DialogResult.Cancel;
            };

            Resize += (sender, args) => LayoutDisclaimer();
            LayoutDisclaimer();
            OptionsHelper.ApplyTheme(this);
        }

        FluentButton CreateButton(string key, string fallback, ButtonKind kind)
        {
            return new FluentButton
            {
                Kind = kind,
                Font = Typography.Get(9.25f, Typography.Weight.Semibold),
                Text = TextOf(key, fallback),
                AccessibleName = TextOf(key, fallback),
                AccessibleRole = AccessibleRole.PushButton
            };
        }

        void LayoutDisclaimer()
        {
            if (_layoutInProgress) return;

            _layoutInProgress = true;
            try
            {
                int pad = Draw.SI(24);
                int gap = Draw.SI(8);
                int faqWidth = PreferredButtonWidth(_faqButton, Draw.SI(138));
                int donateWidth = PreferredButtonWidth(_donateButton, Draw.SI(160));
                int exitWidth = PreferredButtonWidth(_exitButton, Draw.SI(92));
                int acceptWidth = PreferredButtonWidth(_acceptButton, Draw.SI(190));
                int requiredWidth = pad * 2 + faqWidth + donateWidth + exitWidth + acceptWidth + gap * 3;

                // Some translations are substantially longer than English. Grow the dialog
                // only when required so every action remains readable without shrinking fonts.
                if (ClientSize.Width < requiredWidth)
                    ClientSize = new Size(requiredWidth, ClientSize.Height);

                int innerWidth = Math.Max(Draw.SI(300), ClientSize.Width - pad * 2);
                int titleY = Draw.SI(22);
                int titleHeight = MeasureWrappedTextHeight(_titleLabel, innerWidth, Draw.SI(38));
                int introY = titleY + titleHeight + Draw.SI(4);
                int introHeight = MeasureWrappedTextHeight(_introLabel, innerWidth, Draw.SI(26));
                int bodyY = introY + introHeight + Draw.SI(16);
                int buttonHeight = Draw.SI(38);
                int minimumBodyHeight = Draw.SI(180);
                int minimumClientHeight = bodyY + minimumBodyHeight + Draw.SI(28) + buttonHeight + pad;
                if (ClientSize.Height < minimumClientHeight)
                {
                    Screen screen = Screen.FromPoint(Cursor.Position);
                    int maximumClientHeight = screen == null
                        ? minimumClientHeight
                        : Math.Max(ClientSize.Height, screen.WorkingArea.Height - Draw.SI(64));
                    int adjustedHeight = Math.Min(minimumClientHeight, maximumClientHeight);
                    if (adjustedHeight > ClientSize.Height)
                        ClientSize = new Size(ClientSize.Width, adjustedHeight);
                }

                int buttonY = ClientSize.Height - pad - buttonHeight;
                int bodyBottom = buttonY - Draw.SI(28);
                int bodyHeight = Math.Max(1, bodyBottom - bodyY);

                _titleLabel.SetBounds(pad, titleY, innerWidth, titleHeight);
                _introLabel.SetBounds(pad, introY, innerWidth, introHeight);
                _bodyPanel.SetBounds(pad, bodyY, innerWidth, bodyHeight);
                _bodyPanel.PerformLayout();
                _bodyScrollHost.PerformLayout();
                LayoutBodyText();

                bool rtl = RightToLeft == System.Windows.Forms.RightToLeft.Yes;
                if (!rtl)
                {
                    _faqButton.SetBounds(pad, buttonY, faqWidth, buttonHeight);
                    _donateButton.SetBounds(pad + faqWidth + gap, buttonY, donateWidth, buttonHeight);
                    _acceptButton.SetBounds(ClientSize.Width - pad - acceptWidth, buttonY, acceptWidth, buttonHeight);
                    _exitButton.SetBounds(ClientSize.Width - pad - acceptWidth - gap - exitWidth, buttonY, exitWidth, buttonHeight);
                }
                else
                {
                    _faqButton.SetBounds(ClientSize.Width - pad - faqWidth, buttonY, faqWidth, buttonHeight);
                    _donateButton.SetBounds(ClientSize.Width - pad - faqWidth - gap - donateWidth, buttonY, donateWidth, buttonHeight);
                    _acceptButton.SetBounds(pad, buttonY, acceptWidth, buttonHeight);
                    _exitButton.SetBounds(pad + acceptWidth + gap, buttonY, exitWidth, buttonHeight);
                }
            }
            finally
            {
                _layoutInProgress = false;
            }
        }

        static int MeasureWrappedTextHeight(Control control, int width, int minimumHeight)
        {
            Size measured = TextRenderer.MeasureText(
                control.Text ?? string.Empty,
                control.Font,
                new Size(Math.Max(1, width), 32767),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            return Math.Max(minimumHeight, measured.Height + Draw.SI(4));
        }

        void LayoutBodyText()
        {
            int padding = Draw.SI(3);
            int viewportWidth = _bodyScrollHost.ClientSize.Width;
            int viewportHeight = _bodyScrollHost.ClientSize.Height;
            if (viewportWidth <= 0 || viewportHeight <= 0) return;

            int contentWidth = Math.Max(1, viewportWidth - padding * 2);
            Size measured = MeasureBodyText(contentWidth);
            int contentHeight = Math.Max(Draw.SI(1), measured.Height + Draw.SI(6));

            // Reserve the vertical scrollbar width before wrapping. Otherwise the scrollbar
            // can reduce the viewport after measurement and introduce horizontal clipping.
            if (contentHeight + padding * 2 > viewportHeight)
            {
                contentWidth = Math.Max(1, contentWidth - SystemInformation.VerticalScrollBarWidth);
                measured = MeasureBodyText(contentWidth);
                contentHeight = Math.Max(Draw.SI(1), measured.Height + Draw.SI(6));
            }

            _bodyLabel.SetBounds(padding, padding, contentWidth, contentHeight);
            _bodyScrollHost.AutoScrollMinSize = new Size(
                contentWidth + padding * 2,
                Math.Max(viewportHeight, contentHeight + padding * 2));
        }

        Size MeasureBodyText(int width)
        {
            return TextRenderer.MeasureText(
                _bodyLabel.Text ?? string.Empty,
                _bodyLabel.Font,
                new Size(Math.Max(1, width), 32767),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        static int PreferredButtonWidth(FluentButton button, int minimumWidth)
        {
            Size measured = TextRenderer.MeasureText(
                button.Text ?? string.Empty,
                button.Font,
                new Size(10000, Math.Max(1, button.Font.Height * 2)),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            int glyphWidth = button.GlyphAndText && button.Glyph.HasValue
                ? Draw.SI(16) + Draw.SI(7)
                : 0;

            // Match FluentButton's glyph/text metrics and reserve its content insets plus
            // breathing room. This prevents localized captions from being ellipsized.
            int contentInsetsAndSafety = Draw.SI(30);
            return Math.Max(minimumWidth, measured.Width + glyphWidth + contentInsetsAndSafety);
        }

        void AcceptButton_Click(object sender, EventArgs e)
        {
            OptionsHelper.CurrentOptions.DisclaimerAccepted = true;
            try
            {
                OptionsHelper.SaveSettings();
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                OptionsHelper.CurrentOptions.DisclaimerAccepted = false;
                Logger.LogError("DisclaimerForm.Accept", ex.Message, ex.StackTrace);
                FluentMessageBox.Show(
                    TextOf("disclaimerSaveError", "Optimizer could not save your acceptance. Check that the settings file is writable, then try again."),
                    "Optimizer",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        static void OpenExternalLink(string url, string operation)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.LogError(operation, ex.Message, ex.StackTrace);
                FluentMessageBox.Show(ex.Message, "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        static string TextOf(string key, string fallback)
        {
            try
            {
                if (OptionsHelper.TranslationList == null) return fallback;
                Newtonsoft.Json.Linq.JToken value = OptionsHelper.TranslationList[key];
                return value == null || value.Type == Newtonsoft.Json.Linq.JTokenType.Null
                    ? fallback
                    : value.ToString();
            }
            catch
            {
                return fallback;
            }
        }

        static bool IsRightToLeftLanguage(LanguageCode language)
        {
            return language == LanguageCode.AR || language == LanguageCode.KU ||
                language == LanguageCode.FA || language == LanguageCode.UR;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Optimizer {
    internal sealed class ProfilePreviewControl : UserControl {
        internal event EventHandler ExportCurrentRequested;
        internal event EventHandler ApplyRequested;
        internal event EventHandler CancelRequested;

        const int SummaryHeight = 68;
        const int HeaderPadding = 22;

        ProfileApplyPlan _plan;
        readonly Func<bool, ProfileApplyPlan> _planFactory;
        readonly Func<string, string, string> _translate;
        readonly FluentLabel _title;
        readonly FluentLabel _description;
        readonly FluentLabel _profileInfo;
        readonly FluentLabel _modeTitle;
        readonly MoonCheck _applyDisabledSettings;
        readonly FluentLabel _modeDescription;
        readonly FluentLabel _warning;
        readonly ScrollHost _listPanel;
        readonly List<SectionView> _sections = new List<SectionView>();
        readonly MetricView[] _metrics = new MetricView[5];
        readonly FluentButton _exportButton;
        readonly FluentButton _cancelButton;
        readonly FluentButton _applyButton;
        bool _rightToLeft;
        bool _layingOut;
        bool _changingImportMode;

        internal ProfileApplyPlan SelectedPlan { get { return _plan; } }

        sealed class MetricView {
            internal CardPanel Card;
            internal FluentLabel Count;
            internal FluentLabel Caption;
        }

        sealed class SectionView {
            internal CardPanel Card;
            internal FluentLabel Heading;
            internal List<RowView> Rows;
            internal int Height;
        }

        sealed class RowView {
            internal PreviewRowSurface Surface;
            internal FluentLabel Name;
            internal FluentLabel Details;
            internal FluentLabel Reason;
            internal int Height;
            internal bool IsAction;
        }

        internal ProfilePreviewControl(ProfileApplyPlan plan, Func<bool, ProfileApplyPlan> planFactory,
            Func<string, string, string> translate)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            if (planFactory == null) throw new ArgumentNullException("planFactory");
            _plan = plan;
            _planFactory = planFactory;
            _translate = translate ?? ((key, fallback) => fallback);
            _rightToLeft = IsRightToLeftLanguage(OptionsHelper.CurrentOptions.LanguageCode);

            AutoScaleMode = AutoScaleMode.None;
            Size = new Size(Draw.SI(900), Draw.SI(760));
            MinimumSize = new Size(Draw.SI(420), Draw.SI(520));
            Margin = Padding.Empty;
            Padding = Padding.Empty;
            Font = Typography.Get(9.5f, Typography.Weight.Regular);
            BackColor = ThemeManager.Current.WindowBg;
            RightToLeft = _rightToLeft ? RightToLeft.Yes : RightToLeft.No;

            _title = CreateLabel(15f, Typography.Weight.Semibold, LabelTone.Primary);
            _description = CreateLabel(9f, Typography.Weight.Regular, LabelTone.Secondary);
            _profileInfo = CreateLabel(8.5f, Typography.Weight.Semibold, LabelTone.Secondary);
            _modeTitle = CreateLabel(9f, Typography.Weight.Semibold, LabelTone.Primary);
            _applyDisabledSettings = new MoonCheck
            {
                AutoSize = false,
                ThreeState = false,
                Checked = plan.ImportMode == ProfileImportMode.Synchronize,
                Font = Typography.Get(9f, Typography.Weight.Regular),
                UseVisualStyleBackColor = false,
                TabStop = true
            };
            _modeDescription = CreateLabel(8.25f, Typography.Weight.Regular, LabelTone.Secondary);
            _warning = CreateLabel(8.5f, Typography.Weight.Regular, LabelTone.Secondary);
            _listPanel = new ScrollHost { TabStop = true };

            Controls.Add(_title);
            Controls.Add(_description);
            Controls.Add(_profileInfo);
            Controls.Add(_modeTitle);
            Controls.Add(_applyDisabledSettings);
            Controls.Add(_modeDescription);
            Controls.Add(_listPanel);
            Controls.Add(_warning);

            _modeTitle.Text = Translate("profilesImportModeTitle", "Import behavior");
            _applyDisabledSettings.Text = Translate("profilesImportApplyDisabledToggle", "Also apply settings disabled in the profile");
            _modeDescription.Text = Translate("profilesImportModeDescription",
                "When enabled, settings marked off in the profile are reset on this PC. Turn it off to apply only enabled settings and leave all other settings unchanged.");
            _applyDisabledSettings.CheckedChanged += ImportMode_CheckedChanged;

            CreateMetrics();
            CreateSections();

            _exportButton = CreateButton(Translate("profilesPreviewExport", "Export current configuration"), ButtonKind.Subtle);
            _exportButton.Click += (s, e) => ExportCurrentRequested?.Invoke(this, EventArgs.Empty);
            _cancelButton = CreateButton(Translate("cancelBackup", "Cancel"), ButtonKind.Standard);
            _cancelButton.Click += (s, e) => CancelRequested?.Invoke(this, EventArgs.Empty);
            _applyButton = CreateButton(Translate("profilesPreviewApply", "Apply profile"), ButtonKind.Primary);
            _applyButton.Click += (s, e) => ApplyRequested?.Invoke(this, EventArgs.Empty);
            _applyButton.Enabled = plan.ApplicableCount > 0;
            Controls.Add(_exportButton);
            Controls.Add(_cancelButton);
            Controls.Add(_applyButton);

            _title.Text = Translate("profilesPreviewTitle", "Review profile changes");
            _description.Text = Translate("profilesPreviewDescription",
                "Compare the profile with this PC's saved Optimizer selections before applying. This preview does not inspect every live Windows service or registry value.");
            _profileInfo.Text = string.Format(
                Translate("profilesPreviewSystemInfo", "Profile: {0} · Source: Windows {1} · This PC: Windows {2}"),
                plan.ProfileName, (int)plan.SourceWindowsVersion, (int)plan.TargetWindowsVersion);
            _warning.Text = Translate("profilesPreviewWarning",
                "Applying a profile changes Windows settings. Only apply profiles from sources you trust. Optimizer backs up its saved selections before applying; this is not a Windows restore point.");

            ThemeManager.Apply(this);
            LayoutPreview();
            SizeChanged += (s, e) => LayoutPreview();
        }

        string Translate(string key, string fallback)
        {
            return _translate(key, fallback);
        }

        internal void SetApplying(bool applying)
        {
            _applyButton.Enabled = !applying && _plan.ApplicableCount > 0;
            _cancelButton.Enabled = !applying;
            _exportButton.Enabled = !applying;
            _applyDisabledSettings.Enabled = !applying;
        }

        internal void RefreshStrings()
        {
            _title.Text = Translate("profilesPreviewTitle", "Review profile changes");
            _description.Text = Translate("profilesPreviewDescription",
                "Compare the profile with this PC's saved Optimizer selections before applying. This preview does not inspect every live Windows setting; compatible profile entries are applied again when you confirm.");
            _profileInfo.Text = string.Format(
                Translate("profilesPreviewSystemInfo", "Profile: {0} · Source: Windows {1} · This PC: Windows {2}"),
                _plan.ProfileName, (int)_plan.SourceWindowsVersion, (int)_plan.TargetWindowsVersion);
            _modeTitle.Text = Translate("profilesImportModeTitle", "Import behavior");
            _applyDisabledSettings.Text = Translate("profilesImportApplyDisabledToggle", "Also apply settings disabled in the profile");
            _modeDescription.Text = Translate("profilesImportModeDescription",
                "When enabled, settings marked off in the profile are reset on this PC. Turn it off to apply only enabled settings and leave all other settings unchanged.");
            _warning.Text = Translate("profilesPreviewWarning",
                "Applying a profile changes Windows settings. Only apply profiles from sources you trust. Optimizer backs up its saved selections before applying; this is not a Windows restore point.");
            _applyButton.Text = Translate("profilesPreviewApply", "Apply profile");
            _cancelButton.Text = Translate("cancelBackup", "Cancel");
            _exportButton.Text = Translate("profilesPreviewExport", "Export current configuration");
            _rightToLeft = IsRightToLeftLanguage(OptionsHelper.CurrentOptions.LanguageCode);
            RightToLeft = _rightToLeft ? RightToLeft.Yes : RightToLeft.No;
            RebuildPlanSections();
            ThemeManager.Apply(this);
            LayoutPreview();
        }

        void RebuildPlanSections()
        {
            _listPanel.SuspendLayout();
            try
            {
                while (_listPanel.Controls.Count > 0)
                {
                    Control control = _listPanel.Controls[0];
                    _listPanel.Controls.RemoveAt(0);
                    control.Dispose();
                }
                _sections.Clear();
                _emptyCard = null;
                CreateSections();
            }
            finally
            {
                _listPanel.ResumeLayout(true);
            }
            RefreshPlanMetrics();
        }

        void RefreshPlanMetrics()
        {
            int[] counts = { _plan.EnableCount, _plan.DisableCount, _plan.NoChangeCount, _plan.ActionCount, _plan.SkippedCount };
            for (int i = 0; i < _metrics.Length; i++)
                _metrics[i].Count.Text = counts[i].ToString();
            string[] captions = {
                Translate("profilesPreviewEnable", "Will be enabled"),
                Translate("profilesPreviewDisable", "Will be disabled"),
                Translate("profilesPreviewNoChange", "No changes"),
                Translate("profilesPreviewActions", "Actions to run"),
                Translate("profilesPreviewSkipped", "Skipped")
            };
            for (int i = 0; i < _metrics.Length; i++) _metrics[i].Caption.Text = captions[i];
            _applyButton.Enabled = _plan.ApplicableCount > 0;
        }

        FluentLabel CreateLabel(float size, Typography.Weight weight, LabelTone tone)
        {
            return new FluentLabel(Typography.Get(size, weight), tone) { AutoSize = false, UseMnemonic = false };
        }

        FluentButton CreateButton(string text, ButtonKind kind)
        {
            return new FluentButton
            {
                Text = text,
                Kind = kind,
                Font = Typography.Get(9f, Typography.Weight.Semibold),
                Size = new Size(Draw.SI(172), Draw.SI(36)),
                TabStop = true
            };
        }

        void CreateMetrics()
        {
            string[] captions = {
                Translate("profilesPreviewEnable", "Will be enabled"),
                Translate("profilesPreviewDisable", "Will be disabled"),
                Translate("profilesPreviewNoChange", "No changes"),
                Translate("profilesPreviewActions", "Actions to run"),
                Translate("profilesPreviewSkipped", "Skipped")
            };
            int[] counts = { _plan.EnableCount, _plan.DisableCount, _plan.NoChangeCount, _plan.ActionCount, _plan.SkippedCount };
            LabelTone[] tones = { LabelTone.Success, LabelTone.Danger, LabelTone.Secondary, LabelTone.Primary, LabelTone.Accent };

            for (int i = 0; i < _metrics.Length; i++)
            {
                MetricView metric = new MetricView
                {
                    Card = new CardPanel(),
                    Count = CreateLabel(16f, Typography.Weight.Semibold, tones[i]),
                    Caption = CreateLabel(8.5f, Typography.Weight.Regular, LabelTone.Secondary)
                };
                metric.Count.Text = counts[i].ToString();
                metric.Caption.Text = captions[i];
                metric.Card.Controls.Add(metric.Count);
                metric.Card.Controls.Add(metric.Caption);
                Controls.Add(metric.Card);
                _metrics[i] = metric;
            }
        }

        void CreateSections()
        {
            AddSection(ProfilePreviewStatus.Enable, Translate("profilesPreviewEnable", "Will be enabled"), LabelTone.Success);
            AddSection(ProfilePreviewStatus.Disable, Translate("profilesPreviewDisable", "Will be disabled"), LabelTone.Danger);
            AddSection(ProfilePreviewStatus.Unchanged, Translate("profilesPreviewUnchanged", "Already match"), LabelTone.Secondary);
            AddSection(ProfilePreviewStatus.Preserved, Translate("profilesPreviewPreserved", "Left unchanged"), LabelTone.Secondary);
            AddSection(ProfilePreviewStatus.Action, Translate("profilesPreviewActions", "Actions to run"), LabelTone.Primary);
            AddSection(ProfilePreviewStatus.Skipped, Translate("profilesPreviewSkipped", "Skipped"), LabelTone.Accent);

            if (_sections.Count == 0)
            {
                CardPanel empty = new CardPanel();
                FluentLabel label = CreateLabel(9.5f, Typography.Weight.Regular, LabelTone.Secondary);
                label.Text = Translate("profilesPreviewNoChanges", "There are no compatible settings in this profile.");
                label.Location = new Point(Draw.SI(16), Draw.SI(16));
                label.Size = new Size(Draw.SI(650), Draw.SI(36));
                empty.Controls.Add(label);
                _listPanel.Controls.Add(empty);
                _emptyCard = empty;
            }
        }

        CardPanel _emptyCard;

        void AddSection(ProfilePreviewStatus status, string title, LabelTone tone)
        {
            List<ProfilePreviewItem> items = _plan.Items.Where(item => item.Status == status).ToList();
            if (items.Count == 0) return;

            SectionView section = new SectionView
            {
                Card = new CardPanel(),
                Heading = CreateLabel(10f, Typography.Weight.Semibold, tone),
                Rows = new List<RowView>()
            };
            section.Heading.Text = title + "  ·  " + items.Count;
            section.Card.Controls.Add(section.Heading);

            foreach (ProfilePreviewItem item in items)
            {
                RowView row = CreateRow(item);
                section.Rows.Add(row);
                section.Card.Controls.Add(row.Surface);
            }

            _listPanel.Controls.Add(section.Card);
            _sections.Add(section);
        }

        RowView CreateRow(ProfilePreviewItem item)
        {
            bool hasReason = (item.Status == ProfilePreviewStatus.Skipped || item.Status == ProfilePreviewStatus.Preserved)
                && !string.IsNullOrEmpty(item.ReasonKey);
            bool isAction = item.Status == ProfilePreviewStatus.Action;
            int height = hasReason ? Draw.SI(82) : (isAction ? Draw.SI(70) : Draw.SI(56));
            RowView row = new RowView
            {
                Surface = new PreviewRowSurface(),
                Name = CreateLabel(9f, Typography.Weight.Semibold, LabelTone.Primary),
                Details = CreateLabel(8.25f, Typography.Weight.Regular, LabelTone.Secondary),
                Reason = CreateLabel(8f, Typography.Weight.Regular, LabelTone.Accent),
                Height = height,
                IsAction = isAction
            };

            string label = Translate(item.LabelKey, item.FallbackLabel);
            row.Name.Text = item.IsAdvanced
                ? Translate("profilesPreviewAdvancedTag", "Advanced") + " · " + label
                : label;

            if (item.Status == ProfilePreviewStatus.Action)
            {
                string actionDescription = Translate(item.ActionDescriptionKey, item.FallbackActionDescription);
                row.Details.Text = item.ActionDescriptionArguments == null
                    ? actionDescription
                    : string.Format(actionDescription, item.ActionDescriptionArguments);
            }
            else
            {
                row.Details.Text = string.Format(
                    Translate("profilesPreviewStateLine", "Current: {0}     Profile: {1}"),
                    FormatState(item.CurrentValue), FormatState(item.TargetValue));
            }
            row.Reason.Text = hasReason ? Translate(item.ReasonKey, item.FallbackReason) : string.Empty;
            row.Reason.Visible = hasReason;
            row.Surface.Controls.Add(row.Name);
            row.Surface.Controls.Add(row.Details);
            row.Surface.Controls.Add(row.Reason);
            return row;
        }

        void ImportMode_CheckedChanged(object sender, EventArgs e)
        {
            if (_changingImportMode) return;

            ProfileApplyPlan previousPlan = _plan;
            try
            {
                ProfileApplyPlan updatedPlan = _planFactory(_applyDisabledSettings.Checked);
                if (updatedPlan == null)
                    throw new InvalidOperationException("The selected profile import mode could not be prepared.");

                _plan = updatedPlan;
                RefreshPlanView();
            }
            catch (Exception ex)
            {
                _plan = previousPlan;
                _changingImportMode = true;
                try { _applyDisabledSettings.Checked = previousPlan.ImportMode == ProfileImportMode.Synchronize; }
                finally { _changingImportMode = false; }

                Logger.LogError("ProfilePreviewControl.ImportMode", ex.Message, ex.StackTrace);
                FluentMessageBox.Show(this,
                    string.Format(Translate("profilesPreviewModeError", "Optimizer could not update the import preview.\n\nDetails: {0}"), ex.Message),
                    "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                RefreshPlanView();
            }
        }

        void RefreshPlanView()
        {
            RebuildPlanSections();
            ThemeManager.Apply(_listPanel);
            LayoutPreview();
        }

        string FormatState(bool? value)
        {
            if (!value.HasValue) return "—";
            return Translate(value.Value ? "profilesPreviewEnabled" : "profilesPreviewDisabled",
                value.Value ? "Enabled" : "Disabled");
        }

        void LayoutPreview()
        {
            if (_layingOut || IsDisposed || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            _layingOut = true;
            SuspendLayout();
            try
            {
                int padding = Draw.SI(HeaderPadding);
                int gap = Draw.SI(10);
                int width = Math.Max(Draw.SI(260), ClientSize.Width - padding * 2);
                int y = Draw.SI(18);

                _title.Bounds = new Rectangle(padding, y, width, Draw.SI(30));
                y += Draw.SI(34);
                _description.Bounds = new Rectangle(padding, y, width, Draw.SI(40));
                y += Draw.SI(42);
                _profileInfo.Bounds = new Rectangle(padding, y, width, Draw.SI(22));
                y += Draw.SI(28);

                _modeTitle.Bounds = new Rectangle(padding, y, width, Draw.SI(20));
                y += Draw.SI(20);
                _applyDisabledSettings.Bounds = new Rectangle(padding, y, width, Draw.SI(25));
                y += Draw.SI(25);
                _modeDescription.Bounds = new Rectangle(padding, y, width, Draw.SI(34));
                y += Draw.SI(40);

                int metricGap = Draw.SI(7);
                int metricWidth = Math.Max(Draw.SI(1), (width - metricGap * (_metrics.Length - 1)) / _metrics.Length);
                for (int i = 0; i < _metrics.Length; i++)
                {
                    int visualIndex = _rightToLeft ? _metrics.Length - 1 - i : i;
                    int x = padding + visualIndex * (metricWidth + metricGap);
                    MetricView metric = _metrics[i];
                    metric.Card.Bounds = new Rectangle(x, y, metricWidth, Draw.SI(SummaryHeight));
                    metric.Count.Bounds = new Rectangle(Draw.SI(8), Draw.SI(8), Math.Max(0, metricWidth - Draw.SI(16)), Draw.SI(27));
                    metric.Caption.Bounds = new Rectangle(Draw.SI(6), Draw.SI(38), Math.Max(0, metricWidth - Draw.SI(12)), Draw.SI(22));
                }
                y += Draw.SI(SummaryHeight) + Draw.SI(12);

                int footerHeight = Draw.SI(106);
                int listHeight = Math.Max(Draw.SI(130), ClientSize.Height - y - footerHeight - Draw.SI(14));
                _listPanel.Bounds = new Rectangle(padding, y, width, listHeight);
                LayoutSections(width - SystemInformation.VerticalScrollBarWidth - Draw.SI(4));

                int footerTop = y + listHeight + Draw.SI(10);
                _warning.Bounds = new Rectangle(padding, footerTop, width, Draw.SI(38));

                int buttonY = ClientSize.Height - Draw.SI(48);
                int buttonWidth = Draw.SI(164);
                int cancelWidth = Draw.SI(112);
                int applyX = ClientSize.Width - padding - buttonWidth;
                int cancelX = applyX - gap - cancelWidth;
                int exportX = padding;
                if (_rightToLeft)
                {
                    applyX = padding;
                    cancelX = applyX + buttonWidth + gap;
                    exportX = ClientSize.Width - padding - Draw.SI(210);
                }
                _applyButton.Bounds = new Rectangle(applyX, buttonY, buttonWidth, Draw.SI(36));
                _cancelButton.Bounds = new Rectangle(cancelX, buttonY, cancelWidth, Draw.SI(36));
                _exportButton.Bounds = new Rectangle(exportX, buttonY, Draw.SI(210), Draw.SI(36));
            }
            finally
            {
                ResumeLayout(true);
                _layingOut = false;
            }
        }

        void LayoutSections(int width)
        {
            int y = Draw.SI(2);
            int gap = Draw.SI(10);
            int pad = Draw.SI(14);
            int containerWidth = Math.Max(0, _listPanel.ClientSize.Width);

            foreach (SectionView section in _sections)
            {
                int headingHeight = Draw.SI(26);
                int rowGap = Draw.SI(6);
                int rowsHeight = section.Rows.Sum(row => row.Height) + Math.Max(0, section.Rows.Count - 1) * rowGap;
                section.Height = pad + headingHeight + Draw.SI(8) + rowsHeight + pad;
                int cardX = _rightToLeft ? Math.Max(0, containerWidth - width - Draw.SI(2)) : Draw.SI(2);
                section.Card.Bounds = new Rectangle(cardX, y, width, section.Height);
                section.Heading.Bounds = new Rectangle(pad, pad, Math.Max(0, width - pad * 2), headingHeight);

                int rowY = pad + headingHeight + Draw.SI(8);
                foreach (RowView row in section.Rows)
                {
                    int rowWidth = Math.Max(0, width - pad * 2);
                    int rowX = _rightToLeft ? Math.Max(pad, width - pad - rowWidth) : pad;
                    row.Surface.Bounds = new Rectangle(rowX, rowY, rowWidth, row.Height);
                    row.Name.Bounds = new Rectangle(Draw.SI(10), Draw.SI(6), Math.Max(0, rowWidth - Draw.SI(20)), Draw.SI(20));
                    row.Details.Bounds = new Rectangle(Draw.SI(10), Draw.SI(27), Math.Max(0, rowWidth - Draw.SI(20)),
                        Draw.SI(row.IsAction ? 34 : 18));
                    row.Reason.Bounds = new Rectangle(Draw.SI(10), Draw.SI(48), Math.Max(0, rowWidth - Draw.SI(20)), Draw.SI(30));
                    rowY += row.Height + rowGap;
                }
                y += section.Height + gap;
            }

            if (_emptyCard != null)
            {
                int emptyWidth = Math.Max(0, width);
                int emptyX = _rightToLeft ? Math.Max(0, containerWidth - emptyWidth - Draw.SI(2)) : Draw.SI(2);
                _emptyCard.Bounds = new Rectangle(emptyX, y, emptyWidth, Draw.SI(66));
                y += Draw.SI(76);
            }

            _listPanel.AutoScrollMinSize = new Size(0, y + Draw.SI(4));
        }

        static bool IsRightToLeftLanguage(LanguageCode code)
        {
            return code == LanguageCode.AR || code == LanguageCode.FA || code == LanguageCode.UR;
        }
    }

    internal sealed class PreviewRowSurface : Panel, IThemeable, IThemeContainer {
        public PreviewRowSurface()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }

        public Color ChildSurface { get { return ThemeManager.Current.Layer2; } }

        public void ApplyTheme(Palette palette)
        {
            BackColor = palette.Layer2;
            ForeColor = palette.TextPrimary;
        }
    }
}

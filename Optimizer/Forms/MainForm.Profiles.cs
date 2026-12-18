using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace Optimizer {
    public sealed partial class MainForm {
        TabPage profilesTab;
        CardPanel _profilesExportCard, _profilesImportCard;
        FluentLabel _profilesHeading, _profilesIntro;
        FluentLabel _profilesExportTitle, _profilesExportDescription, _profilesNameLabel;
        FluentLabel _profilesImportTitle, _profilesImportDescription;
        TextBox _profilesName;
        FluentButton _profilesExportButton, _profilesImportButton;
        ProfilePreviewControl _profilesPreview;
        bool _profilesLayingOut;

        void InitProfilesUi()
        {
            profilesTab = new TabPage
            {
                Name = "profilesTab",
                Text = T("profilesTab", "Profiles"),
                BackColor = optionsTab.BackColor,
                ForeColor = optionsTab.ForeColor,
                Padding = optionsTab.Padding,
                UseVisualStyleBackColor = false,
                AutoScroll = true
            };

            // TabPages.Insert can leave the native TabControl item indices inconsistent
            // when the handle has not been created yet. Re-append the target page and
            // everything after it instead, matching the safe insertion pattern used by
            // File Handles and Disk Activity.
            int optionsIndex = tabCollection.TabPages.IndexOf(optionsTab);
            List<TabPage> tail = new List<TabPage>();
            if (optionsIndex >= 0)
            {
                for (int i = tabCollection.TabPages.Count - 1; i >= optionsIndex; i--)
                {
                    tail.Insert(0, tabCollection.TabPages[i]);
                    tabCollection.TabPages.RemoveAt(i);
                }
            }

            tabCollection.TabPages.Add(profilesTab);
            foreach (TabPage page in tail) tabCollection.TabPages.Add(page);

            _profilesHeading = NewLabel(profilesTab, 16f, Typography.Weight.Semibold, LabelTone.Primary);
            _profilesHeading.Name = "profilesTitle";
            _profilesIntro = NewLabel(profilesTab, 9.5f, Typography.Weight.Regular, LabelTone.Secondary);
            _profilesIntro.Name = "profilesIntro";

            _profilesExportCard = NewCard(profilesTab);
            _profilesExportTitle = NewLabel(_profilesExportCard, 11f, Typography.Weight.Semibold, LabelTone.Primary);
            _profilesExportTitle.Name = "profilesExportTitle";
            _profilesExportDescription = NewLabel(_profilesExportCard, 9.5f, Typography.Weight.Regular, LabelTone.Secondary);
            _profilesExportDescription.Name = "profilesExportDescription";
            _profilesExportButton = new FluentButton
            {
                Name = "profilesExportButton",
                Kind = ButtonKind.Primary,
                Font = Typography.Get(9.5f, Typography.Weight.Semibold),
                Size = new Size(Draw.SI(170), Draw.SI(38))
            };
            _profilesExportCard.Controls.Add(_profilesExportButton);
            _profilesNameLabel = NewLabel(_profilesExportCard, 9.5f, Typography.Weight.Semibold, LabelTone.Secondary);
            _profilesNameLabel.Name = "profilesNameLabel";
            _profilesName = new TextBox
            {
                Name = "profilesName",
                Font = Typography.Get(10.5f, Typography.Weight.Regular),
                BorderStyle = BorderStyle.FixedSingle,
                Text = Environment.MachineName,
                TabIndex = 0,
                AccessibleName = T("startupItemName", "Name"),
                AccessibleDescription = T("profilesExportDescription", "Save the current Windows tweak selections to a portable Optimizer profile.")
            };
            _profilesExportCard.Controls.Add(_profilesName);
            _profilesExportButton.TabIndex = 1;
            _profilesExportButton.Click += (s, e) => ExportProfile();

            _profilesImportCard = NewCard(profilesTab);
            _profilesImportTitle = NewLabel(_profilesImportCard, 11f, Typography.Weight.Semibold, LabelTone.Primary);
            _profilesImportTitle.Name = "profilesImportTitle";
            _profilesImportDescription = NewLabel(_profilesImportCard, 9.5f, Typography.Weight.Regular, LabelTone.Secondary);
            _profilesImportDescription.Name = "profilesImportDescription";
            _profilesImportButton = new FluentButton
            {
                Name = "profilesImportButton",
                Kind = ButtonKind.Standard,
                Font = Typography.Get(9.5f, Typography.Weight.Semibold),
                Size = new Size(Draw.SI(170), Draw.SI(38))
            };
            _profilesImportCard.Controls.Add(_profilesImportButton);
            _profilesImportButton.Click += (s, e) => ImportProfile();

            profilesTab.Layout += (s, e) => LayoutProfilesTab();
            profilesTab.SizeChanged += (s, e) => LayoutProfilesTab();
            profilesTab.Scroll += (s, e) => LayoutProfilesTab();
            // Initial strings/layout are refreshed once all modern tabs have been
            // created by InitModernTabs(). Avoid updating the native tab item while
            // the rest of the tab collection is still being initialized.
        }

        void RefreshProfilesStrings()
        {
            if (profilesTab == null) return;

            profilesTab.Text = T("profilesTab", "Profiles");
            _profilesHeading.Text = T("profilesTitle", "Configuration profiles");
            _profilesIntro.Text = T("profilesIntro", "Export your Windows tweak selections to a portable profile, or import a profile and apply it on this PC. Optimizer app preferences and personal paths are not included.");
            _profilesExportTitle.Text = T("profilesExportTitle", "Export current configuration");
            _profilesExportDescription.Text = T("profilesExportDescription", "Save the current Windows tweak selections to a portable Optimizer profile.");
            _profilesExportButton.Text = T("profilesExportButton", "Export profile");
            _profilesNameLabel.Text = T("startupItemName", "Name");
            _profilesName.AccessibleName = _profilesNameLabel.Text;
            _profilesName.AccessibleDescription = _profilesExportDescription.Text;
            _profilesImportTitle.Text = T("profilesImportTitle", "Import and apply a profile");
            _profilesImportDescription.Text = T("profilesImportDescription", "Import a profile from a file and apply its Windows tweaks. Profiles can change services, registry settings and Windows components. Only import profiles from sources you trust.");
            _profilesImportButton.Text = T("profilesImportButton", "Import profile");

            bool supported = Utilities.CurrentWindowsVersion != WindowsVersion.Unsupported;
            _profilesExportButton.Enabled = supported;
            _profilesImportButton.Enabled = supported;
            if (_profilesPreview != null) _profilesPreview.RefreshStrings();
            LayoutProfilesTab();
        }

        void LayoutProfilesTab()
        {
            if (_profilesLayingOut || profilesTab == null || _profilesHeading == null) return;
            Size area = profilesTab.ClientSize;
            if (area.Width <= 0 || area.Height <= 0) return;

            _profilesLayingOut = true;
            profilesTab.SuspendLayout();
            try
            {
                int margin = Draw.SI(22);
                int gap = Draw.SI(18);
                int inner = Math.Max(Draw.SI(260), area.Width - margin * 2);
                int top = margin + profilesTab.AutoScrollPosition.Y;

                int headingHeight = Math.Max(Draw.SI(28), WrapHeight(_profilesHeading, _profilesHeading.Text, inner));
                Place(_profilesHeading, margin, top, inner, headingHeight);
                top += headingHeight + Draw.SI(5);

                int introHeight = WrapHeight(_profilesIntro, _profilesIntro.Text, inner);
                Place(_profilesIntro, margin, top, inner, introHeight);
                top += introHeight + Draw.SI(20);

                int cardHeight;
                if (inner >= Draw.SI(820))
                {
                    int cardWidth = (inner - gap) / 2;
                    cardHeight = MeasureProfileCard(_profilesExportTitle, _profilesExportDescription, cardWidth, true);
                    cardHeight = Math.Max(cardHeight, MeasureProfileCard(_profilesImportTitle, _profilesImportDescription, cardWidth));
                    Place(_profilesExportCard, margin, top, cardWidth, cardHeight);
                    Place(_profilesImportCard, margin + cardWidth + gap, top, cardWidth, cardHeight);
                    LayoutProfileCard(_profilesExportCard, _profilesExportTitle, _profilesExportDescription, _profilesExportButton, cardWidth, cardHeight, _profilesNameLabel, _profilesName);
                    LayoutProfileCard(_profilesImportCard, _profilesImportTitle, _profilesImportDescription, _profilesImportButton, cardWidth, cardHeight);
                    top += cardHeight;
                }
                else
                {
                    cardHeight = MeasureProfileCard(_profilesExportTitle, _profilesExportDescription, inner, true);
                    Place(_profilesExportCard, margin, top, inner, cardHeight);
                    LayoutProfileCard(_profilesExportCard, _profilesExportTitle, _profilesExportDescription, _profilesExportButton, inner, cardHeight, _profilesNameLabel, _profilesName);
                    top += cardHeight + gap;

                    cardHeight = MeasureProfileCard(_profilesImportTitle, _profilesImportDescription, inner);
                    Place(_profilesImportCard, margin, top, inner, cardHeight);
                    LayoutProfileCard(_profilesImportCard, _profilesImportTitle, _profilesImportDescription, _profilesImportButton, inner, cardHeight);
                    top += cardHeight;
                }

                if (_profilesPreview != null && !_profilesPreview.IsDisposed)
                {
                    top += Draw.SI(22);
                    int previewHeight = Draw.SI(760);
                    Place(_profilesPreview, margin, top, inner, previewHeight);
                    top += previewHeight;
                }

                Size min = new Size(0, top - profilesTab.AutoScrollPosition.Y + margin);
                if (profilesTab.AutoScrollMinSize != min) profilesTab.AutoScrollMinSize = min;
            }
            finally
            {
                profilesTab.ResumeLayout(false);
                _profilesLayingOut = false;
            }
        }

        int MeasureProfileCard(FluentLabel title, FluentLabel description, int width, bool includeName = false)
        {
            int padding = Draw.SI(18);
            int contentWidth = Math.Max(Draw.SI(160), width - padding * 2);
            int titleHeight = WrapHeight(title, title.Text, contentWidth);
            int descriptionHeight = WrapHeight(description, description.Text, contentWidth);
            int nameHeight = includeName ? Draw.SI(12) + Draw.SI(18) + Draw.SI(5) + Draw.SI(34) : 0;
            return padding * 2 + titleHeight + Draw.SI(8) + descriptionHeight + Draw.SI(18) + nameHeight + Draw.SI(38);
        }

        void LayoutProfileCard(CardPanel card, FluentLabel title, FluentLabel description, FluentButton button, int width, int height,
            FluentLabel nameLabel = null, TextBox nameTextBox = null)
        {
            int padding = Draw.SI(18);
            int contentWidth = Math.Max(Draw.SI(160), width - padding * 2);
            int y = padding;
            int titleHeight = WrapHeight(title, title.Text, contentWidth);
            Place(title, padding, y, contentWidth, titleHeight);
            y += titleHeight + Draw.SI(8);

            int descriptionHeight = WrapHeight(description, description.Text, contentWidth);
            Place(description, padding, y, contentWidth, descriptionHeight);
            y += descriptionHeight + Draw.SI(nameLabel == null ? 0 : 12);

            if (nameLabel != null && nameTextBox != null)
            {
                int labelHeight = Math.Max(Draw.SI(18), WrapHeight(nameLabel, nameLabel.Text, contentWidth));
                Place(nameLabel, padding, y, contentWidth, labelHeight);
                y += labelHeight + Draw.SI(5);
                Place(nameTextBox, padding, y, contentWidth, Draw.SI(34));
            }

            int buttonHeight = Draw.SI(38);
            int buttonWidth = Math.Min(contentWidth, Draw.SI(190));
            Place(button, padding, height - padding - buttonHeight, buttonWidth, buttonHeight);
        }

        void ExportProfile(IWin32Window owner = null)
        {
            IWin32Window dialogOwner = owner ?? (IWin32Window)this;
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = T("profilesExportTitle", "Export current configuration");
                dialog.Filter = T("profilesFileFilter", "Optimizer profile") + " (*.optimizer-profile.json)|*.optimizer-profile.json|" +
                    T("profilesJsonFilter", "JSON file") + " (*.json)|*.json";
                dialog.DefaultExt = "optimizer-profile.json";
                dialog.AddExtension = true;
                dialog.SupportMultiDottedExtensions = true;
                dialog.OverwritePrompt = true;
                dialog.CheckPathExists = true;
                dialog.RestoreDirectory = true;
                // The profile name is entered directly in the Profiles tab. The Save
                // dialog is still used only to choose the destination and can override
                // the filename; the profile's internal name is kept in sync with it.
                string suggestedName = NormalizeProfileName(_profilesName.Text);
                if (string.IsNullOrWhiteSpace(suggestedName))
                    suggestedName = "Optimizer-Profile-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                _profilesName.Text = suggestedName;
                dialog.FileName = suggestedName + ".optimizer-profile.json";

                if (dialog.ShowDialog(dialogOwner) != DialogResult.OK) return;

                try
                {
                    string fileName = Path.GetFileName(dialog.FileName);
                    const string suffix = ".optimizer-profile.json";
                    string profileName = fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                        ? fileName.Substring(0, fileName.Length - suffix.Length)
                        : Path.GetFileNameWithoutExtension(fileName);
                    profileName = NormalizeProfileName(profileName);
                    if (string.IsNullOrWhiteSpace(profileName))
                        profileName = "Optimizer-Profile-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                    _profilesName.Text = profileName;

                    OptimizerProfile profile = ProfileHelper.CreateCurrent(profileName);
                    ProfileHelper.Save(dialog.FileName, profile);
                    FluentMessageBox.Show(dialogOwner,
                        string.Format(T("profilesExportSuccess", "Profile exported successfully:\n{0}"), dialog.FileName),
                        "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    Logger.LogError("MainForm.ExportProfile", ex.Message, ex.StackTrace);
                    FluentMessageBox.Show(dialogOwner,
                        string.Format(T("profilesExportError", "Optimizer could not export the profile.\n\nDetails: {0}"), ex.Message),
                        "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        static string NormalizeProfileName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;

            StringBuilder result = new StringBuilder(value.Length);
            const string invalidWindowsFileNameChars = "<>:\"/\\|?*";
            foreach (char character in value.Trim())
            {
                if (character < 32 || invalidWindowsFileNameChars.IndexOf(character) >= 0)
                    result.Append('-');
                else
                    result.Append(character);
            }

            string normalized = result.ToString().Trim().TrimEnd('.', ' ');
            if (normalized.Length > 100) normalized = normalized.Substring(0, 100).TrimEnd('.', ' ');
            if (normalized.Length == 0) return string.Empty;

            // Windows reserves DOS device names even when an extension is present.
            string deviceName = normalized.Split('.')[0];
            bool reservedDevice = deviceName.Equals("CON", StringComparison.OrdinalIgnoreCase)
                || deviceName.Equals("PRN", StringComparison.OrdinalIgnoreCase)
                || deviceName.Equals("AUX", StringComparison.OrdinalIgnoreCase)
                || deviceName.Equals("NUL", StringComparison.OrdinalIgnoreCase)
                || deviceName.Equals("CONIN$", StringComparison.OrdinalIgnoreCase)
                || deviceName.Equals("CONOUT$", StringComparison.OrdinalIgnoreCase)
                || (deviceName.Length == 4
                    && (deviceName.StartsWith("COM", StringComparison.OrdinalIgnoreCase)
                        || deviceName.StartsWith("LPT", StringComparison.OrdinalIgnoreCase))
                    && deviceName[3] >= '1' && deviceName[3] <= '9');
            return reservedDevice ? "_" + normalized : normalized;
        }

        void ImportProfile()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = T("profilesImportTitle", "Import and apply a profile");
                dialog.Filter = T("profilesFileFilter", "Optimizer profile") + " (*.optimizer-profile.json)|*.optimizer-profile.json|" +
                    T("profilesJsonFilter", "JSON file") + " (*.json)|*.json";
                dialog.CheckFileExists = true;
                dialog.CheckPathExists = true;
                dialog.Multiselect = false;
                dialog.RestoreDirectory = true;

                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                OptimizerProfile profile;
                try
                {
                    profile = ProfileHelper.Load(dialog.FileName);
                }
                catch (InvalidDataException ex)
                {
                    Logger.LogError("MainForm.ImportProfile.Load", ex.Message, ex.StackTrace);
                    FluentMessageBox.Show(this, T("profilesInvalid", "The selected file is not a valid or supported Optimizer profile."),
                        "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                catch (JsonException ex)
                {
                    Logger.LogError("MainForm.ImportProfile.Parse", ex.Message, ex.StackTrace);
                    FluentMessageBox.Show(this, T("profilesInvalid", "The selected file is not a valid or supported Optimizer profile."),
                        "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                catch (Exception ex)
                {
                    Logger.LogError("MainForm.ImportProfile.Load", ex.Message, ex.StackTrace);
                    FluentMessageBox.Show(this,
                        string.Format(T("profilesLoadError", "Optimizer could not read the selected profile.\n\nDetails: {0}"), ex.Message),
                        "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                ProfileApplyPlan plan;
                try
                {
                    plan = ProfileHelper.CreateApplyPlan(profile, Utilities.CurrentWindowsVersion, Program.UNSAFE_MODE);
                }
                catch (Exception ex)
                {
                    Logger.LogError("MainForm.ImportProfile.Preview", ex.Message, ex.StackTrace);
                    FluentMessageBox.Show(this,
                        string.Format(T("profilesLoadError", "Optimizer could not prepare the profile preview.\n\nDetails: {0}"), ex.Message),
                        "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                ShowProfilePreview(profile, plan);
            }
        }

        void ShowProfilePreview(OptimizerProfile profile, ProfileApplyPlan plan)
        {
            ClearProfilePreview(false);

            _profilesPreview = new ProfilePreviewControl(
                plan,
                applyDisabledSettings => ProfileHelper.CreateApplyPlan(
                    profile,
                    Utilities.CurrentWindowsVersion,
                    Program.UNSAFE_MODE,
                    applyDisabledSettings ? ProfileImportMode.Synchronize : ProfileImportMode.EnableOnly),
                (key, fallback) => T(key, fallback))
            {
                Name = "profileImportPreview"
            };
            _profilesPreview.ExportCurrentRequested += (s, e) => ExportProfile(this);
            _profilesPreview.CancelRequested += (s, e) => ClearProfilePreview();
            _profilesPreview.ApplyRequested += (s, e) => ApplyProfilePreview();
            profilesTab.Controls.Add(_profilesPreview);

            LayoutProfilesTab();
            profilesTab.ScrollControlIntoView(_profilesPreview);
        }

        void ClearProfilePreview(bool resetScroll = true)
        {
            if (_profilesPreview == null) return;

            ProfilePreviewControl preview = _profilesPreview;
            _profilesPreview = null;
            profilesTab.Controls.Remove(preview);
            preview.Dispose();

            if (resetScroll) profilesTab.AutoScrollPosition = Point.Empty;
            LayoutProfilesTab();
        }

        void ApplyProfilePreview()
        {
            ProfilePreviewControl preview = _profilesPreview;
            if (preview == null || preview.IsDisposed || preview.SelectedPlan == null) return;

            ProfileApplyPlan plan = preview.SelectedPlan;
            preview.SetApplying(true);

            string backupPath;
            try
            {
                backupPath = ProfileHelper.BackupCurrentProfile();
            }
            catch (Exception ex)
            {
                Logger.LogError("MainForm.ImportProfile.Backup", ex.Message, ex.StackTrace);
                preview.SetApplying(false);
                FluentMessageBox.Show(this,
                    string.Format(T("profilesBackupError", "Optimizer could not back up the current configuration. No profile changes were applied.\n\nDetails: {0}"), ex.Message),
                    "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            try
            {
                ProfileHelper.Apply(plan);
                RefreshProfileToggleStates();
                ClearProfilePreview();
                ShowRestartNeeded();
                FluentMessageBox.Show(this,
                    string.Format(T("profilesImportSuccess", "Profile \"{0}\" was imported and applied. Some changes may require a restart."), plan.ProfileName),
                    "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Logger.LogError("MainForm.ImportProfile.Apply", ex.Message, ex.StackTrace);
                RefreshProfileToggleStates();
                ClearProfilePreview();
                ShowRestartNeeded();
                FluentMessageBox.Show(this,
                    string.Format(T("profilesImportError", "Optimizer could not finish applying the profile. Some system changes may already have been applied. Your previous profile backup is available at:\n{0}\n\nDetails: {1}"), backupPath, ex.Message),
                    "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void RefreshProfileToggleStates()
        {
            LoadUniversalToggleStates(true);

            switch (Utilities.CurrentWindowsVersion)
            {
                case WindowsVersion.Windows8:
                    LoadWindows8ToggleStates(true);
                    break;
                case WindowsVersion.Windows10:
                    LoadWindows10ToggleStates(true);
                    break;
                case WindowsVersion.Windows11:
                    LoadWindows10ToggleStates(true);
                    LoadWindows11ToggleStates(true);
                    break;
            }

            if (Program.UNSAFE_MODE)
                LoadAdvancedToggleStates(true);
        }
    }
}

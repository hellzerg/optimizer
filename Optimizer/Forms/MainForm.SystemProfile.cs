using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Optimizer {
    public sealed partial class MainForm {
        StackPanel _systemProfileSection;
        CardPanel _systemProfileCard;
        FluentLabel _systemProfileTitle;
        FluentLabel _systemProfileWindows;
        FluentLabel _systemProfileDevice;
        FluentLabel _systemProfileCpu;
        FluentLabel _systemProfileMemory;
        FluentLabel _systemProfileStatus;
        SystemProfileLegendBubble _systemProfileLegendSupported;
        SystemProfileLegendBubble _systemProfileLegendNotApplicable;
        SystemProfileLegendBubble _systemProfileLegendWarning;
        SystemProfileLegendBubble _systemProfileLegendUnknown;
        SystemProfileGlyphButton _systemProfileCopy;
        SystemProfileGlyphButton _systemProfileHardware;
        SystemProfileGlyphButton _systemProfileFaq;
        SystemProfile _systemProfile;
        bool _systemProfileLoading;
        bool _systemProfileCopyFailed;
        bool _systemProfileDetectionFailed;
        bool _systemProfileLayingOut;
        bool _tweakCompatibilityControlsReady;
        readonly HashSet<string> _loggedTweakCompatibilityCoverageIssues = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void InitSystemProfileUi()
        {
            if (universalTab == null || universalTabLayout == null) return;

            // Keep the legacy tray-icon tweak unavailable until Windows 10 support is confirmed.
            ToggleCard allTrayIconsCard = Controls.Find("allTrayIconsSw", true).OfType<ToggleCard>().FirstOrDefault();
            if (allTrayIconsCard != null)
            {
                allTrayIconsCard.SetCompatibility(CompatibilityState.Unknown,
                    T("compatReasonWindows10Verification", "Windows 10 compatibility has not been confirmed. This setting remains disabled."),
                    requireSupported: true);
            }

            _systemProfileSection = new StackPanel
            {
                Dock = DockStyle.Top,
                Padding = new Padding(Draw.SI(12), Draw.SI(8), Draw.SI(12), Draw.SI(16)),
                Margin = Padding.Empty,
                AutoHeight = true
            };
            _systemProfileCard = NewCard(_systemProfileSection);
            _systemProfileCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _systemProfileCard.Margin = Padding.Empty;
            _systemProfileCard.Height = Draw.SI(220);

            _systemProfileTitle = NewLabel(_systemProfileCard, 11f, Typography.Weight.Semibold, LabelTone.Primary);
            _systemProfileWindows = CreateProfileLine();
            _systemProfileDevice = CreateProfileLine();
            _systemProfileCpu = CreateProfileLine();
            _systemProfileMemory = CreateProfileLine();
            _systemProfileStatus = CreateProfileLine();
            _systemProfileStatus.Visible = false;

            _systemProfileLegendSupported = CreateLegendItem(LabelTone.CompatibilitySupported);
            _systemProfileLegendNotApplicable = CreateLegendItem(LabelTone.NotApplicable);
            _systemProfileLegendWarning = CreateLegendItem(LabelTone.Warning);
            _systemProfileLegendUnknown = CreateLegendItem(LabelTone.Accent);

            _systemProfileCopy = new SystemProfileGlyphButton(SystemProfileGlyph.Copy)
            {
                Size = new Size(Draw.SI(28), Draw.SI(24))
            };
            _systemProfileHardware = new SystemProfileGlyphButton(SystemProfileGlyph.ChevronRight)
            {
                Size = new Size(Draw.SI(28), Draw.SI(24))
            };
            _systemProfileFaq = new SystemProfileGlyphButton(SystemProfileGlyph.Faq)
            {
                Size = new Size(Draw.SI(28), Draw.SI(24))
            };
            _systemProfileCard.Controls.Add(_systemProfileCopy);
            _systemProfileCard.Controls.Add(_systemProfileHardware);
            _systemProfileCard.Controls.Add(_systemProfileFaq);
            _systemProfileCopy.Click += (s, e) => CopySystemProfile();
            _systemProfileHardware.Click += (s, e) => NavigateToHardwareTab();
            _systemProfileFaq.Click += (s, e) => OpenSystemProfileFaq();

            _systemProfileCard.SizeChanged += (s, e) => LayoutSystemProfileCard();
            _systemProfileCard.Layout += (s, e) => LayoutSystemProfileCard();

            // Keep the machine summary in General; hardware details remain in their own tab.
            // WinForms lays out docked controls in reverse z-order. Keep the top-docked card
            // after the fill layout in the control collection so it reserves space above the
            // scrollable settings instead of overlapping and clipping the first row of toggles.
            _systemProfileSection.Dock = DockStyle.Top;
            universalTab.Controls.Add(_systemProfileSection);
            universalTab.Controls.SetChildIndex(_systemProfileSection, universalTab.Controls.Count - 1);

            ThemeManager.Apply(_systemProfileSection);
            _systemProfileCard.AccessibleRole = AccessibleRole.Grouping;
            _systemProfileCopy.AccessibleRole = AccessibleRole.PushButton;
            _systemProfileHardware.AccessibleRole = AccessibleRole.PushButton;
            _systemProfileFaq.AccessibleRole = AccessibleRole.PushButton;
            RefreshSystemProfileStrings();
            LoadSystemProfileAsync();
        }

        SystemProfileLegendBubble CreateLegendItem(LabelTone tone)
        {
            SystemProfileLegendBubble bubble = new SystemProfileLegendBubble(tone);
            _systemProfileCard.Controls.Add(bubble);
            return bubble;
        }

        FluentLabel CreateProfileLine()
        {
            FluentLabel label = NewLabel(_systemProfileCard, 9.5f, Typography.Weight.Regular, LabelTone.Secondary);
            label.AutoEllipsis = false;
            label.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            label.UseMnemonic = false;
            label.AccessibleRole = AccessibleRole.StaticText;
            return label;
        }

        void RefreshSystemProfileStrings()
        {
            if (_systemProfileTitle == null) return;

            _systemProfileTitle.Text = T("sysProfileTitle", "System profile");
            _systemProfileTitle.AccessibleName = _systemProfileTitle.Text;
            _systemProfileCard.AccessibleName = _systemProfileTitle.Text;
            _systemProfileCard.AccessibleDescription = _systemProfileTitle.Text;
            _systemProfileCopy.AccessibleName = T("btnCopyHW", "Copy") + " " + _systemProfileTitle.Text;
            _systemProfileCopy.AccessibleDescription = _systemProfileCopy.AccessibleName;
            _systemProfileHardware.AccessibleName = T("trayHW", "Hardware information");
            _systemProfileHardware.AccessibleDescription = _systemProfileHardware.AccessibleName;
            if (_modernTips != null) _modernTips.SetToolTip(_systemProfileHardware, _systemProfileHardware.AccessibleName);
            _systemProfileFaq.AccessibleName = T("faq", "FAQ");
            _systemProfileFaq.AccessibleDescription = _systemProfileFaq.AccessibleName;
            if (_modernTips != null) _modernTips.SetToolTip(_systemProfileFaq, _systemProfileFaq.AccessibleName);

            _systemProfileLegendSupported.Text = T("sysProfileSupported", "Supported");
            _systemProfileLegendSupported.Description = T("sysProfileSupportedMeaning", "The detected Windows version and hardware meet this setting’s requirements.");
            _systemProfileLegendNotApplicable.Text = T("sysProfileNotApplicable", "Not applicable");
            _systemProfileLegendNotApplicable.Description = T("sysProfileNotApplicableMeaning", "This setting does not apply to the detected Windows or hardware configuration.");
            _systemProfileLegendWarning.Text = T("compatStatusWarning", "Warning");
            _systemProfileLegendWarning.Description = T("sysProfileWarningMeaning", "This setting may have limitations or depend on additional system conditions.");
            _systemProfileLegendUnknown.Text = T("regUnknown", "Unable to inspect");
            _systemProfileLegendUnknown.Description = T("sysProfileUnknownMeaning", "Optimizer could not verify this setting with the available system information.");

            if (_systemProfileLoading)
            {
                _systemProfileStatus.Visible = true;
                SetSystemProfileLine(_systemProfileStatus, T("hwLoading", "Inspecting hardware…"));
                _systemProfileStatus.Tone = LabelTone.Secondary;
            }
            else if (_systemProfileDetectionFailed)
            {
                _systemProfileStatus.Visible = true;
                SetSystemProfileLine(_systemProfileStatus, T("regUnknown", "Unable to inspect"));
                _systemProfileStatus.Tone = LabelTone.Accent;
            }
            else if (_systemProfileCopyFailed)
            {
                _systemProfileStatus.Visible = true;
                SetSystemProfileLine(_systemProfileStatus, T("sysProfileCopyFailed", "Could not copy system information to the clipboard."));
                _systemProfileStatus.Tone = LabelTone.Danger;
            }
            RenderSystemProfile();
            LayoutSystemProfileCard();
        }

        async void LoadSystemProfileAsync()
        {
            if (_systemProfileLoading || IsDisposed) return;

            _systemProfileLoading = true;
            _systemProfileCopyFailed = false;
            _systemProfileDetectionFailed = false;
            if (_systemProfileCopy != null) _systemProfileCopy.Enabled = false;
            if (_systemProfileStatus != null)
            {
                _systemProfileStatus.Visible = true;
                SetSystemProfileLine(_systemProfileStatus, T("hwLoading", "Inspecting hardware…"));
                _systemProfileStatus.Tone = LabelTone.Secondary;
            }
            LayoutSystemProfileCard();

            try
            {
                SystemProfile profile = await Task.Run(() => SystemProfileDetector.Detect());
                if (IsDisposed || Disposing) return;
                _systemProfile = profile;
                _systemProfileDetectionFailed = false;
                RenderSystemProfile();
            }
            catch (Exception ex)
            {
                Logger.LogError("MainForm.LoadSystemProfile", ex.Message, ex.StackTrace);
                if (!IsDisposed && !Disposing)
                {
                    _systemProfile = null;
                    _systemProfileDetectionFailed = true;
                    _systemProfileStatus.Visible = true;
                    SetSystemProfileLine(_systemProfileStatus, T("regUnknown", "Unable to inspect"));
                    _systemProfileStatus.Tone = LabelTone.Accent;
                    RenderSystemProfile();
                }
            }
            finally
            {
                _systemProfileLoading = false;
                if (!IsDisposed && !Disposing)
                {
                    if (_systemProfileCopy != null) _systemProfileCopy.Enabled = _systemProfile != null;
                    if (_systemProfileStatus != null && _systemProfile != null) _systemProfileStatus.Visible = false;
                    LayoutSystemProfileCard();
                }
            }
        }

        void RenderSystemProfile()
        {
            if (_systemProfileWindows == null) return;
            if (_systemProfile == null)
            {
                string unavailable = T("regUnknown", "Unable to inspect");
                SetSystemProfileLine(_systemProfileWindows, T("os", "Operating System") + ": " + unavailable);
                SetSystemProfileLine(_systemProfileDevice, T("sysProfileDevice", "Device") + ": " + unavailable);
                SetSystemProfileLine(_systemProfileCpu, T("cpu", "Processor") + ": " + unavailable);
                SetSystemProfileLine(_systemProfileMemory, T("ram", "Memory") + ": " + unavailable);
                _systemProfileCopy.Enabled = false;
                RefreshTweakCompatibility(null);
                LayoutSystemProfileCard();
                return;
            }

            WindowsIdentityInfo windows = _systemProfile.Windows;
            string unknown = T("regUnknown", "Unable to inspect");
            string os = windows == null || !windows.IsKnown || string.IsNullOrWhiteSpace(windows.ProductName)
                ? unknown : windows.ProductName;
            if (windows != null && !string.IsNullOrWhiteSpace(windows.DisplayVersion))
                os += " · " + windows.DisplayVersion;
            if (windows != null && !string.IsNullOrWhiteSpace(windows.BuildDisplay))
                os += " · " + windows.BuildDisplay;
            if (windows != null && !string.IsNullOrWhiteSpace(windows.Architecture))
                os += " · " + windows.Architecture;
            SetSystemProfileLine(_systemProfileWindows, T("os", "Operating System") + ": " + os);

            string device = GetDeviceTypeText(_systemProfile.DeviceType);
            string deviceDetails = JoinHardwareDetails(_systemProfile.DeviceManufacturer, _systemProfile.DeviceModel);
            if (!string.IsNullOrWhiteSpace(deviceDetails)) device += " · " + deviceDetails;
            SetSystemProfileLine(_systemProfileDevice, T("sysProfileDevice", "Device") + ": " + device);

            string cpuName = string.IsNullOrWhiteSpace(_systemProfile.CpuName) ? unknown : _systemProfile.CpuName;
            if (_systemProfile.CpuCores.HasValue || _systemProfile.CpuThreads.HasValue)
            {
                string cores = _systemProfile.CpuCores.HasValue ? _systemProfile.CpuCores.Value.ToString(CultureInfo.CurrentCulture) : unknown;
                string threads = _systemProfile.CpuThreads.HasValue ? _systemProfile.CpuThreads.Value.ToString(CultureInfo.CurrentCulture) : unknown;
                cpuName += " · " + string.Format(CultureInfo.CurrentCulture,
                    T("sysProfileCpuDetails", "{0} cores · {1} threads"), cores, threads);
            }
            SetSystemProfileLine(_systemProfileCpu, T("cpu", "Processors") + ": " + cpuName);

            string installed = FormatMemory(_systemProfile.InstalledMemoryBytes, unknown);
            string usable = FormatMemory(_systemProfile.UsableMemoryBytes, unknown);
            string available = FormatMemory(_systemProfile.AvailableMemoryBytes, unknown);
            string memory = string.Format(CultureInfo.CurrentCulture,
                T("sysProfileRamDetails", "{0} installed · {1} usable · {2} available"), installed, usable, available);
            SetSystemProfileLine(_systemProfileMemory, T("ram", "Memory") + ": " + memory);

            _systemProfileCopy.Enabled = true;
            RefreshTweakCompatibility(_systemProfile);
            LayoutSystemProfileCard();
        }

        void InitializeTweakCompatibilityCoverage()
        {
            _tweakCompatibilityControlsReady = true;
            RefreshTweakCompatibility(_systemProfile);
        }

        void RefreshTweakCompatibility(SystemProfile profile)
        {
            Dictionary<string, ToggleCard> cards = GetTweakCompatibilityCards();
            HashSet<string> registeredNames = new HashSet<string>(TweakCompatibility.GetSettingNames(), StringComparer.OrdinalIgnoreCase);

            foreach (string settingName in registeredNames)
            {
                ToggleCard card;
                if (!cards.TryGetValue(settingName, out card) || card == null || card.IsDisposed)
                {
                    if (_tweakCompatibilityControlsReady)
                        LogTweakCompatibilityCoverageIssueOnce("missing-card:" + settingName,
                            "TweakCompatibility has a rule for a visible tweak control that could not be found: " + settingName);
                    continue;
                }

                TweakCompatibilityResult result = TweakCompatibility.Evaluate(settingName, profile);
                bool requireSupported = string.Equals(settingName, "allTrayIconsSw", StringComparison.OrdinalIgnoreCase);
                card.SetCompatibility(result.State, GetTweakCompatibilityExplanation(result), requireSupported: requireSupported);
            }

            foreach (KeyValuePair<string, ToggleCard> entry in cards)
            {
                if (registeredNames.Contains(entry.Key)) continue;

                string explanation = GetCompatibilityUiText("compatReasonMissingRule",
                    "Optimizer has no compatibility rule registered for this tweak, so compatibility cannot be verified.");
                entry.Value.SetCompatibility(CompatibilityState.Unknown, explanation);
                if (_tweakCompatibilityControlsReady)
                    LogTweakCompatibilityCoverageIssueOnce("missing-rule:" + entry.Key,
                        "A ToggleCard that represents a Windows tweak has no TweakCompatibility rule: " + entry.Key);
            }
        }

        Dictionary<string, ToggleCard> GetTweakCompatibilityCards()
        {
            Dictionary<string, ToggleCard> cards = new Dictionary<string, ToggleCard>(StringComparer.OrdinalIgnoreCase);
            FieldInfo[] fields = typeof(MainForm).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            foreach (FieldInfo field in fields)
            {
                if (!typeof(ToggleCard).IsAssignableFrom(field.FieldType)) continue;

                ToggleCard card = field.GetValue(this) as ToggleCard;
                if (card == null || card.IsDisposed || string.IsNullOrWhiteSpace(card.Name)) continue;

                bool isPersistedTweak = card.Name.EndsWith("Sw", StringComparison.OrdinalIgnoreCase);
                bool isDynamicSystemTweak = string.Equals(card.Name, "svcHostSplittingToggle", StringComparison.OrdinalIgnoreCase);
                if (!isPersistedTweak && !isDynamicSystemTweak) continue;

                if (cards.ContainsKey(card.Name))
                {
                    if (!ReferenceEquals(cards[card.Name], card) && _tweakCompatibilityControlsReady)
                        LogTweakCompatibilityCoverageIssueOnce("duplicate-card:" + card.Name,
                            "Multiple ToggleCard instances share the same tweak identity: " + card.Name);
                    continue;
                }

                cards.Add(card.Name, card);
            }
            return cards;
        }

        string GetTweakCompatibilityExplanation(TweakCompatibilityResult result)
        {
            if (result != null)
            {
                string reasonText = GetTweakCompatibilityReasonText(result);
                if (!string.IsNullOrWhiteSpace(reasonText)) return reasonText;

                switch (result.State)
                {
                    case CompatibilityState.Supported:
                        return T("sysProfileSupportedMeaning", "The detected Windows version and hardware meet this setting's requirements.");
                    case CompatibilityState.NotApplicable:
                        return T("sysProfileNotApplicableMeaning", "This setting does not apply to the detected Windows or hardware configuration.");
                    case CompatibilityState.Warning:
                        return T("sysProfileWarningMeaning", "This setting may have limitations or depend on additional system conditions.");
                    default:
                        return T("sysProfileUnknownMeaning", "Optimizer could not verify this setting with the available system information.");
                }
            }

            return T("sysProfileUnknownMeaning", "Optimizer could not verify this setting with the available system information.");
        }

        string GetTweakCompatibilityReasonText(TweakCompatibilityResult result)
        {
            switch (result.Reason)
            {
                case TweakCompatibilityReason.None:
                    return null;
                case TweakCompatibilityReason.WindowsVersion:
                    return GetCompatibilityUiText("compatReasonWindowsVersion",
                        "This setting does not apply to the detected Windows version.");
                case TweakCompatibilityReason.Windows10Only:
                    return GetCompatibilityUiText("compatReasonWindows10Only",
                        "Requires Windows 10. This tweak is not supported on Windows 11.");
                case TweakCompatibilityReason.Windows10Or11:
                    return GetCompatibilityUiText("compatReasonWindows10Or11", "Requires Windows 10 or Windows 11.");
                case TweakCompatibilityReason.Windows11:
                    return GetCompatibilityUiText("compatReasonWindows11", "Requires Windows 11.");
                case TweakCompatibilityReason.MinimumBuild:
                    if (!result.MinimumBuild.HasValue) return GetCompatibilityUiText("compatReasonWindowsVersion",
                        "This setting does not apply to the detected Windows version.");
                    return string.Format(CultureInfo.CurrentCulture,
                        GetCompatibilityUiText("compatReasonMinimumBuild", "Requires Windows build {0} or later."),
                        result.MinimumBuild.Value);
                case TweakCompatibilityReason.Hardware:
                    return GetCompatibilityUiText("compatReasonHardware", "A required hardware capability was not detected.");
                case TweakCompatibilityReason.Component:
                    if (string.IsNullOrWhiteSpace(result.ComponentName))
                        return GetCompatibilityUiText("compatReasonHardware", "A required hardware capability was not detected.");
                    return string.Format(CultureInfo.CurrentCulture,
                        GetCompatibilityUiText("compatReasonComponent", "A required Windows component or service was not detected: {0}."),
                        result.ComponentName);
                case TweakCompatibilityReason.GraphicsDriver:
                    return GetCompatibilityUiText("compatReasonGraphicsDriver",
                        "A graphics adapter was detected, but its driver compatibility could not be verified. Support depends on a compatible WDDM driver.");
                case TweakCompatibilityReason.WindowsEdition:
                    return GetCompatibilityUiText("compatReasonWindowsEdition",
                        "This setting does not apply to the detected Windows edition.");
                case TweakCompatibilityReason.InsufficientMemory:
                    return GetCompatibilityUiText("compatReasonInsufficientMemory",
                        "Requires more than 3.5 GiB of physical RAM. Windows does not enable service-host splitting at or below this threshold.");
                default:
                    return null;
            }
        }

        static string GetCompatibilityUiText(string key, string fallback)
        {
            string existingTranslation = T(key, null);
            if (!string.IsNullOrWhiteSpace(existingTranslation)) return existingTranslation;

            LanguageCode language = OptionsHelper.CurrentOptions == null
                ? LanguageCode.EN
                : OptionsHelper.CurrentOptions.LanguageCode;
            return TweakCompatibilityText.Get(language, key, fallback);
        }

        void LogTweakCompatibilityCoverageIssueOnce(string issueKey, string message)
        {
            if (!_loggedTweakCompatibilityCoverageIssues.Add(issueKey)) return;
            Logger.LogWarning("MainForm.RefreshTweakCompatibility", message);
        }

        static void SetSystemProfileLine(FluentLabel label, string value)
        {
            label.Text = value ?? string.Empty;
            label.AccessibleName = label.Text;
            label.AccessibleDescription = label.Text;
            label.AccessibleRole = AccessibleRole.StaticText;
        }

        string GetDeviceTypeText(DeviceFormFactor deviceType)
        {
            switch (deviceType)
            {
                case DeviceFormFactor.Desktop: return T("sysProfileDesktop", "Desktop");
                case DeviceFormFactor.Laptop: return T("sysProfileLaptop", "Laptop");
                case DeviceFormFactor.Mobile: return T("sysProfileMobile", "Mobile device");
                case DeviceFormFactor.Tablet: return T("sysProfileTablet", "Tablet / convertible");
                case DeviceFormFactor.Workstation: return T("sysProfileWorkstation", "Workstation");
                case DeviceFormFactor.Server: return T("sysProfileServer", "Server");
                case DeviceFormFactor.Appliance: return T("sysProfileAppliance", "Appliance");
                case DeviceFormFactor.VirtualMachine: return T("sysProfileVirtualMachine", "Virtual machine");
                default: return T("regUnknown", "Unable to inspect");
            }
        }

        static string JoinHardwareDetails(string manufacturer, string model)
        {
            if (string.IsNullOrWhiteSpace(manufacturer)) return model ?? string.Empty;
            if (string.IsNullOrWhiteSpace(model)) return manufacturer;
            if (string.Equals(manufacturer, model, StringComparison.OrdinalIgnoreCase)) return manufacturer;
            return manufacturer + " " + model;
        }

        static string FormatMemory(ulong? bytes, string unknown)
        {
            if (!bytes.HasValue) return unknown;
            double gibibytes = bytes.Value / (1024d * 1024d * 1024d);
            return gibibytes.ToString("0.##", CultureInfo.CurrentCulture) + " GiB";
        }

        void LayoutSystemProfileCard()
        {
            if (_systemProfileCard == null || _systemProfileCard.IsDisposed || _systemProfileLayingOut) return;
            _systemProfileLayingOut = true;
            try
            {
                int padding = Draw.SI(12);
                int innerWidth = Math.Max(1, _systemProfileCard.ClientSize.Width - padding * 2);
                int gap = Draw.SI(5);
                int actionWidth = Draw.SI(28);
                int actionGap = Draw.SI(3);
                int titleGap = Draw.SI(8);
                int titleWidth = Math.Max(Draw.SI(100), innerWidth - actionWidth * 3 - actionGap * 2 - titleGap);
                Place(_systemProfileTitle, padding, padding, titleWidth, Draw.SI(22));
                Place(_systemProfileCopy, padding + innerWidth - actionWidth, padding, actionWidth, Draw.SI(24));
                Place(_systemProfileHardware, padding + innerWidth - actionWidth * 2 - actionGap, padding, actionWidth, Draw.SI(24));
                Place(_systemProfileFaq, padding + innerWidth - actionWidth * 3 - actionGap * 2, padding, actionWidth, Draw.SI(24));

                int y = padding + Draw.SI(29);
                LayoutSystemProfileLines(padding, innerWidth, ref y);
                LayoutCompatibilityLegend(padding, innerWidth, gap, ref y);

                if (LayoutUtil.IsShown(_systemProfileStatus))
                {
                    int statusHeight = MeasureProfileLine(_systemProfileStatus, innerWidth);
                    Place(_systemProfileStatus, padding, y, innerWidth, statusHeight);
                    y += statusHeight + gap;
                }

                int requiredHeight = y - gap + padding;
                if (_systemProfileCard.Height != requiredHeight)
                    _systemProfileCard.Height = requiredHeight;
                if (_systemProfileSection != null) _systemProfileSection.PerformLayout();
            }
            finally
            {
                _systemProfileLayingOut = false;
            }
        }

        void LayoutSystemProfileLines(int padding, int innerWidth, ref int y)
        {
            FluentLabel[] lines = {
                _systemProfileWindows, _systemProfileDevice, _systemProfileCpu,
                _systemProfileMemory
            };
            int gap = Draw.SI(5);

            // Use two columns on normal-width windows to keep the profile compact without
            // truncating long device or processor names. Fall back to one column when narrow.
            if (innerWidth >= Draw.SI(600))
            {
                int columnGap = Draw.SI(20);
                int columnWidth = Math.Max(1, (innerWidth - columnGap) / 2);
                for (int i = 0; i < lines.Length; i += 2)
                {
                    FluentLabel left = lines[i];
                    FluentLabel right = lines[i + 1];
                    int leftHeight = LayoutUtil.IsShown(left) ? MeasureProfileLine(left, columnWidth) : 0;
                    int rightHeight = LayoutUtil.IsShown(right) ? MeasureProfileLine(right, columnWidth) : 0;
                    int rowHeight = Math.Max(leftHeight, rightHeight);

                    if (leftHeight > 0) Place(left, padding, y, columnWidth, rowHeight);
                    if (rightHeight > 0) Place(right, padding + columnWidth + columnGap, y, columnWidth, rowHeight);
                    if (rowHeight > 0) y += rowHeight + gap;
                }
                return;
            }

            foreach (FluentLabel line in lines)
            {
                if (!LayoutUtil.IsShown(line)) continue;
                int height = MeasureProfileLine(line, innerWidth);
                Place(line, padding, y, innerWidth, height);
                y += height + gap;
            }
        }

        static int MeasureProfileLine(FluentLabel line, int width)
        {
            int measured = TextRenderer.MeasureText(line.Text, line.Font,
                new Size(Math.Max(1, width), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Draw.SI(2);
            return Math.Max(Draw.SI(18), measured);
        }

        void LayoutCompatibilityLegend(int padding, int innerWidth, int gap, ref int y)
        {
            SystemProfileLegendBubble[] items = {
                _systemProfileLegendSupported, _systemProfileLegendNotApplicable,
                _systemProfileLegendWarning, _systemProfileLegendUnknown
            };
            int x = padding;
            int right = padding + innerWidth;
            int rowY = y;
            int rowHeight = 0;
            int itemGap = Draw.SI(7);
            foreach (SystemProfileLegendBubble item in items)
            {
                Size preferred = item.GetPreferredSize(new Size(innerWidth, 0));
                int width = Math.Min(innerWidth, preferred.Width);
                int height = preferred.Height;
                if (x > padding && x + width > right)
                {
                    x = padding;
                    rowY += rowHeight + Draw.SI(2);
                    rowHeight = 0;
                }

                Place(item, x, rowY, width, height);
                rowHeight = Math.Max(rowHeight, height);
                x += width + itemGap;
            }

            y = rowY + rowHeight + gap;
        }

        void NavigateToHardwareTab()
        {
            if (tabCollection == null || indiciumTab == null || !tabCollection.TabPages.Contains(indiciumTab)) return;
            tabCollection.SelectedTab = indiciumTab;
        }

        void OpenSystemProfileFaq()
        {
            if (string.IsNullOrWhiteSpace(_faqSectionLink)) return;
            try
            {
                System.Diagnostics.Process.Start(_faqSectionLink);
            }
            catch (Exception ex)
            {
                Logger.LogError("MainForm.OpenSystemProfileFaq", ex.Message, ex.StackTrace);
            }
        }

        void CopySystemProfile()
        {
            if (_systemProfile == null) return;
            try
            {
                StringBuilder text = new StringBuilder();
                text.AppendLine(T("sysProfileTitle", "System profile"));
                text.AppendLine(_systemProfileWindows.Text);
                text.AppendLine(_systemProfileDevice.Text);
                text.AppendLine(_systemProfileCpu.Text);
                text.AppendLine(_systemProfileMemory.Text);
                Clipboard.SetText(text.ToString().Trim());
                _systemProfileCopyFailed = false;
                _systemProfileStatus.Visible = false;
                LayoutSystemProfileCard();
            }
            catch (Exception ex)
            {
                Logger.LogError("MainForm.CopySystemProfile", ex.Message, ex.StackTrace);
                _systemProfileCopyFailed = true;
                SetSystemProfileLine(_systemProfileStatus, T("sysProfileCopyFailed", "Could not copy system information to the clipboard."));
                _systemProfileStatus.Visible = true;
                _systemProfileStatus.Tone = LabelTone.Danger;
                LayoutSystemProfileCard();
            }
        }


        /// <summary>
        /// Compact, theme-aware status chip used only by the System Profile legend.
        /// Clicking a chip opens the existing themed TipBubble with its explanation.
        /// </summary>
        sealed class SystemProfileLegendBubble : Control, IThemeable {
            readonly LabelTone _tone;
            string _description = string.Empty;
            bool _hover;
            bool _pressed;

            public SystemProfileLegendBubble(LabelTone tone)
            {
                _tone = tone;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                Font = Typography.Get(8.5f, Typography.Weight.Semibold);
                AccessibleRole = AccessibleRole.PushButton;
                Cursor = Cursors.Hand;
                TabStop = true;
                Size = GetPreferredSize(Size.Empty);
            }

            public string Description
            {
                get { return _description; }
                set
                {
                    _description = value ?? string.Empty;
                    AccessibleDescription = _description;
                }
            }

            public void ApplyTheme(Palette palette)
            {
                Font = Typography.Get(8.5f, Typography.Weight.Semibold);
                BackColor = Parent != null ? Parent.BackColor : palette.Layer1;
                Invalidate();
            }

            public override Size GetPreferredSize(Size proposedSize)
            {
                Font font = Font ?? Typography.Get(8.5f, Typography.Weight.Semibold);
                int horizontalPadding = Draw.SI(36);
                int maxTextWidth = proposedSize.Width > 0
                    ? Math.Max(1, proposedSize.Width - horizontalPadding)
                    : int.MaxValue;
                TextFormatFlags measureFlags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                Size constraint = proposedSize.Width > 0 ? new Size(maxTextWidth, 0) : Size.Empty;
                Size textSize = TextRenderer.MeasureText(Text ?? string.Empty, font, constraint, measureFlags);
                int width = textSize.Width + horizontalPadding;
                if (proposedSize.Width > 0) width = Math.Min(width, proposedSize.Width);
                return new Size(width, Math.Max(Draw.SI(24), textSize.Height + Draw.SI(4)));
            }

            protected override void OnTextChanged(EventArgs e)
            {
                AccessibleName = Text;
                Invalidate();
                base.OnTextChanged(e);
            }

            protected override void OnParentChanged(EventArgs e)
            {
                base.OnParentChanged(e);
                if (Parent != null) BackColor = Parent.BackColor;
                Invalidate();
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                _hover = true;
                Invalidate();
                base.OnMouseEnter(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                _hover = false;
                _pressed = false;
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) _pressed = true;
                Invalidate();
                base.OnMouseDown(e);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                _pressed = false;
                Invalidate();
                base.OnMouseUp(e);
            }

            protected override void OnClick(EventArgs e)
            {
                if (!string.IsNullOrWhiteSpace(_description))
                    TipBubble.Toggle(this, Text, _description);
                base.OnClick(e);
            }

            protected override bool IsInputKey(Keys keyData)
            {
                Keys key = keyData & Keys.KeyCode;
                return key == Keys.Space || key == Keys.Enter || base.IsInputKey(keyData);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (!e.Handled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    if (!string.IsNullOrWhiteSpace(_description))
                        TipBubble.Toggle(this, Text, _description);
                }
                base.OnKeyDown(e);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                Color surface = Parent != null ? Parent.BackColor : ThemeManager.Current.Layer1;
                using (SolidBrush brush = new SolidBrush(surface))
                    e.Graphics.FillRectangle(brush, ClientRectangle);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Palette palette = ThemeManager.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                Color surface = Parent != null ? Parent.BackColor : palette.Layer1;
                Color toneColor = Tones.Of(_tone, palette);
                Color fillColor = ColorMath.Blend(surface, toneColor, palette.IsDark ? 0.20 : 0.11);
                if (_hover) fillColor = ColorMath.Blend(fillColor, toneColor, 0.18);
                if (_pressed) fillColor = ColorMath.Blend(fillColor, toneColor, 0.25);
                Color borderColor = ColorMath.Blend(fillColor, toneColor, _hover || _pressed ? 0.68 : 0.48);

                RectangleF bounds = new RectangleF(0.5f, 0.5f, Math.Max(0, Width - 1f), Math.Max(0, Height - 1f));
                using (GraphicsPath path = Draw.RoundedRect(bounds, bounds.Height / 2f))
                {
                    using (SolidBrush fill = new SolidBrush(fillColor)) g.FillPath(fill, path);
                    using (Pen border = new Pen(borderColor, Draw.S(0.8f))) g.DrawPath(border, path);
                }

                float dotSize = Draw.S(6f);
                float centerY = Height / 2f;
                bool rtl = RightToLeft == RightToLeft.Yes;
                float dotX = rtl ? Width - Draw.S(13f) - dotSize : Draw.S(9f);
                using (SolidBrush dot = new SolidBrush(toneColor))
                    g.FillEllipse(dot, dotX, centerY - dotSize / 2f, dotSize, dotSize);

                Rectangle textBounds = rtl
                    ? new Rectangle(Draw.SI(7), Draw.SI(1), Math.Max(1, Width - Draw.SI(36)), Math.Max(1, Height - Draw.SI(2)))
                    : new Rectangle(Draw.SI(23), Draw.SI(1), Math.Max(1, Width - Draw.SI(36)), Math.Max(1, Height - Draw.SI(2)));
                TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak |
                    TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
                    (rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left);
                TextRenderer.DrawText(g, Text, Font, textBounds, palette.TextPrimary, flags);
            }
        }

        enum SystemProfileGlyph { Copy, ChevronRight, Faq }

        /// <summary>Compact, theme-aware card action with a vector-drawn glyph.</summary>
        sealed class SystemProfileGlyphButton : Button, IThemeable {
            readonly SystemProfileGlyph _glyph;
            bool _hover;
            bool _pressed;

            public SystemProfileGlyphButton(SystemProfileGlyph glyph)
            {
                _glyph = glyph;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                UseVisualStyleBackColor = false;
                Padding = Padding.Empty;
                TabStop = true;
                Cursor = Cursors.Hand;
                Text = string.Empty;
            }

            public void ApplyTheme(Palette palette)
            {
                BackColor = Parent != null ? Parent.BackColor : palette.Layer1;
                Invalidate();
            }

            protected override void OnParentBackColorChanged(EventArgs e)
            {
                if (Parent != null) BackColor = Parent.BackColor;
                base.OnParentBackColorChanged(e);
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                _hover = true;
                Invalidate();
                base.OnMouseEnter(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                _hover = false;
                _pressed = false;
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) _pressed = true;
                Invalidate();
                base.OnMouseDown(e);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                _pressed = false;
                Invalidate();
                base.OnMouseUp(e);
            }

            protected override void OnEnabledChanged(EventArgs e)
            {
                Invalidate();
                base.OnEnabledChanged(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Palette palette = ThemeManager.Current;
                Graphics g = e.Graphics;
                Color surface = Parent != null ? Parent.BackColor : palette.Layer1;
                g.Clear(surface);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                if (_hover || _pressed)
                {
                    using (GraphicsPath background = Draw.RoundedRect(bounds, Draw.S(4f)))
                    using (SolidBrush fill = new SolidBrush(_pressed ? palette.ControlPressed : palette.ControlHover))
                        g.FillPath(fill, background);
                }

                Color glyphColor = !Enabled ? palette.TextDisabled : (_hover ? palette.TextPrimary : palette.TextSecondary);
                using (Pen glyphPen = new Pen(glyphColor, Draw.S(1.5f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    float cx = Width / 2f;
                    float cy = Height / 2f;
                    if (_glyph == SystemProfileGlyph.Copy)
                    {
                        RectangleF rear = new RectangleF(cx - Draw.S(1f), cy - Draw.S(7f), Draw.S(9f), Draw.S(11f));
                        RectangleF front = new RectangleF(cx - Draw.S(6f), cy - Draw.S(2f), Draw.S(9f), Draw.S(11f));

                        using (GraphicsPath rearPath = Draw.RoundedRect(rear, Draw.S(1.5f)))
                            g.DrawPath(glyphPen, rearPath);
                        using (GraphicsPath frontPath = Draw.RoundedRect(front, Draw.S(1.5f)))
                        {
                            Color buttonSurface = _pressed ? palette.ControlPressed : (_hover ? palette.ControlHover : surface);
                            using (SolidBrush cover = new SolidBrush(buttonSurface)) g.FillPath(cover, frontPath);
                            g.DrawPath(glyphPen, frontPath);
                        }
                    }
                    else if (_glyph == SystemProfileGlyph.ChevronRight)
                    {
                        float span = Draw.S(4.5f);
                        g.DrawLine(glyphPen, cx - span / 2f, cy - span, cx + span / 2f, cy);
                        g.DrawLine(glyphPen, cx + span / 2f, cy, cx - span / 2f, cy + span);
                    }
                    else
                    {
                        float radius = Draw.S(6.5f);
                        g.DrawEllipse(glyphPen, cx - radius, cy - radius, radius * 2f, radius * 2f);

                        using (GraphicsPath question = new GraphicsPath())
                        {
                            float side = Draw.S(2.3f);
                            question.AddBezier(cx - side, cy - Draw.S(1.8f),
                                cx - side, cy - Draw.S(4.1f),
                                cx + side, cy - Draw.S(4.1f),
                                cx + side, cy - Draw.S(1.8f));
                            question.AddBezier(cx + side, cy - Draw.S(1.8f),
                                cx + side, cy - Draw.S(0.4f),
                                cx, cy - Draw.S(0.2f),
                                cx, cy + Draw.S(1.5f));
                            g.DrawPath(glyphPen, question);
                        }

                        float dotSize = Draw.S(1.4f);
                        using (SolidBrush dot = new SolidBrush(glyphColor))
                            g.FillEllipse(dot, cx - dotSize / 2f, cy + Draw.S(3.0f), dotSize, dotSize);
                    }
                }

                if (Focused && ShowFocusCues)
                {
                    RectangleF focusBounds = new RectangleF(2f, 2f, Width - 4f, Height - 4f);
                    using (GraphicsPath focusPath = Draw.RoundedRect(focusBounds, Draw.S(3f)))
                    using (Pen focus = new Pen(palette.Accent, Draw.S(1f)))
                        g.DrawPath(focus, focusPath);
                }
            }
        }
    }
}

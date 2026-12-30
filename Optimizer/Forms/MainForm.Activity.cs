using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Optimizer {
    public sealed partial class MainForm {
        TabPage activityTab;
        ActivityHistoryControl _activityHistory;
        readonly Dictionary<ToggleCard, ActivityLogScope> _toggleActivityScopes = new Dictionary<ToggleCard, ActivityLogScope>();
        readonly Dictionary<ToggleCard, string> _toggleTweakIds = new Dictionary<ToggleCard, string>();
        readonly Dictionary<ToggleCard, Action<bool>> _toggleOptionSetters = new Dictionary<ToggleCard, Action<bool>>();
        bool _toggleActivityTrackingInitialized;

        void InitActivityUi()
        {
            activityTab = new TabPage
            {
                Name = "activityTab",
                Text = T("activityTab", "Activity Logs"),
                BackColor = optionsTab.BackColor,
                ForeColor = optionsTab.ForeColor,
                Padding = optionsTab.Padding,
                UseVisualStyleBackColor = false
            };

            Task.Run(() =>
            {
                ActivityLogService.GetRecords();
                ActivityLogService.ApplyRetentionPolicy();
            });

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

            tabCollection.TabPages.Add(activityTab);
            foreach (TabPage page in tail) tabCollection.TabPages.Add(page);

            _activityHistory = new ActivityHistoryControl
            {
                Name = "activityHistoryControl",
                Dock = DockStyle.Fill
            };
            _activityHistory.ActivityRestored += ActivityHistory_ActivityRestored;
            activityTab.Controls.Add(_activityHistory);
        }

        void RefreshActivityUiStrings()
        {
            if (activityTab == null) return;

            activityTab.Text = T("activityTab", "Activity Logs");
            if (_activityHistory != null)
            {
                _activityHistory.RefreshStrings(
                    T("activityHistoryTitle", "Activity Logs"),
                    T("activityHistoryIntro", "Review changes made by Optimizer, inspect affected Windows resources and restore recorded settings when it is safe."),
                    T("activitySearchHint", "Search activity, tweak or resource"),
                    T);
            }
        }

        void InitializeToggleActivityTracking()
        {
            if (_toggleActivityTrackingInitialized) return;
            _toggleActivityTrackingInitialized = true;

            RegisterToggleOptionMappings();
            foreach (ToggleCard toggle in EnumerateControls<ToggleCard>(tabCollection))
                RegisterToggleActivityTracking(toggle);
        }

        // Keep activity registration idempotent and reusable by Auditing. This also covers
        // controls added to a supported page after the initial form setup without creating
        // a second activity scope or duplicate event subscriptions.
        void RegisterToggleActivityTracking(ToggleCard toggle)
        {
            if (toggle == null || toggle.IsDisposed || _toggleTweakIds.ContainsKey(toggle)) return;

            TabPage page = FindContainingTab(toggle);
            if (page == null || IsExcludedActivityPage(toggle) ||
                string.Equals(toggle.Name, "hwDetailed", StringComparison.OrdinalIgnoreCase)) return;

            string category = page.Text;
            string categoryId = CreateStableSlug(page.Name);
            if (string.IsNullOrWhiteSpace(categoryId)) categoryId = CreateStableSlug(category);
            if (string.IsNullOrWhiteSpace(categoryId)) categoryId = "general";
            string controlId = CreateStableSlug(toggle.Name);
            if (string.IsNullOrWhiteSpace(controlId)) controlId = CreateStableSlug(toggle.LabelText);
            string tweakId = categoryId + "." + (string.IsNullOrWhiteSpace(controlId) ? "setting" : controlId);
            _toggleTweakIds.Add(toggle, tweakId);

            ActivityTweakRegistry.Register(new ActivityTweakDefinition
            {
                Id = tweakId,
                DisplayName = toggle.LabelText,
                Description = toggle.Description,
                Category = category
            });

            toggle.ActivityActionStarting += Toggle_ActivityActionStarting;
            toggle.ActivityActionCompleted += Toggle_ActivityActionCompleted;
            toggle.EnableActivityTracking();
        }

        void RegisterToggleOptionMappings()
        {
            _toggleOptionSetters.Clear();
            _toggleOptionSetters[hpetSw] = value => OptionsHelper.CurrentOptions.DisableHPET = value;
            _toggleOptionSetters[loginVerboseSw] = value => OptionsHelper.CurrentOptions.EnableLoginVerbose = value;
            _toggleOptionSetters[regBackupSw] = value => OptionsHelper.CurrentOptions.EnableRegistryBackups = value;
            _toggleOptionSetters[performanceSw] = value => OptionsHelper.CurrentOptions.EnablePerformanceTweaks = value;
            _toggleOptionSetters[allTrayIconsSw] = value => OptionsHelper.CurrentOptions.ShowAllTrayIcons = value;
            _toggleOptionSetters[noMenuDelaySw] = value => OptionsHelper.CurrentOptions.RemoveMenusDelay = value;
            _toggleOptionSetters[networkSw] = value => OptionsHelper.CurrentOptions.DisableNetworkThrottling = value;
            _toggleOptionSetters[systemRestoreSw] = value => OptionsHelper.CurrentOptions.DisableSystemRestore = value;
            _toggleOptionSetters[printSw] = value => OptionsHelper.CurrentOptions.DisablePrintService = value;
            _toggleOptionSetters[mediaSharingSw] = value => OptionsHelper.CurrentOptions.DisableMediaPlayerSharing = value;
            _toggleOptionSetters[reportingSw] = value => OptionsHelper.CurrentOptions.DisableErrorReporting = value;
            _toggleOptionSetters[homegroupSw] = value => OptionsHelper.CurrentOptions.DisableHomeGroup = value;
            _toggleOptionSetters[superfetchSw] = value => OptionsHelper.CurrentOptions.DisableSuperfetch = value;
            _toggleOptionSetters[telemetryTasksSw] = value => OptionsHelper.CurrentOptions.DisableTelemetryTasks = value;
            _toggleOptionSetters[defenderTelemetrySw] = value => OptionsHelper.CurrentOptions.DisableDefenderTelemetry = value;
            _toggleOptionSetters[officeTelemetrySw] = value => OptionsHelper.CurrentOptions.DisableOffice2016Telemetry = value;
            _toggleOptionSetters[compatSw] = value => OptionsHelper.CurrentOptions.DisableCompatibilityAssistant = value;
            _toggleOptionSetters[faxSw] = value => OptionsHelper.CurrentOptions.DisableFaxService = value;
            _toggleOptionSetters[smartScreenSw] = value => OptionsHelper.CurrentOptions.DisableSmartScreen = value;
            _toggleOptionSetters[stickySw] = value => OptionsHelper.CurrentOptions.DisableStickyKeys = value;
            _toggleOptionSetters[hibernateSw] = value => OptionsHelper.CurrentOptions.DisableHibernation = value;
            _toggleOptionSetters[smb1Sw] = value => OptionsHelper.CurrentOptions.DisableSMB1 = value;
            _toggleOptionSetters[smb2Sw] = value => OptionsHelper.CurrentOptions.DisableSMB2 = value;
            _toggleOptionSetters[ntfsStampSw] = value => OptionsHelper.CurrentOptions.DisableNTFSTimeStamp = value;
            _toggleOptionSetters[winSearchSw] = value => OptionsHelper.CurrentOptions.DisableSearch = value;
            _toggleOptionSetters[ffTelemetrySw] = value => OptionsHelper.CurrentOptions.DisableFirefoxTemeletry = value;
            _toggleOptionSetters[vsSw] = value => OptionsHelper.CurrentOptions.DisableVisualStudioTelemetry = value;
            _toggleOptionSetters[chromeTelemetrySw] = value => OptionsHelper.CurrentOptions.DisableChromeTelemetry = value;
            _toggleOptionSetters[nvidiaTelemetrySw] = value => OptionsHelper.CurrentOptions.DisableNVIDIATelemetry = value;
            _toggleOptionSetters[enableUtcSw] = value => OptionsHelper.CurrentOptions.EnableUtcTime = value;
            _toggleOptionSetters[disableOneDriveSw] = value => OptionsHelper.CurrentOptions.DisableOneDrive = value;
            _toggleOptionSetters[oldMixerSw] = value => OptionsHelper.CurrentOptions.EnableLegacyVolumeSlider = value;
            _toggleOptionSetters[uODSw] = value => OptionsHelper.CurrentOptions.UninstallOneDrive = value;
            _toggleOptionSetters[gameBarSw] = value => OptionsHelper.CurrentOptions.DisableGameBar = value;
            _toggleOptionSetters[cortanaSw] = value => OptionsHelper.CurrentOptions.DisableCortana = value;
            _toggleOptionSetters[edgeTelemetrySw] = value => OptionsHelper.CurrentOptions.DisableEdgeTelemetry = value;
            _toggleOptionSetters[edgeAiSw] = value => OptionsHelper.CurrentOptions.DisableEdgeDiscoverBar = value;
            _toggleOptionSetters[xboxSw] = value => OptionsHelper.CurrentOptions.DisableXboxLive = value;
            _toggleOptionSetters[oldExplorerSw] = value => OptionsHelper.CurrentOptions.DisableQuickAccessHistory = value;
            _toggleOptionSetters[sensorSw] = value => OptionsHelper.CurrentOptions.DisableSensorServices = value;
            _toggleOptionSetters[privacySw] = value => OptionsHelper.CurrentOptions.DisablePrivacyOptions = value;
            _toggleOptionSetters[telemetryServicesSw] = value => OptionsHelper.CurrentOptions.DisableTelemetryServices = value;
            _toggleOptionSetters[autoUpdatesSw] = value => OptionsHelper.CurrentOptions.DisableAutomaticUpdates = value;
            _toggleOptionSetters[peopleSw] = value => OptionsHelper.CurrentOptions.DisableMyPeople = value;
            _toggleOptionSetters[adsSw] = value => OptionsHelper.CurrentOptions.DisableStartMenuAds = value;
            _toggleOptionSetters[spellSw] = value => OptionsHelper.CurrentOptions.DisableSpellingTyping = value;
            _toggleOptionSetters[inkSw] = value => OptionsHelper.CurrentOptions.DisableWindowsInk = value;
            _toggleOptionSetters[driversSw] = value => OptionsHelper.CurrentOptions.ExcludeDrivers = value;
            _toggleOptionSetters[insiderSw] = value => OptionsHelper.CurrentOptions.DisableInsiderService = value;
            _toggleOptionSetters[storeUpdatesSw] = value => OptionsHelper.CurrentOptions.DisableStoreUpdates = value;
            _toggleOptionSetters[ccSw] = value => OptionsHelper.CurrentOptions.DisableCloudClipboard = value;
            _toggleOptionSetters[longPathsSw] = value => OptionsHelper.CurrentOptions.EnableLongPaths = value;
            _toggleOptionSetters[castSw] = value => OptionsHelper.CurrentOptions.RemoveCastToDevice = value;
            _toggleOptionSetters[gameModeSw] = value => OptionsHelper.CurrentOptions.EnableGamingMode = value;
            _toggleOptionSetters[hagsSw] = value => OptionsHelper.CurrentOptions.EnableHAGS = value;
            _toggleOptionSetters[mouseWheelSw] = value => OptionsHelper.CurrentOptions.ReverseMouseWheel = value;
            _toggleOptionSetters[tpmSw] = value => OptionsHelper.CurrentOptions.DisableTPMCheck = value;
            _toggleOptionSetters[classicPhotoViewerSw] = value => OptionsHelper.CurrentOptions.RestoreClassicPhotoViewer = value;
            _toggleOptionSetters[modernStandbySw] = value => OptionsHelper.CurrentOptions.DisableModernStandby = value;
            _toggleOptionSetters[hideWeatherSw] = value => OptionsHelper.CurrentOptions.HideTaskbarWeather = value;
            _toggleOptionSetters[hideSearchSw] = value => OptionsHelper.CurrentOptions.HideTaskbarSearch = value;
            _toggleOptionSetters[locationServicesSw] = value => OptionsHelper.CurrentOptions.DisableLocationServices = value;
            _toggleOptionSetters[biometricsSw] = value => OptionsHelper.CurrentOptions.DisableBiometrics = value;
            _toggleOptionSetters[newsInterestsSw] = value => OptionsHelper.CurrentOptions.DisableNewsInterests = value;
            _toggleOptionSetters[leftTaskbarSw] = value => OptionsHelper.CurrentOptions.TaskbarToLeft = value;
            _toggleOptionSetters[snapAssistSw] = value => OptionsHelper.CurrentOptions.DisableSnapAssist = value;
            _toggleOptionSetters[chatSw] = value => OptionsHelper.CurrentOptions.DisableChat = value;
            _toggleOptionSetters[stickersSw] = value => OptionsHelper.CurrentOptions.DisableStickers = value;
            _toggleOptionSetters[classicContextSw] = value => OptionsHelper.CurrentOptions.ClassicMenu = value;
            _toggleOptionSetters[compactModeSw] = value => OptionsHelper.CurrentOptions.CompactMode = value;
            _toggleOptionSetters[vbsSw] = value => OptionsHelper.CurrentOptions.DisableVBS = value;
            _toggleOptionSetters[copilotSw] = value => OptionsHelper.CurrentOptions.DisableCoPilotAI = value;
        }

        void ActivityHistory_ActivityRestored(ActivityRecord record)
        {
            if (record == null) return;
            if (record.RestartRequired) ShowRestartNeeded();

            if (record.TweakId != null && record.TweakId.StartsWith("startup.", StringComparison.OrdinalIgnoreCase))
            {
                if (!_disableStartupTool) LoadStartupItemsAsync();
                return;
            }

            if (!record.PreviousToggleState.HasValue) return;
            ToggleCard toggle = _toggleTweakIds.FirstOrDefault(pair =>
                string.Equals(pair.Value, record.TweakId, StringComparison.OrdinalIgnoreCase)).Key;
            if (toggle == null) return;

            bool previousState = record.PreviousToggleState.Value;
            toggle.SetToggleCheckedSilently(previousState);

            Action<bool> updateOption;
            if (_toggleOptionSetters.TryGetValue(toggle, out updateOption) && OptionsHelper.CurrentOptions != null)
            {
                try
                {
                    updateOption(previousState);
                    OptionsHelper.SaveSettings();
                }
                catch (Exception ex)
                {
                    Logger.LogError("MainForm.ActivityHistory_ActivityRestored", ex.Message, ex.StackTrace);
                    FluentMessageBox.Show(this,
                        "Windows resources were restored, but Optimizer could not update its saved toggle state. " + ex.Message,
                        "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }

            // Integrator switches derive their state from shell/registry integration resources,
            // not from Options. Refresh those states without invoking their mutation handlers.
            if (ReferenceEquals(toggle, AddCMDB))
                AddCMDB.SetToggleCheckedSilently(IntegratorHelper.OpenWithCMDExists());
            else if (ReferenceEquals(toggle, AddOwnerB))
                AddOwnerB.SetToggleCheckedSilently(IntegratorHelper.TakeOwnershipExists());
            else if (ReferenceEquals(toggle, DSB))
                DSB.SetToggleCheckedSilently(IntegratorHelper.DesktopItemExists("DesktopShortcuts"));
            else if (ReferenceEquals(toggle, PMB))
                PMB.SetToggleCheckedSilently(IntegratorHelper.DesktopItemExists("Power Menu"));
            else if (ReferenceEquals(toggle, SSB))
                SSB.SetToggleCheckedSilently(IntegratorHelper.DesktopItemExists("SystemShortcuts"));
            else if (ReferenceEquals(toggle, STB))
                STB.SetToggleCheckedSilently(IntegratorHelper.DesktopItemExists("SystemTools"));
            else if (ReferenceEquals(toggle, WAB))
                WAB.SetToggleCheckedSilently(IntegratorHelper.DesktopItemExists("WindowsApps"));

            GetDesktopItems();
        }

        static bool IsExcludedActivityPage(Control control)
        {
            for (Control current = control; current != null; current = current.Parent)
            {
                TabPage page = current as TabPage;
                if (page == null) continue;
                string name = page.Name ?? string.Empty;
                if (string.Equals(name, "optionsTab", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "profilesTab", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "activityTab", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        void Toggle_ActivityActionStarting(object sender, ToggleActivityEventArgs e)
        {
            ToggleCard toggle = sender as ToggleCard;
            if (toggle == null || e == null) return;

            TabPage page = FindContainingTab(toggle);
            string category = page == null ? "General" : page.Text;
            string tweakId;
            if (!_toggleTweakIds.TryGetValue(toggle, out tweakId))
            {
                string categoryId = page == null ? "general" : CreateStableSlug(page.Name);
                string controlId = string.IsNullOrWhiteSpace(toggle.Name) ? CreateStableSlug(toggle.LabelText) : CreateStableSlug(toggle.Name);
                if (string.IsNullOrWhiteSpace(categoryId)) categoryId = "general";
                tweakId = categoryId + "." + (string.IsNullOrWhiteSpace(controlId) ? "setting" : controlId);
                _toggleTweakIds[toggle] = tweakId;
            }

            ActivityTweakRegistry.Register(new ActivityTweakDefinition
            {
                Id = tweakId,
                DisplayName = toggle.LabelText,
                Description = toggle.Description,
                Category = category
            });

            ActivityTweakDefinition definition = ActivityTweakRegistry.Get(tweakId);
            ActivityLogScope scope = ActivityLogService.BeginToggle(
                definition == null ? tweakId : definition.Id,
                definition == null ? toggle.LabelText : definition.DisplayName,
                definition == null ? toggle.Description : definition.Description,
                definition == null ? category : definition.Category,
                e.PreviousChecked,
                e.RequestedChecked,
                e.UserInitiated);

            if (scope != null) _toggleActivityScopes[toggle] = scope;
        }

        async void Toggle_ActivityActionCompleted(object sender, ToggleActivityEventArgs e)
        {
            ToggleCard toggle = sender as ToggleCard;
            if (toggle == null) return;

            ActivityLogScope scope;
            if (!_toggleActivityScopes.TryGetValue(toggle, out scope)) return;

            _toggleActivityScopes.Remove(toggle);
            toggle.SetActivityPending(true);
            bool scopeCompleted = false;

            try
            {
                if (e != null && e.Exception != null)
                    ActivityLogService.MarkFailure("Toggle action", e.Exception.Message);
                else if (e != null && e.ResultingChecked != e.RequestedChecked)
                    ActivityLogService.MarkFailure("Toggle state", "The toggle ended in a different state than requested.");

                // ToggleClicked handlers may schedule background work. Wait for every operation
                // registered in this activity before deciding whether the requested state is true.
                await scope.WaitForBackgroundOperationsAsync();

                if (e != null && e.PreviousChecked != e.RequestedChecked &&
                    (e.Exception != null || scope.HasFailure))
                    RestoreTogglePreference(toggle, e, e.PreviousChecked);

                if (e != null && e.PreviousChecked && e.ResultingChecked == false)
                {
                    await ActivityLogService.RunBackgroundOperation(
                        () => Utilities.RestoreRemainingToggleResources(),
                        "Restore original Windows resource states");

                    if (scope.HasFailure)
                        RestoreTogglePreference(toggle, e, e.PreviousChecked);
                }

                scope.Complete(e == null ? null : e.Exception, e == null ? (bool?)null : e.ResultingChecked);
                scopeCompleted = true;
            }
            catch (Exception ex)
            {
                ActivityLogService.MarkFailure("Toggle completion", ex.Message);
                Logger.LogError("MainForm.Toggle_ActivityActionCompleted", ex.Message, ex.StackTrace);
                if (e != null && e.PreviousChecked != e.RequestedChecked)
                    RestoreTogglePreference(toggle, e, e.PreviousChecked);

                scope.Complete(ex, e == null ? (bool?)null : e.ResultingChecked);
                scopeCompleted = true;
            }
            finally
            {
                try
                {
                    if (!scopeCompleted)
                        scope.Complete(e == null ? null : e.Exception, e == null ? (bool?)null : e.ResultingChecked);
                }
                finally
                {
                    if (!toggle.IsDisposed && !IsDisposed && !Disposing)
                        toggle.SetActivityPending(false);
                }
            }

            if (toggle.IsDisposed || IsDisposed || Disposing) return;

            TabPage page = FindContainingTab(toggle);
            if (IsTweakAuditPage(page))
            {
                string tweakId;
                if (_toggleTweakIds.TryGetValue(toggle, out tweakId))
                    TweakAuditEngine.InvalidateBaseline(tweakId);
            }
        }

        void RestoreTogglePreference(ToggleCard toggle, ToggleActivityEventArgs e, bool previousState)
        {
            if (!toggle.IsDisposed && !IsDisposed && !Disposing)
                toggle.SetToggleCheckedSilently(previousState);
            e.ResultingChecked = previousState;

            Action<bool> updateOption;
            if (!_toggleOptionSetters.TryGetValue(toggle, out updateOption) || OptionsHelper.CurrentOptions == null)
                return;

            try
            {
                updateOption(previousState);
                if (!OptionsHelper.SaveSettings())
                    Logger.LogWarning("MainForm.Toggle_ActivityActionCompleted", "The failed operation's previous toggle preference could not be persisted.");
            }
            catch (Exception ex)
            {
                Logger.LogError("MainForm.Toggle_ActivityActionCompleted", ex.Message, ex.StackTrace);
                ActivityLogService.MarkFailure("Saved toggle preference", ex.Message);
            }
        }

        static string CreateStableSlug(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            System.Text.StringBuilder result = new System.Text.StringBuilder(value.Length);
            bool separator = false;
            foreach (char character in value.Trim())
            {
                if (char.IsLetterOrDigit(character))
                {
                    if (separator && result.Length > 0) result.Append('-');
                    result.Append(char.ToLowerInvariant(character));
                    separator = false;
                }
                else
                {
                    separator = true;
                }
            }
            return result.ToString().Trim('-');
        }

        static TabPage FindContainingTab(Control control)
        {
            Control current = control;
            while (current != null && !(current is TabPage)) current = current.Parent;
            return current as TabPage;
        }

        static IEnumerable<T> EnumerateControls<T>(Control parent) where T : Control
        {
            if (parent == null) yield break;
            foreach (Control child in parent.Controls)
            {
                T match = child as T;
                if (match != null) yield return match;
                foreach (T nested in EnumerateControls<T>(child)) yield return nested;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Optimizer {
    public sealed partial class MainForm {
        sealed class TweakAuditTarget {
            internal ToggleCard Toggle;
            internal string TweakId;
            internal string ControlName;
            internal string DisplayName;
            internal string Category;
            internal bool ToggleEnabledBeforeScan;
        }

        sealed class TweakAuditActionContext {
            internal ToggleCard Toggle;
            internal TweakAuditResult Result;
            internal Control[] ActionControls;
            internal bool ToggleWasEnabled;
        }

        TabPage tweakAuditTab;
        ScrollHost _tweakAuditScrollHost;
        StackPanel _tweakAuditStack;
        Panel _tweakAuditHeaderHost;
        CardPanel _tweakAuditHeaderCard;
        Panel _tweakAuditFilterPanel;
        Panel _tweakAuditFilterBubbleHost;
        FluentLabel _tweakAuditTitle;
        FluentLabel _tweakAuditIntro;
        FluentLabel _tweakAuditSummary;
        FluentLabel _tweakAuditFilterLabel;
        FluentLabel _tweakAuditFilterCount;
        FluentLabel _tweakAuditEmpty;
        readonly List<AuditFilterBubble> _tweakAuditFilterBubbles = new List<AuditFilterBubble>();
        FluentButton _tweakAuditScanButton;
        BusyBar _tweakAuditBusyBar;
        bool _tweakAuditScanRunning;
        bool _layingOutTweakAuditHeader;
        bool _tweakAuditCompactScanButton;
        int _selectedTweakAuditFilter;
        IList<TweakAuditTarget> _lastTweakAuditTargets;
        IList<TweakAuditResult> _lastTweakAuditResults;
        readonly HashSet<ToggleCard> _tweakAuditActionsRunning = new HashSet<ToggleCard>();

        void InitTweakAuditUi()
        {
            tweakAuditTab = new TabPage
            {
                Name = "tweakAuditTab",
                Text = T("tweakAuditTab", "Auditing"),
                BackColor = optionsTab.BackColor,
                ForeColor = optionsTab.ForeColor,
                Padding = optionsTab.Padding,
                UseVisualStyleBackColor = false
            };

            // Keep the tab collection in the same native-safe order used by Activity Logs.
            // Insert() while the TabControl is still being initialized can leave the managed
            // and native item indexes out of sync. Temporarily detach Options and its tail,
            // append Auditing, then restore the original tail order.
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

            tabCollection.TabPages.Add(tweakAuditTab);
            foreach (TabPage page in tail)
                tabCollection.TabPages.Add(page);

            _tweakAuditScrollHost = new SmoothScrollHost { Dock = DockStyle.Fill, Padding = Padding.Empty };
            _tweakAuditStack = new StackPanel
            {
                Dock = DockStyle.Top,
                AutoHeight = true,
                Padding = new Padding(Draw.SI(12), Draw.SI(10), Draw.SI(12), Draw.SI(14)),
                Margin = Padding.Empty
            };
            _tweakAuditScrollHost.Controls.Add(_tweakAuditStack);
            _tweakAuditScrollHost.SizeChanged += (s, e) => LayoutTweakAuditStack();
            tweakAuditTab.Controls.Add(_tweakAuditScrollHost);

            // The intro card spans the content width and uses a compact, responsive height.
            _tweakAuditHeaderHost = new Panel
            {
                Height = Draw.SI(108),
                Margin = new Padding(0, 0, 0, Draw.SI(8)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent
            };
            _tweakAuditStack.Controls.Add(_tweakAuditHeaderHost);
            _tweakAuditHeaderCard = NewCard(_tweakAuditHeaderHost);
            _tweakAuditHeaderCard.Height = Draw.SI(108);
            _tweakAuditHeaderCard.Anchor = AnchorStyles.Top | AnchorStyles.Left;

            _tweakAuditTitle = NewLabel(_tweakAuditHeaderCard, 12f, Typography.Weight.Semibold, LabelTone.Primary);
            _tweakAuditIntro = NewLabel(_tweakAuditHeaderCard, 9.5f, Typography.Weight.Regular, LabelTone.Secondary);
            _tweakAuditIntro.TextAlign = ContentAlignment.TopLeft;
            _tweakAuditIntro.AutoEllipsis = false;
            _tweakAuditIntro.AutoSize = false;
            _tweakAuditSummary = NewLabel(_tweakAuditStack, 9.5f, Typography.Weight.Semibold, LabelTone.Secondary);
            _tweakAuditSummary.Margin = new Padding(0, 0, 0, Draw.SI(8));
            _tweakAuditSummary.AutoSize = true;
            _tweakAuditEmpty = NewLabel(_tweakAuditStack, 9.5f, Typography.Weight.Regular, LabelTone.Secondary);
            _tweakAuditEmpty.Margin = new Padding(0, Draw.SI(10), 0, 0);
            _tweakAuditEmpty.Visible = false;

            _tweakAuditScanButton = new FluentButton
            {
                Name = "tweakAuditScanButton",
                Kind = ButtonKind.Primary,
                Font = Typography.Get(9.5f, Typography.Weight.Semibold),
                Size = new Size(Draw.SI(204), Draw.SI(34)),
                Padding = new Padding(Draw.SI(6), 0, Draw.SI(6), 0),
                Text = T("tweakAuditScan", "Scan enabled tweaks"),
                Anchor = AnchorStyles.Top | AnchorStyles.Left
            };
            _tweakAuditScanButton.Click += TweakAuditScanButton_Click;
            _tweakAuditHeaderCard.Controls.Add(_tweakAuditScanButton);

            _tweakAuditBusyBar = new BusyBar { Height = Draw.SI(3), Visible = false };
            _tweakAuditHeaderCard.Controls.Add(_tweakAuditBusyBar);
            _tweakAuditHeaderHost.SizeChanged += (s, e) => LayoutTweakAuditHeader();
            _tweakAuditHeaderCard.SizeChanged += (s, e) => LayoutTweakAuditHeader();

            _tweakAuditFilterPanel = new Panel
            {
                Height = Draw.SI(74),
                Margin = new Padding(0, 0, 0, Draw.SI(6)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent,
                Visible = false
            };
            _tweakAuditFilterLabel = NewLabel(_tweakAuditFilterPanel, 9.5f, Typography.Weight.Semibold, LabelTone.Secondary);
            _tweakAuditFilterLabel.Text = T("tweakAuditFilterLabel", "Filter");
            _tweakAuditFilterLabel.TextAlign = ContentAlignment.MiddleLeft;
            _tweakAuditFilterCount = NewLabel(_tweakAuditFilterPanel, 8.5f, Typography.Weight.Regular, LabelTone.Secondary);
            _tweakAuditFilterCount.TextAlign = ContentAlignment.MiddleRight;
            _tweakAuditFilterCount.AutoEllipsis = true;
            _tweakAuditFilterBubbleHost = new Panel { BackColor = Color.Transparent };
            _tweakAuditFilterPanel.Controls.Add(_tweakAuditFilterLabel);
            _tweakAuditFilterPanel.Controls.Add(_tweakAuditFilterCount);
            _tweakAuditFilterPanel.Controls.Add(_tweakAuditFilterBubbleHost);
            AddTweakAuditFilterBubble(0, T("tweakAuditFilterAll", "All results"));
            AddTweakAuditFilterBubble(1, T("tweakAuditFilterAttention", "Needs attention"));
            AddTweakAuditFilterBubble(2, T("tweakAuditFilterPartial", "Partial / drifted"));
            AddTweakAuditFilterBubble(3, T("tweakAuditNotApplied", "Not applied"));
            _tweakAuditFilterPanel.SizeChanged += (s, e) => LayoutTweakAuditFilterPanel();
            _tweakAuditStack.Controls.Add(_tweakAuditFilterPanel);

            // Do not refresh TabPage.Text here. InitModernTabs is still building the
            // TabControl and updating TabPage.Text at this point can call UpdateTab with
            // a native index that has not been finalized. InitModernTabs invokes
            // RefreshModernTabStrings after all tabs have been created.
            LayoutTweakAuditStack();
            LayoutTweakAuditHeader();
            ThemeManager.EnableBuffering(tweakAuditTab);
            ThemeManager.EnableBuffering(_tweakAuditStack);
            ThemeManager.Apply(_tweakAuditScrollHost);
            ThemeManager.Apply(_tweakAuditStack);
            ThemeManager.Apply(_tweakAuditHeaderCard);
            ThemeManager.Apply(_tweakAuditFilterPanel);
            LayoutTweakAuditFilterPanel();
        }

        void RefreshTweakAuditStrings()
        {
            if (tweakAuditTab == null) return;

            tweakAuditTab.Text = T("tweakAuditTab", "Auditing");
            if (_tweakAuditTitle != null)
                _tweakAuditTitle.Text = T("tweakAuditTitle", "Auditing");
            if (_tweakAuditIntro != null)
                _tweakAuditIntro.Text = T("tweakAuditIntro", "Scan only enabled system tweaks to verify that Windows still matches the configuration Optimizer applied. Scanning is read-only.");
            if (_tweakAuditEmpty != null)
                _tweakAuditEmpty.Text = T("tweakAuditNoEnabled", "No enabled system tweaks were found.");
            if (_tweakAuditFilterLabel != null)
                _tweakAuditFilterLabel.Text = T("tweakAuditFilterLabel", "Filter");
            RefreshTweakAuditFilterBubbles();
            LayoutTweakAuditHeader();
            LayoutTweakAuditFilterPanel();
            if (!_tweakAuditScanRunning && _lastTweakAuditTargets != null && _lastTweakAuditResults != null)
                RenderTweakAuditResults(_lastTweakAuditTargets, _lastTweakAuditResults);
        }

        void LayoutTweakAuditStack()
        {
            if (_tweakAuditStack == null || _tweakAuditScrollHost == null) return;
            int width = Math.Max(0, _tweakAuditScrollHost.ClientSize.Width - Draw.SI(2));
            if (_tweakAuditStack.Width != width) _tweakAuditStack.Width = width;
            LayoutTweakAuditHeader();
            LayoutTweakAuditFilterPanel();
        }

        void LayoutTweakAuditHeader()
        {
            if (_layingOutTweakAuditHeader || _tweakAuditHeaderHost == null || _tweakAuditHeaderCard == null || _tweakAuditTitle == null)
                return;

            _layingOutTweakAuditHeader = true;
            try
            {
                int hostWidth = Math.Max(0, _tweakAuditHeaderHost.ClientSize.Width);
                int headerWidth = hostWidth;
                if (_tweakAuditHeaderCard.Width != headerWidth) _tweakAuditHeaderCard.Width = headerWidth;
                if (_tweakAuditHeaderCard.Left != 0) _tweakAuditHeaderCard.Left = 0;

                int pad = Draw.SI(16);
                bool compact = headerWidth < Draw.SI(600);
                _tweakAuditCompactScanButton = compact;
                string scanText = _tweakAuditScanRunning
                    ? T(compact ? "tweakAuditScanningCompact" : "tweakAuditScanning", compact ? "Scanning..." : "Scanning enabled tweaks...")
                    : T(compact ? "tweakAuditScanCompact" : "tweakAuditScan", compact ? "Scan" : "Scan enabled tweaks");
                if (!string.Equals(_tweakAuditScanButton.Text, scanText, StringComparison.Ordinal))
                    _tweakAuditScanButton.Text = scanText;

                int buttonWidth = GetTweakAuditScanButtonWidth();
                int actionGap = Draw.SI(20);
                int availableTextWidth = headerWidth - pad * 2 - buttonWidth - actionGap;
                if (!compact && availableTextWidth < Draw.SI(260))
                {
                    compact = true;
                    _tweakAuditCompactScanButton = true;
                    scanText = _tweakAuditScanRunning
                        ? T("tweakAuditScanningCompact", "Scanning...")
                        : T("tweakAuditScanCompact", "Scan");
                    if (!string.Equals(_tweakAuditScanButton.Text, scanText, StringComparison.Ordinal))
                        _tweakAuditScanButton.Text = scanText;
                    buttonWidth = GetTweakAuditScanButtonWidth();
                    availableTextWidth = headerWidth - pad * 2 - buttonWidth - actionGap;
                }

                int buttonHeight = Draw.SI(compact ? 30 : 32);
                if (_tweakAuditScanButton.Width != buttonWidth) _tweakAuditScanButton.Width = buttonWidth;

                int titleTop = Draw.SI(compact ? 7 : 8);
                int introTop = Draw.SI(compact ? 30 : 31);
                int introWidth = compact
                    ? Math.Max(1, headerWidth - pad * 2)
                    : Math.Max(1, availableTextWidth);
                int measuredIntroHeight = _tweakAuditIntro.GetPreferredSize(new Size(introWidth, 0)).Height;
                int introHeight = Math.Max(Draw.SI(compact ? 42 : 58), measuredIntroHeight);
                int buttonTop = compact
                    ? Math.Max(Draw.SI(76), introTop + introHeight + Draw.SI(4))
                    : Draw.SI(32);
                int desiredCardHeight = compact
                    ? Math.Max(Draw.SI(136), buttonTop + buttonHeight + Draw.SI(14))
                    : Math.Max(Draw.SI(108), introTop + introHeight + Draw.SI(16));
                if (_tweakAuditHeaderCard.Height != desiredCardHeight)
                    _tweakAuditHeaderCard.Height = desiredCardHeight;
                if (_tweakAuditHeaderHost.Height != desiredCardHeight)
                    _tweakAuditHeaderHost.Height = desiredCardHeight;

                if (!compact && availableTextWidth >= Draw.SI(180))
                {
                    Place(_tweakAuditTitle, pad, titleTop, availableTextWidth, Draw.SI(22));
                    Place(_tweakAuditIntro, pad, introTop, availableTextWidth, introHeight);
                    Place(_tweakAuditScanButton, headerWidth - pad - buttonWidth, buttonTop, buttonWidth, buttonHeight);
                }
                else
                {
                    int fullTextWidth = Math.Max(1, headerWidth - pad * 2);
                    Place(_tweakAuditTitle, pad, titleTop, fullTextWidth, Draw.SI(22));
                    Place(_tweakAuditIntro, pad, introTop, fullTextWidth, introHeight);
                    int compactWidth = Math.Min(buttonWidth, fullTextWidth);
                    Place(_tweakAuditScanButton, pad, buttonTop, compactWidth, buttonHeight);
                }
                Place(_tweakAuditBusyBar, pad, _tweakAuditHeaderCard.ClientSize.Height - Draw.SI(10),
                    Math.Max(0, headerWidth - pad * 2), Draw.SI(3));
            }
            finally { _layingOutTweakAuditHeader = false; }
        }

        void AddTweakAuditFilterBubble(int filterIndex, string text)
        {
            AuditFilterBubble bubble = new AuditFilterBubble
            {
                Name = "tweakAuditFilter" + filterIndex,
                FilterIndex = filterIndex,
                Selected = filterIndex == _selectedTweakAuditFilter,
                ShowIndicator = filterIndex != 0,
                IndicatorTone = filterIndex == 2 ? LabelTone.Warning : LabelTone.Danger,
                Text = text,
                Font = Typography.Get(9f, Typography.Weight.Semibold)
            };
            bubble.Click += TweakAuditFilterBubble_Click;
            _tweakAuditFilterBubbles.Add(bubble);
            _tweakAuditFilterBubbleHost.Controls.Add(bubble);
        }

        void RefreshTweakAuditFilterBubbles()
        {
            if (_tweakAuditFilterBubbles.Count == 0) return;
            string[] captions =
            {
                T("tweakAuditFilterAll", "All results"),
                T("tweakAuditFilterAttention", "Needs attention"),
                T("tweakAuditFilterPartial", "Partial / drifted"),
                T("tweakAuditNotApplied", "Not applied")
            };
            foreach (AuditFilterBubble bubble in _tweakAuditFilterBubbles)
            {
                if (bubble.FilterIndex < 0 || bubble.FilterIndex >= captions.Length) continue;
                bubble.Text = captions[bubble.FilterIndex];
                bubble.Selected = bubble.FilterIndex == _selectedTweakAuditFilter;
            }
            LayoutTweakAuditFilterPanel();
        }

        void LayoutTweakAuditFilterPanel()
        {
            if (_tweakAuditFilterPanel == null || _tweakAuditFilterBubbleHost == null ||
                _tweakAuditFilterLabel == null || _tweakAuditFilterCount == null) return;

            int width = Math.Max(0, _tweakAuditFilterPanel.ClientSize.Width);
            int headerHeight = Draw.SI(22);
            int bubbleTop = headerHeight + Draw.SI(4);
            Place(_tweakAuditFilterLabel, 0, 0, Math.Min(Draw.SI(100), width), headerHeight);
            Place(_tweakAuditFilterCount, Draw.SI(104), 0, Math.Max(0, width - Draw.SI(104)), headerHeight);
            Place(_tweakAuditFilterBubbleHost, 0, bubbleTop, width, Draw.SI(30));
            int bubbleHeight = AuditFilterLayout.Layout(_tweakAuditFilterBubbleHost, _tweakAuditFilterBubbles, width);
            if (_tweakAuditFilterBubbleHost.Height != bubbleHeight)
                _tweakAuditFilterBubbleHost.Height = bubbleHeight;
            int desiredHeight = bubbleTop + bubbleHeight + Draw.SI(4);
            if (_tweakAuditFilterPanel.Height != desiredHeight)
                _tweakAuditFilterPanel.Height = desiredHeight;
        }

        void TweakAuditFilterBubble_Click(object sender, EventArgs e)
        {
            AuditFilterBubble selected = sender as AuditFilterBubble;
            if (selected == null || selected.FilterIndex < 0 || selected.FilterIndex >= 4) return;
            if (_selectedTweakAuditFilter == selected.FilterIndex) return;

            _selectedTweakAuditFilter = selected.FilterIndex;
            foreach (AuditFilterBubble bubble in _tweakAuditFilterBubbles)
                bubble.Selected = bubble.FilterIndex == _selectedTweakAuditFilter;

            if (_tweakAuditScanRunning || _lastTweakAuditTargets == null || _lastTweakAuditResults == null) return;
            RenderTweakAuditResults(_lastTweakAuditTargets, _lastTweakAuditResults);
        }

        IList<TweakAuditResult> FilterTweakAuditResults(IList<TweakAuditResult> results)
        {
            int filter = _selectedTweakAuditFilter;
            if (results == null) return new List<TweakAuditResult>();
            switch (filter)
            {
                case 1:
                    return results.Where(result => result.Status == TweakAuditStatus.PartiallyApplied ||
                        result.Status == TweakAuditStatus.VerifiedWithLimitedCoverage ||
                        result.Status == TweakAuditStatus.NotApplied || result.Status == TweakAuditStatus.Unknown ||
                        result.DriftDetected).ToList();
                case 2:
                    return results.Where(result => result.Status == TweakAuditStatus.PartiallyApplied || result.DriftDetected).ToList();
                case 3:
                    return results.Where(result => result.Status == TweakAuditStatus.NotApplied).ToList();
                default:
                    return results.ToList();
            }
        }

        void TweakAuditScanButton_Click(object sender, EventArgs e)
        {
            StartTweakAuditScan();
        }

        void StartTweakAuditScan()
        {
            if (_tweakAuditScanRunning || IsDisposed || tweakAuditTab == null) return;

            List<TweakAuditTarget> visibleTargets = CaptureTweakAuditTargets();
            if (visibleTargets.Any(target => ActivityLogService.HasPendingOperations(target.TweakId)))
            {
                ShowTweakAuditActionMessage(T("tweakAuditActionStillRunning", "An Optimizer operation is still running. Scan again after it completes to verify the final system state."));
                return;
            }

            List<TweakAuditTarget> targets = visibleTargets.Where(target => target.Toggle.ToggleChecked).ToList();
            _tweakAuditScanRunning = true;
            foreach (TweakAuditTarget target in visibleTargets)
                target.Toggle.Toggle.Enabled = false;
            SetTweakAuditBusy(true);

            Task.Run(() =>
            {
                IList<ActivityRecord> records = ActivityLogService.GetRecords();
                Dictionary<string, ActivityRecord> latestRecords = new Dictionary<string, ActivityRecord>(StringComparer.OrdinalIgnoreCase);
                foreach (ActivityRecord record in records)
                {
                    if (record == null || string.IsNullOrWhiteSpace(record.TweakId) || latestRecords.ContainsKey(record.TweakId)) continue;
                    if (!record.CompletedAtUtc.HasValue || record.IsRestored ||
                        !record.ResultingToggleState.HasValue || !record.ResultingToggleState.Value ||
                        (!string.Equals(record.Outcome, ActivityOutcome.Applied, StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(record.Outcome, ActivityOutcome.Completed, StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(record.Outcome, ActivityOutcome.Partial, StringComparison.OrdinalIgnoreCase))) continue;
                    latestRecords.Add(record.TweakId, record); // GetRecords is already newest-first.
                }

                SystemProfile profile = null;
                try { profile = SystemProfileDetector.Detect(); }
                catch (Exception ex) { Logger.LogError("MainForm.StartTweakAuditScan | System profile", ex.Message, ex.StackTrace); }

                TweakAuditSnapshotFile snapshot = TweakAuditEngine.LoadSnapshot();
                List<TweakAuditResult> results = new List<TweakAuditResult>(targets.Count);
                using (ScheduledTaskAuditReader taskReader = new ScheduledTaskAuditReader())
                {
                    foreach (TweakAuditTarget target in targets)
                    {
                        ActivityRecord latestRecord;
                        latestRecords.TryGetValue(target.TweakId, out latestRecord);

                        TweakAuditSnapshotEntry previous;
                        snapshot.Entries.TryGetValue(target.TweakId, out previous);
                        TweakAuditResult result;
                        try
                        {
                            result = TweakAuditEngine.Inspect(target.TweakId, target.ControlName,
                                target.DisplayName, target.Category, latestRecord, profile, previous, taskReader);
                        }
                        catch (Exception ex)
                        {
                            Logger.LogError("MainForm.StartTweakAuditScan | " + target.TweakId, ex.Message, ex.StackTrace);
                            result = new TweakAuditResult
                            {
                                TweakId = target.TweakId,
                                ControlName = target.ControlName,
                                DisplayName = target.DisplayName,
                                Category = target.Category,
                                ActivityRecordId = latestRecord == null ? null : latestRecord.Id,
                                Status = TweakAuditStatus.Unknown,
                                Details = T("tweakAuditUnknownDetails", "Optimizer could not inspect every component reliably. No repair status is assumed.")
                            };
                        }
                        results.Add(result);

                        DateTime now = DateTime.UtcNow;
                        DateTime? lastFullyApplied = previous == null ? null : previous.LastFullyAppliedAtUtc;
                        if (result.Status == TweakAuditStatus.FullyApplied) lastFullyApplied = now;
                        bool allInspectableComponentsVerified = result.Components != null &&
                            result.Components.All(component => component != null &&
                                (component.IsSkipped || component.Matches.HasValue));
                        snapshot.Entries[target.TweakId] = new TweakAuditSnapshotEntry
                        {
                            ActivityRecordId = result.ActivityRecordId,
                            Status = result.Status.ToString(),
                            LastScanAtUtc = now,
                            LastFullyAppliedAtUtc = lastFullyApplied,
                            LastVerifiedComponentsMatchAtUtc = result.MismatchingComponents == 0 &&
                                result.MatchingComponents > 0 && allInspectableComponentsVerified
                                ? now : (previous == null ? (DateTime?)null : previous.LastVerifiedComponentsMatchAtUtc),
                            BaselineComplete = result.BaselineComplete,
                            BaselineHasUnsupportedEffects = result.BaselineHasUnsupportedEffects,
                            BaselineDefinitionId = result.BaselineDefinitionId,
                            CoverageNote = result.CoverageNote,
                            BaselineObservations = result.BaselineObservations == null
                                ? new List<ActivityAuditObservation>()
                                : result.BaselineObservations.Select(CloneAuditObservation).ToList()
                        };
                    }
                }

                TweakAuditEngine.SaveSnapshot(snapshot);
                return results;
            }).ContinueWith(task =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        foreach (TweakAuditTarget target in visibleTargets)
                        {
                            if (target.Toggle != null && !target.Toggle.IsDisposed && target.Toggle.Toggle != null && !target.Toggle.Toggle.IsDisposed)
                                target.Toggle.Toggle.Enabled = target.ToggleEnabledBeforeScan;
                        }

                        if (task.IsFaulted)
                        {
                            Exception error = task.Exception == null ? null : task.Exception.GetBaseException();
                            Logger.LogError("MainForm.StartTweakAuditScan", error == null ? "The audit scan failed." : error.Message,
                                error == null ? null : error.StackTrace);
                            FluentMessageBox.Show(this,
                                T("tweakAuditScanFailed", "Optimizer could not complete the tweak audit. Check the error log for details."),
                                "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        else if (task.Status == TaskStatus.RanToCompletion)
                        {
                            RenderTweakAuditResults(targets, task.Result);
                        }
                        SetTweakAuditBusy(false);
                    }));
                }
                catch (InvalidOperationException) { }
            }, TaskScheduler.Default);
        }

        static ActivityAuditObservation CloneAuditObservation(ActivityAuditObservation observation)
        {
            if (observation == null) return null;
            ActivityValueSnapshot expected = observation.ExpectedState;
            return new ActivityAuditObservation
            {
                Id = observation.Id,
                ResourceType = observation.ResourceType,
                ResourceName = observation.ResourceName,
                ValueName = observation.ValueName,
                RegistryView = observation.RegistryView,
                CapturedAtUtc = observation.CapturedAtUtc,
                IsOptional = observation.IsOptional,
                ExpectedState = expected == null ? null : new ActivityValueSnapshot
                {
                    KeyExists = expected.KeyExists,
                    Exists = expected.Exists,
                    Kind = expected.Kind,
                    Data = expected.Data
                }
            };
        }

        List<TweakAuditTarget> CaptureTweakAuditTargets()
        {
            List<TweakAuditTarget> targets = new List<TweakAuditTarget>();

            // Discover from the live tab tree rather than iterating the activity dictionary.
            // This guarantees every currently available tweak card is considered by the scan.
            // Registration is idempotent and fills the activity mapping for late-added cards.
            foreach (ToggleCard toggle in EnumerateControls<ToggleCard>(tabCollection))
            {
                if (toggle == null || toggle.IsDisposed) continue;

                TabPage page = FindContainingTab(toggle);
                TabPage auditRoot = FindTweakAuditRootPage(toggle);
                if (page == null || auditRoot == null || !IsTweakAuditPage(auditRoot) ||
                    !tabCollection.TabPages.Contains(auditRoot) ||
                    !IsTweakAuditControlAvailable(toggle, auditRoot)) continue;

                try
                {
                    RegisterToggleActivityTracking(toggle);
                }
                catch (Exception ex)
                {
                    // A tracking registration problem must not abort the audit of other toggles.
                    Logger.LogError("MainForm.CaptureTweakAuditTargets | Activity registration",
                        ex.Message, ex.StackTrace);
                }

                string tweakId;
                if (!_toggleTweakIds.TryGetValue(toggle, out tweakId) || string.IsNullOrWhiteSpace(tweakId))
                {
                    // Never silently omit a visible, supported ToggleCard from a scan.
                    // Activity registration is the normal path; this deterministic fallback
                    // keeps the audit target inspectable even if a future toggle is excluded
                    // from activity tracking by mistake.
                    string categoryId = CreateStableSlug(page.Name);
                    if (string.IsNullOrWhiteSpace(categoryId)) categoryId = CreateStableSlug(page.Text);
                    string controlId = CreateStableSlug(toggle.Name);
                    if (string.IsNullOrWhiteSpace(controlId)) controlId = CreateStableSlug(toggle.LabelText);
                    tweakId = (string.IsNullOrWhiteSpace(categoryId) ? "general" : categoryId) + "." +
                        (string.IsNullOrWhiteSpace(controlId) ? "setting" : controlId);
                    _toggleTweakIds[toggle] = tweakId;
                    try
                    {
                        ActivityTweakRegistry.Register(new ActivityTweakDefinition
                        {
                            Id = tweakId,
                            DisplayName = toggle.LabelText,
                            Description = toggle.Description,
                            Category = page.Text
                        });
                        toggle.ActivityActionStarting -= Toggle_ActivityActionStarting;
                        toggle.ActivityActionCompleted -= Toggle_ActivityActionCompleted;
                        toggle.ActivityActionStarting += Toggle_ActivityActionStarting;
                        toggle.ActivityActionCompleted += Toggle_ActivityActionCompleted;
                        toggle.EnableActivityTracking();
                    }
                    catch (Exception ex)
                    {
                        // The target remains in the scan even if activity metadata cannot be registered.
                        Logger.LogError("MainForm.CaptureTweakAuditTargets | Fallback activity registration",
                            ex.Message, ex.StackTrace);
                    }
                    // A missing Activity registration is handled by the fallback above.
                    // Do not log an error when that fallback succeeds; actual registration
                    // failures are already logged with their exception and stack trace.
                }

                targets.Add(new TweakAuditTarget
                {
                    Toggle = toggle,
                    TweakId = tweakId,
                    ControlName = toggle.Name,
                    DisplayName = toggle.LabelText,
                    Category = page.Text,
                    ToggleEnabledBeforeScan = toggle.Toggle.Enabled
                });
            }

            return targets
                .OrderBy(target => target.Category, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(target => target.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        TabPage FindTweakAuditRootPage(Control control)
        {
            for (Control current = control; current != null; current = current.Parent)
            {
                TabPage page = current as TabPage;
                if (page != null && tabCollection.TabPages.Contains(page))
                    return page;
            }

            return null;
        }

        static bool IsTweakAuditPage(Control control)
        {
            // A ToggleCard can live in a nested tab (for example Integrator's Ready Menus).
            // Walk to the owning top-level tab so nested tabs are not silently omitted.
            for (Control current = control; current != null; current = current.Parent)
            {
                TabPage page = current as TabPage;
                if (page == null) continue;

                string name = page.Name ?? string.Empty;
                if (string.Equals(name, "universalTab", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "windows10Tab", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "integratorTab", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "registryFixerTab", StringComparison.OrdinalIgnoreCase))
                    return true;

                // Advanced contains the opt-in /unsafe tweaks. Keep an explicit second guard.
                if (string.Equals(name, "advancedTab", StringComparison.OrdinalIgnoreCase))
                    return Program.UNSAFE_MODE;
            }

            return false;
        }

        static bool IsTweakAuditControlAvailable(Control control, TabPage page)
        {
            // Check each ancestor's own Visible flag. This excludes hidden Win11-only sections
            // on Windows 10 and other controls hidden by OS/hardware compatibility or /unsafe.
            for (Control current = control; current != null && current != page; current = current.Parent)
            {
                if (!LayoutUtil.IsShown(current)) return false;
            }
            return true;
        }

        void SetTweakAuditBusy(bool busy)
        {
            _tweakAuditScanRunning = busy;
            if (_tweakAuditScanButton != null)
                _tweakAuditScanButton.Enabled = !busy;
            foreach (AuditFilterBubble bubble in _tweakAuditFilterBubbles)
                bubble.Enabled = !busy;
            if (_tweakAuditBusyBar != null)
            {
                _tweakAuditBusyBar.Visible = busy;
                _tweakAuditBusyBar.Running = busy;
            }
            LayoutTweakAuditHeader();
        }

        void RenderTweakAuditResults(IList<TweakAuditTarget> targets, IList<TweakAuditResult> results)
        {
            if (_tweakAuditStack == null) return;
            _lastTweakAuditTargets = targets == null ? new List<TweakAuditTarget>() : targets.ToList();
            _lastTweakAuditResults = results == null ? new List<TweakAuditResult>() : results.ToList();
            _tweakAuditStack.SuspendLayout();
            try
            {
                foreach (Control oldControl in _tweakAuditStack.Controls.Cast<Control>().ToArray())
                {
                    if (oldControl == _tweakAuditHeaderHost || oldControl == _tweakAuditSummary ||
                        oldControl == _tweakAuditFilterPanel || oldControl == _tweakAuditEmpty) continue;
                    oldControl.Dispose();
                }
                _tweakAuditStack.Controls.Clear();
                _tweakAuditStack.Controls.Add(_tweakAuditHeaderHost);

                int full = results.Count(result => result.Status == TweakAuditStatus.FullyApplied);
                int partial = results.Count(result => result.Status == TweakAuditStatus.PartiallyApplied);
                int limitedCoverage = results.Count(result => result.Status == TweakAuditStatus.VerifiedWithLimitedCoverage);
                int missing = results.Count(result => result.Status == TweakAuditStatus.NotApplied);
                int unknown = results.Count(result => result.Status == TweakAuditStatus.Unknown);
                int notApplicable = results.Count(result => result.Status == TweakAuditStatus.NotApplicable);

                _tweakAuditSummary.Text = string.Format(T("tweakAuditSummary", "{0} enabled tweaks scanned: {1} fully applied, {2} partial, {3} not applied, {4} unknown, {5} not applicable."),
                    results.Count, full, partial, missing, unknown, notApplicable);
                if (limitedCoverage > 0)
                    _tweakAuditSummary.Text += "  ·  " + string.Format(
                        T("tweakAuditLimitedCoverageSummary", "{0} verified with limited coverage"), limitedCoverage);
                _tweakAuditStack.Controls.Add(_tweakAuditSummary);
                _tweakAuditEmpty.Visible = results.Count == 0;
                _tweakAuditFilterPanel.Visible = results.Count > 0;
                if (results.Count == 0)
                {
                    _tweakAuditEmpty.Text = T("tweakAuditNoEnabled", "No enabled system tweaks were found.");
                    _tweakAuditStack.Controls.Add(_tweakAuditEmpty);
                    return;
                }

                IList<TweakAuditResult> visibleResults = FilterTweakAuditResults(results);
                _tweakAuditFilterCount.Text = string.Format(T("tweakAuditFilterCount", "Showing {0} of {1} results."), visibleResults.Count, results.Count);
                _tweakAuditStack.Controls.Add(_tweakAuditFilterPanel);
                _tweakAuditEmpty.Visible = visibleResults.Count == 0;
                if (visibleResults.Count == 0)
                {
                    _tweakAuditEmpty.Text = T("tweakAuditNoFilterResults", "No results match the selected filter.");
                    _tweakAuditStack.Controls.Add(_tweakAuditEmpty);
                    return;
                }

                Dictionary<string, TweakAuditTarget> targetsById = targets.ToDictionary(
                    target => target.TweakId, target => target, StringComparer.OrdinalIgnoreCase);
                string currentCategory = null;
                for (int i = 0; i < visibleResults.Count; i++)
                {
                    TweakAuditResult result = visibleResults[i];
                    TweakAuditTarget target;
                    if (!targetsById.TryGetValue(result.TweakId, out target)) continue;

                    if (!string.Equals(currentCategory, result.Category, StringComparison.OrdinalIgnoreCase))
                    {
                        currentCategory = result.Category;
                        FluentLabel categoryHeader = NewLabel(_tweakAuditStack, 10.5f, Typography.Weight.Semibold, LabelTone.Secondary);
                        categoryHeader.Text = currentCategory;
                        categoryHeader.Margin = new Padding(0, Draw.SI(10), 0, Draw.SI(5));
                        categoryHeader.AutoSize = true;
                    }

                    AddTweakAuditResultCard(target.Toggle, result);
                }
            }
            finally
            {
                _tweakAuditStack.ResumeLayout(true);
                LayoutTweakAuditStack();
            }
        }

        void AddTweakAuditResultCard(ToggleCard toggle, TweakAuditResult result)
        {
            CardPanel card = NewCard(_tweakAuditStack);
            card.Height = Draw.SI(164);
            card.Margin = new Padding(0, 0, 0, Draw.SI(8));
            card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            card.Padding = Padding.Empty;

            // Fixed action column + fluid text column. The TableLayoutPanel owns all horizontal
            // sizing, so buttons never compete with the text labels for the same coordinates.
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = new Padding(Draw.SI(12)),
                BackColor = Color.Transparent,
                GrowStyle = TableLayoutPanelGrowStyle.FixedSize
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, GetTweakAuditActionColumnWidth()));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            card.Controls.Add(layout);

            Panel textPanel = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, Draw.SI(12), 0), BackColor = Color.Transparent };
            layout.Controls.Add(textPanel, 0, 0);

            FluentLabel name = NewLabel(textPanel, 10.5f, Typography.Weight.Semibold, LabelTone.Primary);
            name.Text = result.DisplayName;
            FluentLabel status = NewLabel(textPanel, 9.5f, Typography.Weight.Semibold, GetAuditTone(result.Status));
            status.Text = GetAuditStatusText(result.Status) + (result.DriftDetected ? " · " + T("tweakAuditDrift", "Drift detected") : string.Empty);
            FluentLabel details = NewLabel(textPanel, 9f, Typography.Weight.Regular, LabelTone.Secondary);
            details.Text = GetTweakAuditDetails(result);
            details.AutoEllipsis = true;
            FluentLabel components = NewLabel(textPanel, 8.5f, Typography.Weight.Regular, LabelTone.Secondary);
            components.Text = GetTweakAuditComponentSummary(result);
            components.AutoEllipsis = true;

            Action layoutText = () =>
            {
                int width = Math.Max(0, textPanel.ClientSize.Width);
                Place(name, 0, 0, width, Draw.SI(22));
                Place(status, 0, Draw.SI(23), width, Draw.SI(20));
                Place(details, 0, Draw.SI(45), width, Draw.SI(34));
                Place(components, 0, Draw.SI(81), width, Math.Max(0, textPanel.ClientSize.Height - Draw.SI(81)));
            };
            textPanel.SizeChanged += (sender, args) => layoutText();
            layoutText();

            TweakAuditActionContext actionContext = new TweakAuditActionContext
            {
                Toggle = toggle,
                Result = result,
                ToggleWasEnabled = toggle.Toggle.Enabled
            };

            TableLayoutPanel actions = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = Color.Transparent,
                GrowStyle = TableLayoutPanelGrowStyle.FixedSize
            };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (int i = 0; i < 3; i++) actions.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3333F));
            layout.Controls.Add(actions, 1, 0);

            FluentButton reinforce = new FluentButton
            {
                Dock = DockStyle.Fill,
                Kind = ButtonKind.Primary,
                Font = Typography.Get(8.5f, Typography.Weight.Semibold),
                Text = T("tweakAuditReinforce", "Reinforce"),
                Margin = new Padding(0, Draw.SI(2), 0, Draw.SI(2)),
                Tag = actionContext
            };
            reinforce.Click += TweakAuditReinforce_Click;
            reinforce.Enabled = result.Status != TweakAuditStatus.NotApplicable && toggle.Toggle.Enabled;
            actions.Controls.Add(reinforce, 0, 0);

            FluentButton reset = new FluentButton
            {
                Dock = DockStyle.Fill,
                Kind = ButtonKind.Standard,
                Font = Typography.Get(8.5f, Typography.Weight.Semibold),
                Text = T("tweakAuditReset", "Reset"),
                Margin = new Padding(0, Draw.SI(2), 0, Draw.SI(2)),
                Tag = actionContext
            };
            reset.Click += TweakAuditReset_Click;
            reset.Enabled = result.Status != TweakAuditStatus.NotApplicable && toggle.Toggle.Enabled;
            actions.Controls.Add(reset, 0, 1);

            FluentButton viewDetails = new FluentButton
            {
                Dock = DockStyle.Fill,
                Kind = ButtonKind.Standard,
                Font = Typography.Get(8.5f, Typography.Weight.Semibold),
                Text = T("taViewDetails", "View details"),
                Margin = new Padding(0, Draw.SI(2), 0, Draw.SI(2)),
                Tag = actionContext
            };
            viewDetails.Click += TweakAuditViewDetails_Click;
            actions.Controls.Add(viewDetails, 0, 2);

            actionContext.ActionControls = new Control[] { reinforce, reset, viewDetails };
            ThemeManager.Apply(card);
        }


        int GetTweakAuditActionColumnWidth()
        {
            Font font = Typography.Get(8.5f, Typography.Weight.Semibold);
            string[] captions =
            {
                T("tweakAuditReinforce", "Reinforce"),
                T("tweakAuditReset", "Reset"),
                T("taViewDetails", "View details")
            };
            int widest = captions.Select(caption => TextRenderer.MeasureText(caption ?? string.Empty, font,
                Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width).DefaultIfEmpty(0).Max();
            return Math.Max(Draw.SI(146), widest + Draw.SI(28));
        }

        int GetTweakAuditScanButtonWidth()
        {
            Font font = Typography.Get(9.5f, Typography.Weight.Semibold);
            string normalText = T(_tweakAuditCompactScanButton ? "tweakAuditScanCompact" : "tweakAuditScan", _tweakAuditCompactScanButton ? "Scan" : "Scan enabled tweaks");
            string busyText = T(_tweakAuditCompactScanButton ? "tweakAuditScanningCompact" : "tweakAuditScanning", _tweakAuditCompactScanButton ? "Scanning..." : "Scanning enabled tweaks...");
            int normal = TextRenderer.MeasureText(normalText, font, Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
            int busy = TextRenderer.MeasureText(busyText, font, Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
            return Math.Max(Draw.SI(_tweakAuditCompactScanButton ? 100 : 204), Math.Max(normal, busy) + Draw.SI(34));
        }

        void TweakAuditViewDetails_Click(object sender, EventArgs e)
        {
            Control control = sender as Control;
            TweakAuditActionContext context = control == null ? null : control.Tag as TweakAuditActionContext;
            if (context == null || context.Result == null || IsDisposed) return;
            using (TweakAuditDetailsForm dialog = new TweakAuditDetailsForm(context.Result))
                dialog.ShowDialog(this);
        }

        static LabelTone GetAuditTone(TweakAuditStatus status)
        {
            switch (status)
            {
                case TweakAuditStatus.FullyApplied: return LabelTone.Success;
                case TweakAuditStatus.VerifiedWithLimitedCoverage: return LabelTone.Accent;
                case TweakAuditStatus.PartiallyApplied: return LabelTone.Warning;
                case TweakAuditStatus.NotApplied: return LabelTone.Danger;
                case TweakAuditStatus.NotApplicable: return LabelTone.NotApplicable;
                default: return LabelTone.Accent;
            }
        }

        string GetTweakAuditDetails(TweakAuditResult result)
        {
            if (result == null) return string.Empty;
            return string.IsNullOrWhiteSpace(result.Details)
                ? T("tweakAuditUnknownDetails", "Optimizer could not verify every component reliably. No repair status is assumed.")
                : result.Details;
        }

        string GetTweakAuditComponentSummary(TweakAuditResult result)
        {
            if (result == null) return string.Empty;

            int skipped = result.Components == null ? 0 : result.Components.Count(component => component != null && component.IsSkipped);
            int unverified = result.Components == null ? 0 : result.Components.Count(component => component != null && !component.IsSkipped && !component.Matches.HasValue);
            if (result.TotalComponents == 0)
            {
                if (skipped > 0)
                    return string.Format(T("taDetailsSkippedCount", "{0} optional component(s) skipped"), skipped);
                return T("taDetailsNothingVerified", "No components could be verified. Open View details to see the inspection errors.");
            }
            List<string> parts = new List<string>();
            parts.Add(string.Format(T("tweakAuditComponents", "{0} of {1} components match the expected state."), result.MatchingComponents, result.TotalComponents));
            if (result.MismatchingComponents > 0)
                parts.Add(string.Format(T("taDetailsDriftCountShort", "{0} drifted"), result.MismatchingComponents));
            if (unverified > 0)
                parts.Add(string.Format(T("tweakAuditComponentUnknown", "{0} component(s) could not be inspected reliably."), unverified));
            if (skipped > 0)
                parts.Add(string.Format(T("taDetailsSkippedCount", "{0} optional component(s) skipped"), skipped));
            if (!string.IsNullOrWhiteSpace(result.CoverageNote))
                parts.Add(T("taDetailsViewCoverage", "View details for coverage notes."));
            return string.Join(" · ", parts);
        }

        string GetAuditStatusText(TweakAuditStatus status)
        {
            switch (status)
            {
                case TweakAuditStatus.FullyApplied: return T("tweakAuditFullyApplied", "Fully applied");
                case TweakAuditStatus.VerifiedWithLimitedCoverage: return T("tweakAuditVerifiedLimitedCoverage", "Verified (limited coverage)");
                case TweakAuditStatus.PartiallyApplied: return T("tweakAuditPartiallyApplied", "Partially applied");
                case TweakAuditStatus.NotApplied: return T("tweakAuditNotApplied", "Not applied");
                case TweakAuditStatus.NotApplicable: return T("tweakAuditNotApplicable", "Not applicable");
                default: return T("tweakAuditUnknown", "Unable to verify");
            }
        }

        void TweakAuditReinforce_Click(object sender, EventArgs e)
        {
            TweakAuditActionContext context = (sender as Control)?.Tag as TweakAuditActionContext;
            if (_tweakAuditScanRunning || context == null || context.Toggle == null || context.Toggle.IsDisposed) return;
            if (!context.Toggle.ToggleChecked || !context.Toggle.Toggle.Enabled || context.Result == null || context.Result.Status == TweakAuditStatus.NotApplicable) return;
            if (!_tweakAuditActionsRunning.Add(context.Toggle)) return;
            SetTweakAuditActionBusy(context, true);
            bool refreshScheduled = false;

            try
            {
                string description = string.IsNullOrWhiteSpace(context.Toggle.Description)
                    ? T("tweakAuditNoDescription", "No additional description is available for this tweak.")
                    : context.Toggle.Description;
                string confirmation = string.Format(
                    T("tweakAuditReinforceConfirm", "Reinforce will rerun the existing ON action for {0}, using the same operations as enabling it normally. Review the tweak description before continuing.\n\n{1}\n\nContinue?"),
                    context.Toggle.LabelText, description);
                DialogResult decision = FluentMessageBox.Show(this, confirmation,
                    T("tweakAuditReinforce", "Reinforce"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (decision != DialogResult.Yes) return;

                context.Toggle.ReapplyCurrentState();
                ShowTweakAuditActionMessage(T("tweakAuditApplyStarted", "Optimizer's existing ON action was invoked. Scan again after any operation finishes to verify the result."));
                string tweakId;
                _toggleTweakIds.TryGetValue(context.Toggle, out tweakId);
                ScheduleTweakAuditRefresh(context, tweakId);
                refreshScheduled = true;
            }
            catch (Exception ex)
            {
                Logger.LogError("MainForm.TweakAuditReinforce_Click", ex.Message, ex.StackTrace);
                FluentMessageBox.Show(this,
                    T("tweakAuditActionFailed", "Optimizer could not complete the requested action. Check Activity Logs and the error log.") + Environment.NewLine + ex.Message,
                    "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (!refreshScheduled) ReleaseTweakAuditAction(context);
            }
        }

        void TweakAuditReset_Click(object sender, EventArgs e)
        {
            TweakAuditActionContext context = (sender as Control)?.Tag as TweakAuditActionContext;
            if (_tweakAuditScanRunning || context == null || context.Toggle == null || context.Toggle.IsDisposed) return;
            if (!context.Toggle.ToggleChecked || !context.Toggle.Toggle.Enabled) return;
            if (!_tweakAuditActionsRunning.Add(context.Toggle)) return;
            SetTweakAuditActionBusy(context, true);
            bool refreshScheduled = false;

            try
            {
                context.Toggle.ToggleChecked = false;
                string tweakId = null;
                bool resetStarted = !context.Toggle.ToggleChecked &&
                    _toggleTweakIds.TryGetValue(context.Toggle, out tweakId);

                ShowTweakAuditActionMessage(resetStarted
                    ? T("tweakAuditResetStarted", "Optimizer's existing OFF/reset action was invoked.")
                    : T("tweakAuditResetNotCompleted", "The reset action could not be started. Check Activity Logs and its error message."));
                if (resetStarted)
                {
                    ScheduleTweakAuditRefresh(context, tweakId, 0, true);
                    refreshScheduled = true;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("MainForm.TweakAuditReset_Click", ex.Message, ex.StackTrace);
                FluentMessageBox.Show(this,
                    T("tweakAuditActionFailed", "Optimizer could not complete the requested action. Check Activity Logs and the error log.") + Environment.NewLine + ex.Message,
                    "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (!refreshScheduled) ReleaseTweakAuditAction(context);
            }
        }

        void ShowTweakAuditActionMessage(string message)
        {
            if (_tweakAuditSummary != null) _tweakAuditSummary.Text = message;
        }

        void SetTweakAuditActionBusy(TweakAuditActionContext context, bool busy)
        {
            if (context == null) return;
            if (context.Toggle != null && !context.Toggle.IsDisposed && context.Toggle.Toggle != null && !context.Toggle.Toggle.IsDisposed)
                context.Toggle.Toggle.Enabled = busy ? false : context.ToggleWasEnabled;
            if (context.ActionControls == null) return;
            foreach (Control control in context.ActionControls)
                if (control != null && !control.IsDisposed) control.Enabled = !busy;
        }

        void ReleaseTweakAuditAction(TweakAuditActionContext context)
        {
            if (context == null || context.Toggle == null) return;
            _tweakAuditActionsRunning.Remove(context.Toggle);
            SetTweakAuditActionBusy(context, false);
        }

        void ScheduleTweakAuditRefresh(TweakAuditActionContext context, string tweakId, int attempt = 0, bool verifyReset = false)
        {
            int pollDelay = attempt < 180 ? 900 : 10000;
            Task.Delay(pollDelay).ContinueWith(task =>
            {
                if (IsDisposed || !IsHandleCreated)
                {
                    // The form is closing; no controls need to be restored.
                    return;
                }

                if (ActivityLogService.HasPendingOperations(tweakId))
                {
                    if (attempt == 180)
                    {
                        try
                        {
                            BeginInvoke((Action)(() => ShowTweakAuditActionMessage(
                                T("tweakAuditActionStillRunning", "The operation is still running. Scan again after it completes to verify the final system state."))));
                        }
                        catch (InvalidOperationException) { }
                    }

                    // Keep the action lock while the underlying operation is active. Releasing it
                    // on a timeout could allow the user to start a duplicate system modification.
                    ScheduleTweakAuditRefresh(context, tweakId, attempt + 1, verifyReset);
                    return;
                }

                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (verifyReset)
                        {
                            ActivityRecord latest = ActivityLogService.GetRecords().FirstOrDefault(record =>
                                record != null && string.Equals(record.TweakId, tweakId, StringComparison.OrdinalIgnoreCase));
                            bool resetCompleted = latest != null && latest.CompletedAtUtc.HasValue &&
                                latest.ResultingToggleState.HasValue && !latest.ResultingToggleState.Value &&
                                !latest.IsRestored &&
                                (string.Equals(latest.Outcome, ActivityOutcome.Applied, StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(latest.Outcome, ActivityOutcome.Completed, StringComparison.OrdinalIgnoreCase));
                            ShowTweakAuditActionMessage(resetCompleted
                                ? T("tweakAuditResetCompleted", "The existing OFF/reset action completed successfully.")
                                : T("tweakAuditResetNotCompleted", "The reset action did not complete successfully. Check Activity Logs and its error message."));
                        }

                        ReleaseTweakAuditAction(context);
                        StartTweakAuditScan();
                    }));
                }
                catch (InvalidOperationException) { }
            }, TaskScheduler.Default);
        }

    }

    internal static class AuditFilterLayout {
        internal static int Layout(Panel host, IList<AuditFilterBubble> bubbles, int availableWidth)
        {
            return Layout(host, bubbles, availableWidth, Draw.SI(7), Draw.SI(6));
        }

        internal static int Layout(Panel host, IList<AuditFilterBubble> bubbles, int availableWidth, int gapX, int gapY)
        {
            if (host == null || bubbles == null || bubbles.Count == 0 || availableWidth <= 0)
                return Draw.SI(30);

            int bubbleHeight = Draw.SI(30);
            gapX = Math.Max(0, gapX);
            gapY = Math.Max(0, gapY);
            bool rightToLeft = host.RightToLeft == RightToLeft.Yes;
            int x = rightToLeft ? availableWidth : 0;
            int y = 0;
            bool rowHasItems = false;

            foreach (AuditFilterBubble bubble in bubbles)
            {
                if (bubble == null || bubble.IsDisposed) continue;
                int bubbleWidth = Math.Min(availableWidth, bubble.PreferredWidth);
                if (rightToLeft)
                {
                    if (rowHasItems && x - bubbleWidth < 0)
                    {
                        x = availableWidth;
                        y += bubbleHeight + gapY;
                        rowHasItems = false;
                    }
                    x -= bubbleWidth;
                    bubble.Bounds = new Rectangle(x, y, bubbleWidth, bubbleHeight);
                    x -= gapX;
                }
                else
                {
                    if (rowHasItems && x + bubbleWidth > availableWidth)
                    {
                        x = 0;
                        y += bubbleHeight + gapY;
                        rowHasItems = false;
                    }
                    bubble.Bounds = new Rectangle(x, y, bubbleWidth, bubbleHeight);
                    x += bubbleWidth + gapX;
                }
                rowHasItems = true;
            }

            return y + bubbleHeight;
        }
    }

    /// <summary>Theme-aware selectable pill used by both Auditing filter surfaces.</summary>
    internal sealed class AuditFilterBubble : Control, IThemeable {
        bool _selected;
        bool _hover;
        bool _pressed;
        bool _showIndicator;
        LabelTone _indicatorTone = LabelTone.NotApplicable;

        internal AuditFilterBubble()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
            BackColor = Color.Transparent;
            Font = Typography.Get(9f, Typography.Weight.Semibold);
            Height = Draw.SI(30);
        }

        internal int FilterIndex { get; set; }

        internal bool ShowIndicator
        {
            get { return _showIndicator; }
            set
            {
                if (_showIndicator == value) return;
                _showIndicator = value;
                Invalidate();
            }
        }

        internal LabelTone IndicatorTone
        {
            get { return _indicatorTone; }
            set
            {
                if (_indicatorTone == value) return;
                _indicatorTone = value;
                Invalidate();
            }
        }

        internal bool Selected
        {
            get { return _selected; }
            set
            {
                if (_selected == value) return;
                _selected = value;
                Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
            }
        }

        internal int PreferredWidth
        {
            get
            {
                int textWidth = TextRenderer.MeasureText(Text ?? string.Empty, Font, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                int indicatorWidth = _showIndicator ? Draw.SI(14) : 0;
                return Math.Max(Draw.SI(62), textWidth + Draw.SI(28) + indicatorWidth);
            }
        }

        public void ApplyTheme(Palette palette) { Invalidate(); }

        protected override void OnTextChanged(EventArgs e)
        {
            AccessibleName = Text;
            Invalidate();
            base.OnTextChanged(e);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _pressed = true; Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                OnClick(EventArgs.Empty);
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette palette = ThemeManager.Current;
            Graphics graphics = e.Graphics;
            Color surface = Parent != null && Parent.BackColor.A > 0 ? Parent.BackColor : palette.WindowBg;
            graphics.Clear(surface);
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            Color fill = _selected
                ? ColorMath.Blend(surface, palette.Accent, palette.IsDark ? 0.30 : 0.14)
                : _pressed ? palette.ControlPressed
                : _hover ? palette.ControlHover
                : ColorMath.Blend(surface, palette.TextPrimary, palette.IsDark ? 0.055 : 0.025);
            Color border = _selected
                ? ColorMath.Blend(palette.Stroke, palette.Accent, palette.IsDark ? 0.75 : 0.55)
                : palette.Stroke;
            Color text = _selected ? palette.TextPrimary : palette.TextSecondary;

            RectangleF bounds = new RectangleF(0.5f, 0.5f, Math.Max(0, Width - 1f), Math.Max(0, Height - 1f));
            using (System.Drawing.Drawing2D.GraphicsPath path = Draw.RoundedRect(bounds, Math.Max(1f, bounds.Height / 2f)))
            using (SolidBrush brush = new SolidBrush(fill))
            using (Pen pen = new Pen(border, Draw.S(0.8f)))
            {
                graphics.FillPath(brush, path);
                graphics.DrawPath(pen, path);
            }

            if (_showIndicator)
            {
                int padding = Draw.SI(9);
                int dotSize = Draw.SI(6);
                int dotGap = Draw.SI(6);
                bool rtl = RightToLeft == RightToLeft.Yes;
                int dotX = rtl ? Width - padding - dotSize : padding;
                int dotY = (Height - dotSize) / 2;
                Color indicator = Tones.Of(_indicatorTone, palette);
                Rectangle dotBounds = new Rectangle(dotX, dotY, dotSize, dotSize);
                Rectangle ringBounds = Rectangle.Inflate(dotBounds, Draw.SI(1), Draw.SI(1));
                using (SolidBrush ring = new SolidBrush(ColorMath.Blend(surface, indicator, 0.20)))
                    graphics.FillEllipse(ring, ringBounds);
                using (SolidBrush dot = new SolidBrush(indicator))
                    graphics.FillEllipse(dot, dotBounds);

                Rectangle textBounds = rtl
                    ? new Rectangle(padding, 0, Math.Max(0, dotX - dotGap - padding), Height)
                    : new Rectangle(dotBounds.Right + dotGap, 0,
                        Math.Max(0, Width - dotBounds.Right - dotGap - padding), Height);
                TextFormatFlags textFlags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                    (rtl ? TextFormatFlags.Right : TextFormatFlags.Left);
                TextRenderer.DrawText(graphics, Text, Font, textBounds,
                    Enabled ? text : palette.TextDisabled, textFlags);
            }
            else
            {
                TextRenderer.DrawText(graphics, Text, Font, ClientRectangle, Enabled ? text : palette.TextDisabled,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }

            if (Focused && ShowFocusCues)
            {
                Rectangle focus = Rectangle.Inflate(ClientRectangle, -Draw.SI(3), -Draw.SI(3));
                ControlPaint.DrawFocusRectangle(graphics, focus);
            }
        }
    }

    /// <summary>Resizable diagnostic details for a single Auditing result.</summary>
    internal sealed class TweakAuditDetailsForm : Form {
        readonly TweakAuditResult _result;
        readonly StackPanel _items;
        readonly ScrollHost _scroll;
        readonly FluentLabel _componentFilterLabel;
        readonly FluentLabel _componentFilterCount;
        readonly Panel _componentFilterPanel;
        readonly Panel _componentFilterBubbleHost;
        readonly List<AuditFilterBubble> _componentFilterBubbles = new List<AuditFilterBubble>();
        int _selectedComponentFilter;
        bool _layingOutComponentFilter;

        internal TweakAuditDetailsForm(TweakAuditResult result)
        {
            _result = result ?? new TweakAuditResult { Components = new List<TweakAuditComponentResult>() };
            Text = T("taDetailsTitle", "Auditing details") + " — " + (_result.DisplayName ?? string.Empty);
            ShowIcon = false;
            Icon = null;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            MaximizeBox = true;
            MinimumSize = new Size(Draw.SI(760), Draw.SI(520));
            Size = new Size(Draw.SI(1020), Draw.SI(740));
            ShowInTaskbar = false;
            Font = Typography.Get(9.5f, Typography.Weight.Regular);

            TableLayoutPanel root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(Draw.SI(16)),
                Margin = Padding.Empty,
                BackColor = ThemeManager.Current.WindowBg
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(90)));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(68)));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(46)));
            Controls.Add(root);

            Panel header = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, Draw.SI(10)), BackColor = Color.Transparent };
            root.Controls.Add(header, 0, 0);
            FluentLabel title = new FluentLabel(Typography.Get(13f, Typography.Weight.Semibold), LabelTone.Primary)
            {
                Text = _result.DisplayName ?? string.Empty,
                Dock = DockStyle.Top,
                Height = Draw.SI(28),
                AutoSize = false
            };
            header.Controls.Add(title);
            FluentLabel subtitle = new FluentLabel(Typography.Get(9.5f, Typography.Weight.Regular), LabelTone.Secondary)
            {
                Text = GetIntroText(),
                Dock = DockStyle.Fill,
                AutoSize = false,
                TextAlign = ContentAlignment.TopLeft
            };
            header.Controls.Add(subtitle);
            ThemeManager.Apply(header);

            _componentFilterPanel = new Panel
            {
                Dock = DockStyle.Fill,
                // The table row is sized to this panel's measured content. A bottom margin here
                // would be deducted from the Dock=Fill client height and clip the lower bubble row.
                Margin = Padding.Empty,
                BackColor = Color.Transparent
            };
            root.Controls.Add(_componentFilterPanel, 0, 1);
            _componentFilterLabel = new FluentLabel(Typography.Get(9.5f, Typography.Weight.Semibold), LabelTone.Secondary)
            {
                Text = T("taDetailsFilterLabel", "Filter components"),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _componentFilterCount = new FluentLabel(Typography.Get(8.5f, Typography.Weight.Regular), LabelTone.Secondary)
            {
                AutoSize = false,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleRight
            };
            _componentFilterBubbleHost = new Panel { BackColor = Color.Transparent };
            _componentFilterPanel.Controls.Add(_componentFilterLabel);
            _componentFilterPanel.Controls.Add(_componentFilterCount);
            _componentFilterPanel.Controls.Add(_componentFilterBubbleHost);
            AddComponentFilterBubble(0, T("taDetailsFilterAll", "All components"));
            AddComponentFilterBubble(1, T("taDetailsDrift", "Drifted"));
            AddComponentFilterBubble(2, T("taDetailsUnverified", "Could not verify"));
            AddComponentFilterBubble(3, T("taDetailsMatches", "Matched"));
            AddComponentFilterBubble(4, T("taDetailsSkipped", "Skipped"));
            _componentFilterPanel.SizeChanged += (sender, args) => LayoutComponentFilterPanel();
            ThemeManager.Apply(_componentFilterPanel);
            LayoutComponentFilterPanel();

            _scroll = new ScrollHost { Dock = DockStyle.Fill, Padding = Padding.Empty, Margin = Padding.Empty };
            root.Controls.Add(_scroll, 0, 2);
            _items = new StackPanel
            {
                Dock = DockStyle.Top,
                AutoHeight = true,
                Padding = new Padding(0, 0, Draw.SI(10), Draw.SI(8)),
                Margin = Padding.Empty
            };
            _scroll.Controls.Add(_items);
            _scroll.SizeChanged += (sender, args) =>
            {
                int width = Math.Max(Draw.SI(260), _scroll.ClientSize.Width - Draw.SI(2));
                if (_items.Width != width) _items.Width = width;
            };

            RenderComponentCards();

            FlowLayoutPanel footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = Padding.Empty,
                Margin = Padding.Empty,
                BackColor = Color.Transparent
            };
            root.Controls.Add(footer, 0, 3);
            Font footerFont = Typography.Get(9f, Typography.Weight.Semibold);
            int closeWidth = MeasureDialogButtonWidth(T("taDetailsClose", "Close"), footerFont, Draw.SI(112));
            int copyWidth = MeasureDialogButtonWidth(T("taDetailsCopy", "Copy report"), footerFont, Draw.SI(132));
            FluentButton close = new FluentButton
            {
                Text = T("taDetailsClose", "Close"),
                Kind = ButtonKind.Primary,
                Font = footerFont,
                Size = new Size(closeWidth, Draw.SI(34)),
                Margin = new Padding(Draw.SI(8), Draw.SI(4), 0, 0)
            };
            close.Click += (sender, args) => Close();
            footer.Controls.Add(close);
            FluentButton copy = new FluentButton
            {
                Text = T("taDetailsCopy", "Copy report"),
                Kind = ButtonKind.Standard,
                Font = footerFont,
                Size = new Size(copyWidth, Draw.SI(34)),
                Margin = new Padding(Draw.SI(8), Draw.SI(4), 0, 0)
            };
            copy.Click += (sender, args) => CopyReport();
            footer.Controls.Add(copy);

            ThemeManager.Apply(this);
            ActiveControl = close;
            Shown += (sender, args) => LayoutComponentFilterPanel();
        }

        static string T(string key, string fallback) { return TweakAuditText.Get(key, fallback); }

        void AddComponentFilterBubble(int filterIndex, string text)
        {
            AuditFilterBubble bubble = new AuditFilterBubble
            {
                Name = "componentFilter" + filterIndex,
                FilterIndex = filterIndex,
                Selected = filterIndex == _selectedComponentFilter,
                ShowIndicator = filterIndex >= 1 && filterIndex <= 3,
                IndicatorTone = filterIndex == 1 ? LabelTone.Warning
                    : filterIndex == 2 ? LabelTone.Danger
                    : LabelTone.Success,
                Text = text,
                Font = Typography.Get(9f, Typography.Weight.Semibold)
            };
            bubble.Click += ComponentFilterBubble_Click;
            _componentFilterBubbles.Add(bubble);
            _componentFilterBubbleHost.Controls.Add(bubble);
        }

        void ComponentFilterBubble_Click(object sender, EventArgs e)
        {
            AuditFilterBubble selected = sender as AuditFilterBubble;
            if (selected == null || selected.FilterIndex < 0 || selected.FilterIndex >= 5) return;
            if (_selectedComponentFilter == selected.FilterIndex) return;

            _selectedComponentFilter = selected.FilterIndex;
            foreach (AuditFilterBubble bubble in _componentFilterBubbles)
                bubble.Selected = bubble.FilterIndex == _selectedComponentFilter;
            RenderComponentCards();
        }

        void LayoutComponentFilterPanel()
        {
            if (_layingOutComponentFilter || _componentFilterPanel == null || _componentFilterBubbleHost == null) return;

            int width = _componentFilterPanel.ClientSize.Width;
            if (width <= 0) return;

            _layingOutComponentFilter = true;
            try
            {
                int headerHeight = Draw.SI(22);
                int bubbleTop = headerHeight + Draw.SI(8);
                _componentFilterLabel.Location = new Point(0, 0);
                _componentFilterLabel.Size = new Size(Math.Min(Draw.SI(140), width), headerHeight);
                _componentFilterCount.Location = new Point(Draw.SI(144), 0);
                _componentFilterCount.Size = new Size(Math.Max(0, width - Draw.SI(144)), headerHeight);

                _componentFilterBubbleHost.Location = new Point(0, bubbleTop);
                _componentFilterBubbleHost.Width = width;
                int bubbleHeight = AuditFilterLayout.Layout(_componentFilterBubbleHost,
                    _componentFilterBubbles, width, Draw.SI(14), Draw.SI(10));
                _componentFilterBubbleHost.Height = bubbleHeight;

                // Keep a deliberate bottom inset and allocate the entire measured height to the
                // filter row. The panel has no external margin, so TableLayoutPanel cannot
                // subtract pixels from the client area and crop the lower half of a wrapped row.
                int desiredHeight = bubbleTop + bubbleHeight + Draw.SI(8);
                TableLayoutPanel root = _componentFilterPanel.Parent as TableLayoutPanel;
                if (root != null && root.RowStyles.Count > 1)
                {
                    RowStyle row = root.RowStyles[1];
                    if (row.SizeType != SizeType.Absolute || Math.Abs(row.Height - desiredHeight) > 0.5f)
                    {
                        root.SuspendLayout();
                        try
                        {
                            row.SizeType = SizeType.Absolute;
                            row.Height = desiredHeight;
                        }
                        finally
                        {
                            root.ResumeLayout(true);
                        }
                    }
                }
            }
            finally { _layingOutComponentFilter = false; }
        }

        void RenderComponentCards()
        {
            if (_items == null) return;
            List<TweakAuditComponentResult> all = _result.Components == null
                ? new List<TweakAuditComponentResult>()
                : _result.Components.Where(component => component != null).ToList();
            int filter = _selectedComponentFilter;
            List<TweakAuditComponentResult> visible = all.Where(component =>
            {
                switch (filter)
                {
                    case 1: return !component.IsSkipped && component.Matches.HasValue && !component.Matches.Value;
                    case 2: return !component.IsSkipped && !component.Matches.HasValue;
                    case 3: return !component.IsSkipped && component.Matches == true;
                    case 4: return component.IsSkipped;
                    default: return true;
                }
            }).ToList();

            _items.SuspendLayout();
            try
            {
                foreach (Control oldControl in _items.Controls.Cast<Control>().ToArray()) oldControl.Dispose();
                _items.Controls.Clear();
                BuildSummaryCard();
                _componentFilterCount.Text = string.Format(T("taDetailsFilterCount", "Showing {0} of {1} components."), visible.Count, all.Count);

                foreach (TweakAuditComponentResult component in visible)
                    AddComponentCard(component);

                if (visible.Count == 0)
                {
                    FluentLabel empty = new FluentLabel(Typography.Get(9.5f, Typography.Weight.Regular), LabelTone.Secondary)
                    {
                        Text = all.Count == 0
                            ? (string.IsNullOrWhiteSpace(_result.Details) ? T("taDetailsNoProbes", "No inspectable system components are defined for this setting.") : _result.Details)
                            : T("taDetailsNoFilterResults", "No components match the selected filter."),
                        AutoSize = true,
                        Margin = new Padding(0, Draw.SI(10), 0, 0)
                    };
                    _items.Controls.Add(empty);
                }
            }
            finally { _items.ResumeLayout(true); }
        }

        static int MeasureDialogButtonWidth(string text, Font font, int minimumWidth)
        {
            int textWidth = TextRenderer.MeasureText(text ?? string.Empty, font, Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
            return Math.Max(minimumWidth, textWidth + Draw.SI(28));
        }

        string GetIntroText()
        {
            string summary = string.IsNullOrWhiteSpace(_result.Details)
                ? TweakAuditText.Get("taDetailsIntro", "Compare the expected state with the live system state for every audited component.")
                : _result.Details;
            return GetStatusText(_result.Status) + " — " + summary;
        }

        static int MeasureWrappedHeight(FluentLabel label, int width, int minimumHeight)
        {
            if (label == null || width <= 0) return minimumHeight;
            Size measured = TextRenderer.MeasureText(label.Text ?? string.Empty, label.Font,
                new Size(Math.Max(1, width), 100000),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return Math.Max(minimumHeight, measured.Height + Draw.SI(4));
        }

        void BuildSummaryCard()
        {
            CardPanel card = new CardPanel
            {
                Height = Draw.SI(100),
                Margin = new Padding(0, 0, 0, Draw.SI(10)),
                Padding = new Padding(Draw.SI(12)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _items.Controls.Add(card);
            FluentLabel heading = new FluentLabel(Typography.Get(10f, Typography.Weight.Semibold), LabelTone.Primary)
            {
                Text = string.Format(T("taDetailsSummaryCounts", "{0} matched · {1} drifted · {2} total"), _result.MatchingComponents,
                    _result.MismatchingComponents, _result.TotalComponents),
                AutoSize = false,
                AutoEllipsis = false,
                TextAlign = ContentAlignment.TopLeft
            };
            FluentLabel note = new FluentLabel(Typography.Get(9f, Typography.Weight.Regular), LabelTone.Secondary)
            {
                Text = string.IsNullOrWhiteSpace(_result.CoverageNote) ? T("taDetailsCoverageComplete", "Every component listed below was evaluated against its expected state.") : _result.CoverageNote,
                AutoSize = false,
                AutoEllipsis = false,
                TextAlign = ContentAlignment.TopLeft
            };
            card.Controls.Add(heading);
            card.Controls.Add(note);
            bool layingOut = false;
            Action layout = () =>
            {
                if (layingOut || card.IsDisposed) return;
                layingOut = true;
                try
                {
                    int left = Draw.SI(12);
                    int width = Math.Max(1, card.ClientSize.Width - Draw.SI(24));
                    heading.Location = new Point(left, Draw.SI(10));
                    heading.Width = width;
                    heading.Height = MeasureWrappedHeight(heading, width, Draw.SI(22));
                    note.Location = new Point(left, heading.Bottom + Draw.SI(5));
                    note.Width = width;
                    note.Height = MeasureWrappedHeight(note, width, Draw.SI(28));
                    int desiredHeight = note.Bottom + Draw.SI(12);
                    if (card.Height != desiredHeight) card.Height = desiredHeight;
                }
                finally { layingOut = false; }
            };
            card.SizeChanged += (sender, args) => layout();
            layout();
            ThemeManager.Apply(card);
        }

        void AddComponentCard(TweakAuditComponentResult component)
        {
            if (component == null) return;
            CardPanel card = new CardPanel
            {
                Height = Draw.SI(180),
                Margin = new Padding(0, 0, 0, Draw.SI(8)),
                Padding = new Padding(Draw.SI(12)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _items.Controls.Add(card);

            string location = (component.ResourceName ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(component.ValueName))
                location = string.IsNullOrWhiteSpace(location) ? component.ValueName : location + "\\" + component.ValueName;
            string componentName = string.IsNullOrWhiteSpace(component.ResourceType) ? location : component.ResourceType + " — " + location;
            FluentLabel heading = CreateDiagnosticLabel(componentName, 9.5f, Typography.Weight.Semibold, LabelTone.Primary);
            FluentLabel expected = CreateDiagnosticLabel(T("taDetailsExpected", "Expected") + ": " + FormatSnapshot(component, component.ExpectedState, true),
                8.5f, Typography.Weight.Regular, LabelTone.Secondary);
            FluentLabel actual = CreateDiagnosticLabel(T("taDetailsActual", "Actual") + ": " + FormatSnapshot(component, component.ActualState, false),
                8.5f, Typography.Weight.Regular, LabelTone.Secondary);
            LabelTone resultTone = component.IsSkipped ? LabelTone.Secondary : !component.Matches.HasValue ? LabelTone.Warning : component.Matches.Value ? LabelTone.Success : LabelTone.Danger;
            FluentLabel status = CreateDiagnosticLabel(T("taDetailsResult", "Result") + ": " + GetComponentStatus(component),
                8.5f, Typography.Weight.Semibold, resultTone);
            FluentLabel reason = CreateDiagnosticLabel(BuildComponentReason(component), 8.5f, Typography.Weight.Regular, LabelTone.Secondary);
            FluentLabel[] labels = { heading, expected, actual, status, reason };
            foreach (FluentLabel label in labels) card.Controls.Add(label);

            bool layingOut = false;
            Action layout = () =>
            {
                if (layingOut || card.IsDisposed) return;
                layingOut = true;
                try
                {
                    int left = Draw.SI(12);
                    int width = Math.Max(1, card.ClientSize.Width - Draw.SI(24));
                    int y = Draw.SI(8);
                    for (int i = 0; i < labels.Length; i++)
                    {
                        FluentLabel label = labels[i];
                        label.Location = new Point(left, y);
                        label.Width = width;
                        int minimumHeight = i == 0 ? Draw.SI(22) : i == 3 ? Draw.SI(20) : Draw.SI(22);
                        label.Height = MeasureWrappedHeight(label, width, minimumHeight);
                        y = label.Bottom + Draw.SI(i == labels.Length - 1 ? 0 : 4);
                    }
                    int desiredHeight = y + Draw.SI(10);
                    if (card.Height != desiredHeight) card.Height = desiredHeight;
                }
                finally { layingOut = false; }
            };
            card.SizeChanged += (sender, args) => layout();
            layout();
            ThemeManager.Apply(card);
        }

        FluentLabel CreateDiagnosticLabel(string text, float size, Typography.Weight weight, LabelTone tone)
        {
            return new FluentLabel(Typography.Get(size, weight), tone)
            {
                Text = text ?? string.Empty,
                AutoSize = false,
                AutoEllipsis = false,
                TextAlign = ContentAlignment.TopLeft,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
        }

        string BuildComponentReason(TweakAuditComponentResult component)
        {
            if (component.IsSkipped)
                return string.IsNullOrWhiteSpace(component.Detail)
                    ? T("taDetailsOptionalSkipped", "Optional component is not present on this Windows installation; skipped.")
                    : component.Detail;
            if (!string.IsNullOrWhiteSpace(component.FailureReason))
                return T("taDetailsReason", "Reason") + ": " + component.FailureReason;
            if (string.Equals(component.ResourceType, ActivityResourceType.OneDriveInstallation, StringComparison.OrdinalIgnoreCase))
            {
                if (component.Matches == true)
                    return T("taDetailsOneDriveAuditSatisfied", "OneDrive is not present; the uninstall option is already satisfied.");
                if (component.Matches == false)
                    return T("taDetailsOneDriveAuditUnsatisfied", "OneDrive is still installed; the uninstall option is not satisfied.");
            }
            if (component.Matches == true) return T("taDetailsMatches", "The observed state matches the expected state.");
            if (component.Matches == false) return T("taDetailsDriftExplanation", "The current state differs from the intended state. This is a verified configuration mismatch.");
            return T("taDetailsUnverified", "The component could not be verified reliably.");
        }

        string GetComponentStatus(TweakAuditComponentResult component)
        {
            if (component.IsSkipped) return T("taDetailsSkipped", "Skipped");
            if (!component.Matches.HasValue) return T("taDetailsUnverified", "Could not verify");
            return component.Matches.Value ? T("taDetailsMatches", "Matches expected state") : T("taDetailsDrift", "Drift detected");
        }

        string FormatSnapshot(TweakAuditComponentResult component, ActivityValueSnapshot value, bool expected)
        {
            if (value == null) return T("taDetailsNotAvailable", "Not available");
            string resourceType = component.ResourceType ?? string.Empty;
            if (!value.Exists)
            {
                if (string.Equals(resourceType, ActivityResourceType.RegistryValue, StringComparison.OrdinalIgnoreCase))
                    return value.KeyExists ? T("taDetailsValueAbsent", "Value absent") : T("taDetailsKeyAbsent", "Key absent");
                if (string.Equals(resourceType, ActivityResourceType.RegistryKey, StringComparison.OrdinalIgnoreCase))
                    return T("taDetailsKeyAbsent", "Key absent");
                if (string.Equals(resourceType, ActivityResourceType.ScheduledTask, StringComparison.OrdinalIgnoreCase))
                    return T("taDetailsTaskAbsent", "Task not found");
                if (string.Equals(resourceType, ActivityResourceType.ServiceStatus, StringComparison.OrdinalIgnoreCase))
                    return T("taDetailsServiceAbsent", "Service not found");
                return T("taDetailsAbsent", "Absent");
            }

            string data = value.Data ?? string.Empty;
            string valueName = (component.ValueName ?? string.Empty).ToLowerInvariant();
            if (valueName.Contains("password") || valueName.Contains("secret") || valueName.Contains("token") || valueName.Contains("credential") || valueName.Contains("privatekey"))
                data = T("taDetailsRedacted", "[redacted]");

            if (string.Equals(resourceType, ActivityResourceType.ScheduledTask, StringComparison.OrdinalIgnoreCase) && data.StartsWith("Enabled=", StringComparison.OrdinalIgnoreCase))
                return (string.Equals(data.Substring("Enabled=".Length), "True", StringComparison.OrdinalIgnoreCase) ? T("taDetailsEnabled", "Enabled") : T("taDetailsDisabled", "Disabled"));
            if (string.Equals(resourceType, ActivityResourceType.ServiceStatus, StringComparison.OrdinalIgnoreCase))
                return string.IsNullOrWhiteSpace(data) ? T("taDetailsNotAvailable", "Not available") : data;
            if (string.Equals(resourceType, ActivityResourceType.OneDriveInstallation, StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(data, "NotInstalled", StringComparison.OrdinalIgnoreCase))
                    return T("taDetailsOneDriveNotPresent", "OneDrive is not present");
                if (string.Equals(data, "Installed", StringComparison.OrdinalIgnoreCase))
                    return T("taDetailsOneDrivePresent", "OneDrive is installed");
                return string.IsNullOrWhiteSpace(data) ? T("taDetailsNotAvailable", "Not available") : data;
            }
            if (string.Equals(resourceType, "SmbServerProtocol", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(resourceType, "SmbClientDependency", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(resourceType, "NtfsLastAccess", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(resourceType, "BcdSetting", StringComparison.OrdinalIgnoreCase))
                return string.IsNullOrWhiteSpace(data) ? value.Kind : value.Kind + " = " + data;
            return string.IsNullOrWhiteSpace(value.Kind) ? data : value.Kind + " = " + data;
        }

        string GetStatusText(TweakAuditStatus status)
        {
            switch (status)
            {
                case TweakAuditStatus.FullyApplied: return T("tweakAuditFullyApplied", "Fully applied");
                case TweakAuditStatus.VerifiedWithLimitedCoverage: return T("tweakAuditVerifiedLimitedCoverage", "Verified (limited coverage)");
                case TweakAuditStatus.PartiallyApplied: return T("tweakAuditPartiallyApplied", "Partially applied");
                case TweakAuditStatus.NotApplied: return T("tweakAuditNotApplied", "Not applied");
                case TweakAuditStatus.NotApplicable: return T("tweakAuditNotApplicable", "Not applicable");
                default: return T("tweakAuditUnknown", "Unable to verify");
            }
        }

        static string SafeReportValue(TweakAuditComponentResult component, ActivityValueSnapshot value, bool expected)
        {
            if (value == null) return "Not available";
            string name = (component.ValueName ?? string.Empty).ToLowerInvariant();
            string data = name.Contains("password") || name.Contains("secret") || name.Contains("token") || name.Contains("credential") || name.Contains("privatekey")
                ? "[redacted]" : value.Data ?? string.Empty;
            return string.Format("Exists={0}; KeyExists={1}; Kind={2}; Data={3}", value.Exists, value.KeyExists, value.Kind ?? string.Empty, data);
        }

        void CopyReport()
        {
            StringBuilder report = new StringBuilder();
            report.AppendLine(T("tweakAuditTitle", "Auditing") + ": " + (_result.DisplayName ?? string.Empty));
            report.AppendLine("Control: " + (_result.ControlName ?? string.Empty));
            report.AppendLine("Status: " + GetStatusText(_result.Status));
            report.AppendLine("Details: " + (_result.Details ?? string.Empty));
            if (!string.IsNullOrWhiteSpace(_result.CoverageNote)) report.AppendLine("Coverage: " + _result.CoverageNote);
            report.AppendLine();
            if (_result.Components != null)
            {
                foreach (TweakAuditComponentResult component in _result.Components)
                {
                    if (component == null) continue;
                    report.AppendLine("Component: " + component.ResourceType + " " + component.ResourceName + (string.IsNullOrWhiteSpace(component.ValueName) ? string.Empty : "\\" + component.ValueName));
                    report.AppendLine("Expected: " + SafeReportValue(component, component.ExpectedState, true));
                    report.AppendLine("Actual:   " + SafeReportValue(component, component.ActualState, false));
                    report.AppendLine("Result:   " + GetComponentStatus(component));
                    if (!string.IsNullOrWhiteSpace(component.FailureReason)) report.AppendLine("Reason:   " + component.FailureReason);
                    report.AppendLine();
                }
            }
            try
            {
                Clipboard.SetText(report.ToString());
                FluentMessageBox.Show(this, T("taDetailsCopySuccess", "Audit report copied to the clipboard."), "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Logger.LogError("TweakAuditDetailsForm.CopyReport", ex.Message, ex.StackTrace);
                FluentMessageBox.Show(this, T("taDetailsCopyFailure", "Could not copy the audit report."), "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

}

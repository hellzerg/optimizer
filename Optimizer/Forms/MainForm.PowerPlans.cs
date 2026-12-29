using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Optimizer {
    public sealed partial class MainForm {
        TabPage powerPlansTab;
        ScrollHost _powerPlanScrollHost;
        TableLayoutPanel _powerPlanPageLayout;
        TableLayoutPanel _powerPlanHeader;
        FluentLabel _powerPlanPageTitle;
        FluentLabel _powerPlanPageDescription;
        CardPanel _powerPlanCard;
        TableLayoutPanel _powerPlanContent;
        TableLayoutPanel _powerPlanActionsPanel;
        FluentLabel _powerPlanTitle;
        FluentLabel _powerPlanDescription;
        FluentLabel _powerPlanStatus;
        FluentLabel _powerPlanEmptyState;
        TableLayoutPanel _powerPlanOptionsHost;
        readonly List<PowerPlanOptionView> _powerPlanOptionViews = new List<PowerPlanOptionView>();
        PowerPlanInfo _powerPlanSelectedPlan;
        bool _powerPlanSelectionChanging;
        FluentButton _powerPlanApplyButton;
        FluentButton _powerPlanRefreshButton;
        CardPanel _powerPlanUltimateCard;
        TableLayoutPanel _powerPlanUltimateContent;
        FluentLabel _powerPlanUltimateTitle;
        FluentLabel _powerPlanUltimateDescription;
        FluentLabel _powerPlanUltimateStatus;
        FluentButton _powerPlanAddUltimateButton;
        UltimatePerformanceSupportInfo _powerPlanUltimateSupport;
        string _powerPlanUltimateCreationNotice;
        string _powerPlanUltimateFailureSummary;
        string _powerPlanActiveGuid = string.Empty;
        bool _powerPlanLoading;
        bool _powerPlanBusy;
        bool _powerPlanCreatingUltimate;
        bool _powerPlanDiscoverySucceeded;
        bool _powerPlanUltimateAvailable;

        static FluentLabel CreatePowerPlanLabel(string name, float size, Typography.Weight weight, LabelTone tone)
        {
            return new FluentLabel(Typography.Get(size, weight), tone)
            {
                Name = name,
                AutoSize = false,
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                UseMnemonic = false,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft
            };
        }

        static TableLayoutPanel CreatePowerPlanTable(string name, int columns, int rows)
        {
            PowerPlanSurfaceTable table = new PowerPlanSurfaceTable
            {
                Name = name,
                ColumnCount = columns,
                RowCount = rows,
                AutoSize = false,
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                GrowStyle = TableLayoutPanelGrowStyle.FixedSize
            };
            return table;
        }

        void EnsurePowerPlansTabFollowsRegistry()
        {
            if (tabCollection == null || registryFixerTab == null || powerPlansTab == null)
                return;

            int registryIndex = tabCollection.TabPages.IndexOf(registryFixerTab);
            int powerPlansIndex = tabCollection.TabPages.IndexOf(powerPlansTab);
            if (registryIndex < 0 || powerPlansIndex == registryIndex + 1)
                return;

            // Use remove/re-add rather than TabPages.Insert: the native tab control and
            // SidebarNav both rebuild their order from the Controls collection.
            if (powerPlansIndex >= 0 && powerPlansIndex < registryIndex)
            {
                tabCollection.TabPages.RemoveAt(powerPlansIndex);
                registryIndex = tabCollection.TabPages.IndexOf(registryFixerTab);
            }

            List<TabPage> tail = new List<TabPage>();
            for (int i = tabCollection.TabPages.Count - 1; i > registryIndex; i--)
            {
                TabPage page = tabCollection.TabPages[i];
                if (!ReferenceEquals(page, powerPlansTab))
                    tail.Insert(0, page);
                tabCollection.TabPages.RemoveAt(i);
            }

            tabCollection.TabPages.Add(powerPlansTab);
            foreach (TabPage page in tail)
                tabCollection.TabPages.Add(page);
        }

        void InitPowerPlanUi()
        {
            if (tabCollection == null || universalTab == null || optionsTab == null) return;

            powerPlansTab = new TabPage
            {
                Name = "powerPlansTab",
                Text = T("powerPlansTab", "Power Plans"),
                BackColor = universalTab.BackColor,
                ForeColor = universalTab.ForeColor,
                Padding = Padding.Empty,
                UseVisualStyleBackColor = false
            };
            if (sidebarNav != null) sidebarNav.SetGlyph(powerPlansTab, SidebarNav.Glyph.Power);

            // Keep the tab order consistent with SidebarNav: Power Plans follows Registry.
            TabPage insertionAnchor = registryFixerTab ?? universalTab;
            int anchorIndex = tabCollection.TabPages.IndexOf(insertionAnchor);
            if (anchorIndex < 0)
            {
                insertionAnchor = universalTab;
                anchorIndex = tabCollection.TabPages.IndexOf(insertionAnchor);
            }

            List<TabPage> tail = new List<TabPage>();
            if (anchorIndex >= 0)
            {
                for (int i = tabCollection.TabPages.Count - 1; i > anchorIndex; i--)
                {
                    tail.Insert(0, tabCollection.TabPages[i]);
                    tabCollection.TabPages.RemoveAt(i);
                }
            }
            tabCollection.TabPages.Add(powerPlansTab);
            foreach (TabPage page in tail) tabCollection.TabPages.Add(page);

            _powerPlanScrollHost = new ScrollHost
            {
                Name = "powerPlanScrollHost",
                Dock = DockStyle.Fill,
                Padding = Padding.Empty,
                Margin = Padding.Empty
            };
            powerPlansTab.Controls.Add(_powerPlanScrollHost);

            // The page has a single geometry owner. Its width tracks the viewport, while its
            // height is the sum of compact, explicit rows. Vertical scrolling is only enabled
            // when the measured content is taller than the tab viewport.
            _powerPlanPageLayout = new TableLayoutPanel
            {
                Name = "powerPlanPageLayout",
                Location = Point.Empty,
                Size = new Size(Math.Max(1, _powerPlanScrollHost.ClientSize.Width), Draw.SI(300)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ColumnCount = 1,
                RowCount = 5,
                AutoSize = false,
                Margin = Padding.Empty,
                Padding = new Padding(Draw.SI(16), Draw.SI(10), Draw.SI(16), Draw.SI(10)),
                BackColor = Color.Transparent,
                GrowStyle = TableLayoutPanelGrowStyle.FixedSize
            };
            _powerPlanPageLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _powerPlanPageLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(50)));
            _powerPlanPageLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(8)));
            _powerPlanPageLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(160)));
            _powerPlanPageLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(0)));
            _powerPlanPageLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(0)));
            _powerPlanScrollHost.Controls.Add(_powerPlanPageLayout);
            _powerPlanScrollHost.ClientSizeChanged += PowerPlanScrollHost_ClientSizeChanged;

            _powerPlanHeader = CreatePowerPlanTable("powerPlanHeader", 1, 2);
            _powerPlanHeader.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(32)));
            _powerPlanHeader.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(18)));
            _powerPlanPageTitle = CreatePowerPlanLabel("powerPlanPageTitle", 20f, Typography.Weight.Display, LabelTone.Primary);
            _powerPlanPageDescription = CreatePowerPlanLabel("powerPlanPageDescription", 9.5f, Typography.Weight.Regular, LabelTone.Secondary);
            _powerPlanHeader.Controls.Add(_powerPlanPageTitle, 0, 0);
            _powerPlanHeader.Controls.Add(_powerPlanPageDescription, 0, 1);
            _powerPlanPageLayout.Controls.Add(_powerPlanHeader, 0, 0);

            _powerPlanCard = new CardPanel
            {
                Name = "powerPlanCard",
                Dock = DockStyle.Fill,
                AutoSize = false,
                Padding = new Padding(Draw.SI(12)),
                Margin = Padding.Empty,
                AccessibleRole = AccessibleRole.Grouping
            };
            _powerPlanCard.AccessibleName = T("powerPlanSelectorAccessibleName", "Power plan selector");
            _powerPlanContent = CreatePowerPlanTable("powerPlanContent", 1, 6);
            _powerPlanContent.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _powerPlanContent.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(22)));
            _powerPlanContent.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(18)));
            _powerPlanContent.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(6)));
            _powerPlanContent.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(34)));
            _powerPlanContent.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(6)));
            _powerPlanContent.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(34)));

            _powerPlanTitle = CreatePowerPlanLabel("powerPlanTitle", 11.5f, Typography.Weight.Semibold, LabelTone.Primary);
            _powerPlanDescription = CreatePowerPlanLabel("powerPlanDescription", 9f, Typography.Weight.Regular, LabelTone.Secondary);
            _powerPlanOptionsHost = CreatePowerPlanTable("powerPlanOptionsHost", 1, 1);
            _powerPlanOptionsHost.AccessibleRole = AccessibleRole.Grouping;
            _powerPlanOptionsHost.AutoScroll = false;
            _powerPlanOptionsHost.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(34)));
            _powerPlanEmptyState = CreatePowerPlanLabel("powerPlanEmptyState", 9f, Typography.Weight.Regular, LabelTone.Secondary);
            _powerPlanEmptyState.Text = T("powerPlanLoading", "Loading available power plans…");
            _powerPlanOptionsHost.Controls.Add(_powerPlanEmptyState, 0, 0);

            _powerPlanStatus = CreatePowerPlanLabel("powerPlanStatus", 8.5f, Typography.Weight.Regular, LabelTone.Secondary);
            _powerPlanStatus.AccessibleRole = AccessibleRole.StatusBar;

            _powerPlanApplyButton = new FluentButton
            {
                Name = "powerPlanApplyButton",
                Kind = ButtonKind.Primary,
                Glyph = SidebarNav.Glyph.Check,
                GlyphAndText = true,
                Font = Typography.Get(9f, Typography.Weight.Semibold),
                AutoSize = false,
                Size = new Size(Draw.SI(122), Draw.SI(34)),
                MinimumSize = new Size(Draw.SI(122), Draw.SI(34)),
                Enabled = false,
                Margin = new Padding(0, 0, Draw.SI(6), 0)
            };
            _powerPlanRefreshButton = new FluentButton
            {
                Name = "powerPlanRefreshButton",
                Kind = ButtonKind.Standard,
                Glyph = SidebarNav.Glyph.Sync,
                GlyphAndText = true,
                Font = Typography.Get(9f, Typography.Weight.Semibold),
                AutoSize = false,
                Size = new Size(Draw.SI(96), Draw.SI(34)),
                MinimumSize = new Size(Draw.SI(96), Draw.SI(34)),
                Margin = Padding.Empty
            };
            _powerPlanActionsPanel = CreatePowerPlanTable("powerPlanActionsPanel", 3, 1);
            _powerPlanActionsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _powerPlanActionsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _powerPlanActionsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _powerPlanActionsPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(34)));
            _powerPlanActionsPanel.Controls.Add(_powerPlanStatus, 0, 0);
            _powerPlanActionsPanel.Controls.Add(_powerPlanApplyButton, 1, 0);
            _powerPlanActionsPanel.Controls.Add(_powerPlanRefreshButton, 2, 0);

            _powerPlanContent.Controls.Add(_powerPlanTitle, 0, 0);
            _powerPlanContent.Controls.Add(_powerPlanDescription, 0, 1);
            _powerPlanContent.Controls.Add(_powerPlanOptionsHost, 0, 3);
            _powerPlanContent.Controls.Add(_powerPlanActionsPanel, 0, 5);
            _powerPlanCard.Controls.Add(_powerPlanContent);
            _powerPlanPageLayout.Controls.Add(_powerPlanCard, 0, 2);

            _powerPlanUltimateCard = new CardPanel
            {
                Name = "powerPlanUltimateCard",
                Dock = DockStyle.Fill,
                AutoSize = false,
                Padding = new Padding(Draw.SI(12)),
                Margin = Padding.Empty,
                AccessibleRole = AccessibleRole.Grouping,
                Visible = true
            };
            _powerPlanUltimateContent = CreatePowerPlanTable("powerPlanUltimateContent", 2, 3);
            _powerPlanUltimateContent.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _powerPlanUltimateContent.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Draw.SI(216)));
            _powerPlanUltimateContent.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(22)));
            _powerPlanUltimateContent.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(18)));
            _powerPlanUltimateContent.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(18)));
            _powerPlanUltimateTitle = CreatePowerPlanLabel("powerPlanUltimateTitle", 11f, Typography.Weight.Semibold, LabelTone.Primary);
            _powerPlanUltimateDescription = CreatePowerPlanLabel("powerPlanUltimateDescription", 9f, Typography.Weight.Regular, LabelTone.Secondary);
            _powerPlanUltimateStatus = CreatePowerPlanLabel("powerPlanUltimateStatus", 8.2f, Typography.Weight.Regular, LabelTone.Warning);
            _powerPlanUltimateStatus.AccessibleRole = AccessibleRole.StatusBar;
            _powerPlanUltimateStatus.AccessibleName = T("powerPlanUltimateAvailabilityAccessibleName", "Ultimate Performance availability");
            _powerPlanUltimateStatus.Cursor = Cursors.Help;
            _powerPlanUltimateStatus.TabStop = true;
            _powerPlanUltimateStatus.Margin = new Padding(0, Draw.SI(1), Draw.SI(8), 0);
            _powerPlanUltimateStatus.MouseEnter += (sender, args) =>
                TipBubble.ScheduleHover(_powerPlanUltimateStatus, _powerPlanUltimateTitle.Text,
                    _powerPlanUltimateStatus.Tag as string ?? _powerPlanUltimateStatus.AccessibleDescription);
            _powerPlanUltimateStatus.MouseLeave += (sender, args) =>
                TipBubble.CancelScheduledHover(_powerPlanUltimateStatus);
            _powerPlanUltimateStatus.Click += (sender, args) =>
                TipBubble.Toggle(_powerPlanUltimateStatus, _powerPlanUltimateTitle.Text,
                    _powerPlanUltimateStatus.Tag as string ?? _powerPlanUltimateStatus.AccessibleDescription);
            _powerPlanUltimateStatus.KeyDown += (sender, args) =>
            {
                if (args.KeyCode != Keys.Enter && args.KeyCode != Keys.Space) return;
                args.Handled = true;
                args.SuppressKeyPress = true;
                TipBubble.Toggle(_powerPlanUltimateStatus, _powerPlanUltimateTitle.Text,
                    _powerPlanUltimateStatus.Tag as string ?? _powerPlanUltimateStatus.AccessibleDescription);
            };
            _powerPlanAddUltimateButton = new FluentButton
            {
                Name = "powerPlanAddUltimateButton",
                Kind = ButtonKind.Subtle,
                Glyph = SidebarNav.Glyph.Add,
                GlyphAndText = true,
                Font = Typography.Get(9f, Typography.Weight.Semibold),
                AutoSize = false,
                Size = new Size(Draw.SI(208), Draw.SI(34)),
                MinimumSize = new Size(Draw.SI(208), Draw.SI(34)),
                Enabled = false,
                Anchor = AnchorStyles.Right,
                Margin = Padding.Empty
            };
            _powerPlanUltimateContent.Controls.Add(_powerPlanUltimateTitle, 0, 0);
            _powerPlanUltimateContent.Controls.Add(_powerPlanUltimateDescription, 0, 1);
            _powerPlanUltimateContent.Controls.Add(_powerPlanUltimateStatus, 0, 2);
            _powerPlanUltimateContent.Controls.Add(_powerPlanAddUltimateButton, 1, 0);
            _powerPlanUltimateContent.SetRowSpan(_powerPlanAddUltimateButton, 3);
            _powerPlanUltimateCard.Controls.Add(_powerPlanUltimateContent);
            _powerPlanPageLayout.Controls.Add(_powerPlanUltimateCard, 0, 4);

            _powerPlanApplyButton.Click += PowerPlanApplyButton_Click;
            _powerPlanRefreshButton.Click += async (sender, args) => await RefreshPowerPlansAsync(true);
            _powerPlanAddUltimateButton.Click += PowerPlanAddUltimateButton_Click;
            tabCollection.SelectedIndexChanged += PowerPlansTabCollection_SelectedIndexChanged;

            RefreshPowerPlanStrings();
            ThemeManager.Apply(_powerPlanScrollHost);
            LayoutPowerPlanPage();
            _ = RefreshPowerPlansAsync(false);
        }

        void PowerPlanScrollHost_ClientSizeChanged(object sender, EventArgs e)
        {
            if (_powerPlanScrollHost == null || _powerPlanPageLayout == null) return;
            int width = Math.Max(1, _powerPlanScrollHost.ClientSize.Width);
            if (_powerPlanPageLayout.Width != width)
                _powerPlanPageLayout.Width = width;
        }

        void LayoutPowerPlanPage()
        {
            if (_powerPlanPageLayout == null || _powerPlanScrollHost == null ||
                _powerPlanCard == null || _powerPlanContent == null || _powerPlanOptionsHost == null)
                return;

            int optionsHeight;
            int count = _powerPlanOptionViews.Count;
            if (count > 0)
            {
                int rowHeight = Draw.SI(50);
                int rowGap = Draw.SI(4);
                optionsHeight = count * rowHeight + (count - 1) * rowGap;
            }
            else
            {
                optionsHeight = Draw.SI(34);
            }

            _powerPlanContent.RowStyles[3].Height = optionsHeight;
            int cardContentHeight = Draw.SI(22 + 18 + 6 + 6 + 34) + optionsHeight;
            _powerPlanCard.Height = _powerPlanCard.Padding.Vertical + cardContentHeight;

            bool showUltimate = _powerPlanUltimateCard != null && _powerPlanUltimateCard.Visible;
            _powerPlanPageLayout.RowStyles[2].Height = _powerPlanCard.Height;
            _powerPlanPageLayout.RowStyles[3].Height = showUltimate ? Draw.SI(8) : 0F;
            _powerPlanPageLayout.RowStyles[4].Height = showUltimate
                ? _powerPlanUltimateCard.Padding.Vertical + Draw.SI(22 + 18 + 18)
                : 0F;

            int pageContentHeight = Draw.SI(50 + 8) + _powerPlanCard.Height;
            if (showUltimate)
                pageContentHeight += Draw.SI(8) + _powerPlanUltimateCard.Padding.Vertical + Draw.SI(22 + 18 + 18);

            _powerPlanPageLayout.Height = _powerPlanPageLayout.Padding.Vertical + pageContentHeight;
            _powerPlanPageLayout.Width = Math.Max(1, _powerPlanScrollHost.ClientSize.Width);
            _powerPlanScrollHost.AutoScrollMinSize = new Size(0, _powerPlanPageLayout.Height);
            _powerPlanPageLayout.PerformLayout();
            _powerPlanScrollHost.PerformLayout();
        }

        void RefreshPowerPlanStrings()
        {
            if (_powerPlanCard == null || powerPlansTab == null) return;

            _powerPlanPageTitle.Text = T("powerPlansTitle", "Power Plans");
            _powerPlanPageDescription.Text = T("powerPlansIntro", "Select and manage your Windows power configuration.");

            _powerPlanTitle.Text = T("powerPlanTitle", "Select a power plan");
            _powerPlanCard.AccessibleName = _powerPlanTitle.Text;
            _powerPlanDescription.Text = T("powerPlanDescription",
                "Choose which power scheme Windows should use.");
            _powerPlanCard.AccessibleDescription = _powerPlanDescription.Text;
            _powerPlanOptionsHost.AccessibleName = _powerPlanTitle.Text;
            _powerPlanOptionsHost.AccessibleDescription = _powerPlanDescription.Text;
            foreach (PowerPlanOptionView view in _powerPlanOptionViews)
            {
                view.Plan.DisplayName = PowerPlanHelper.GetDisplayName(view.Plan, T);
                view.Title.Text = view.Plan.DisplayName;
                view.Radio.AccessibleName = view.Plan.DisplayName;
                view.Title.AccessibleName = view.Plan.DisplayName;

                bool isActive = !string.IsNullOrWhiteSpace(_powerPlanActiveGuid) &&
                    string.Equals(view.Plan.SchemeGuid, _powerPlanActiveGuid, StringComparison.OrdinalIgnoreCase);
                string state = isActive ? T("powerPlanOptionActive", "Currently active") : string.Empty;
                if (view.Plan.IsRecommended)
                {
                    string recommended = T("powerPlanRecommended", "Recommended");
                    state = string.IsNullOrEmpty(state) ? recommended : state + " · " + recommended;
                }
                if (string.IsNullOrEmpty(state)) state = T("powerPlanOptionAvailable", "Available");
                view.Detail.Text = state;
                view.Detail.AccessibleName = state;
                view.Row.AccessibleDescription = state;
                view.Radio.AccessibleDescription = state;
            }
            _powerPlanApplyButton.Text = T("powerPlanApply", "Apply plan");
            _powerPlanApplyButton.AccessibleName = _powerPlanApplyButton.Text;
            _powerPlanRefreshButton.Text = T("powerPlanRefresh", "Refresh");
            _powerPlanRefreshButton.AccessibleName = _powerPlanRefreshButton.Text;
            _powerPlanUltimateTitle.Text = T("powerPlanUltimateTitle", "Ultimate Performance");
            _powerPlanUltimateCard.AccessibleName = _powerPlanUltimateTitle.Text;
            _powerPlanUltimateDescription.Text = T("powerPlanUltimateDescription",
                "Create this scheme only when explicitly requested. Higher power consumption, heat and fan noise may result.");
            _powerPlanUltimateCard.AccessibleDescription = _powerPlanUltimateDescription.Text;
            if (_powerPlanLoading)
                _powerPlanStatus.Text = T("powerPlanLoading", "Loading available power plans…");
            else if (!_powerPlanDiscoverySucceeded)
                _powerPlanStatus.Text = T("powerPlanUnavailable", "Windows power plans could not be loaded.");
            else if (string.IsNullOrWhiteSpace(_powerPlanActiveGuid))
                _powerPlanStatus.Text = T("powerPlanActiveUnknown", "The active power plan could not be determined.");
            else
                UpdatePowerPlanStatus();

            UpdateUltimatePerformanceStatus();
            LayoutPowerPlanPage();
        }

        void PowerPlansTabCollection_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (tabCollection == null || powerPlansTab == null ||
                !ReferenceEquals(tabCollection.SelectedTab, powerPlansTab))
                return;

            // Refresh whenever the user opens the tab so externally changed power plans
            // and the active scheme are reflected without requiring a manual Refresh click.
            _ = RefreshPowerPlansAsync(false);
        }

        async Task RefreshPowerPlansAsync(bool showError)
        {
            if (_powerPlanCard == null || _powerPlanLoading || _powerPlanBusy || IsDisposed) return;

            if (showError)
                _powerPlanUltimateCreationNotice = null;

            _powerPlanLoading = true;
            UpdatePowerPlanControls();
            RefreshPowerPlanStrings();

            List<PowerPlanInfo> plans = null;
            string activeGuid = string.Empty;
            string failure = null;
            UltimatePerformanceSupportInfo support = null;
            bool succeeded;
            try
            {
                succeeded = await Task.Run(() =>
                {
                    bool available = PowerPlanHelper.TryGetAvailablePlans(out plans, out activeGuid, out failure, T);
                    if (available)
                        support = PowerPlanHelper.AssessUltimatePerformance(plans);
                    return available;
                });
            }
            catch (Exception ex)
            {
                succeeded = false;
                failure = ex.Message;
                Logger.LogError("MainForm.RefreshPowerPlansAsync", ex.Message, ex.StackTrace);
            }

            if (IsDisposed || Disposing) return;

            _powerPlanLoading = false;
            _powerPlanDiscoverySucceeded = succeeded;
            _powerPlanActiveGuid = succeeded ? activeGuid : string.Empty;
            _powerPlanUltimateAvailable = succeeded && plans.Any(plan => plan.IsUltimatePerformance);
            if (_powerPlanUltimateAvailable)
            {
                _powerPlanUltimateCreationNotice = null;
                _powerPlanUltimateFailureSummary = null;
            }
            _powerPlanUltimateSupport = support;

            PowerPlanInfo selected = null;
            if (succeeded)
            {
                if (!string.IsNullOrWhiteSpace(activeGuid))
                {
                    selected = plans.FirstOrDefault(plan => string.Equals(
                        plan.SchemeGuid, activeGuid, StringComparison.OrdinalIgnoreCase));
                }

                // If the active state cannot be read, Balanced is a safe selection only; it is
                // never applied automatically. The Apply button remains disabled without a known active GUID.
                if (selected == null)
                    selected = plans.FirstOrDefault(plan => plan.IsRecommended) ?? plans.FirstOrDefault();
            }

            RebuildPowerPlanOptions(succeeded ? plans : new List<PowerPlanInfo>(), selected);

            RefreshPowerPlanStrings();
            UpdatePowerPlanControls();

            if (!succeeded && showError)
            {
                FluentMessageBox.Show(
                    T("powerPlanLoadFailedMessage", "Could not read Windows power plans.") + Environment.NewLine +
                    (string.IsNullOrWhiteSpace(failure) ? string.Empty : failure),
                    "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void RebuildPowerPlanOptions(IList<PowerPlanInfo> plans, PowerPlanInfo selectedPlan)
        {
            if (_powerPlanOptionsHost == null) return;

            _powerPlanSelectionChanging = true;
            _powerPlanOptionsHost.SuspendLayout();
            try
            {
                foreach (Control control in _powerPlanOptionsHost.Controls.Cast<Control>().ToArray())
                {
                    _powerPlanOptionsHost.Controls.Remove(control);
                    control.Dispose();
                }

                _powerPlanOptionsHost.RowStyles.Clear();
                _powerPlanOptionsHost.RowCount = 0;
                _powerPlanOptionViews.Clear();

                if (plans == null || plans.Count == 0)
                {
                    _powerPlanEmptyState.Text = _powerPlanDiscoverySucceeded
                        ? T("powerPlanNoPlans", "Windows did not report any available power plans.")
                        : T("powerPlanUnavailable", "Windows power plans could not be loaded.");
                    _powerPlanOptionsHost.RowCount = 1;
                    _powerPlanOptionsHost.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(34)));
                    _powerPlanOptionsHost.Controls.Add(_powerPlanEmptyState, 0, 0);
                }
                else
                {
                    int tabIndex = 0;
                    foreach (PowerPlanInfo plan in plans)
                    {
                        plan.DisplayName = PowerPlanHelper.GetDisplayName(plan, T);
                        PowerPlanOptionView view = new PowerPlanOptionView { Plan = plan };
                        view.Row = new PowerPlanChoiceControl
                        {
                            Name = "powerPlanOptionRow" + tabIndex,
                            Dock = DockStyle.Fill,
                            Margin = Padding.Empty,
                            AccessibleRole = AccessibleRole.RadioButton,
                            AccessibleName = plan.DisplayName,
                            AccessibleDescription = plan.Name
                        };
                        view.Radio = view.Row.Radio;
                        view.Title = view.Row.Title;
                        view.Detail = view.Row.Detail;
                        view.Title.Text = plan.DisplayName;
                        view.Radio.Name = "powerPlanRadio" + tabIndex;
                        view.Radio.TabIndex = tabIndex;
                        view.Radio.AccessibleName = plan.DisplayName;
                        view.Title.Name = "powerPlanName" + tabIndex;
                        view.Detail.Name = "powerPlanState" + tabIndex;

                        view.Radio.CheckedChanged += (sender, args) =>
                        {
                            if (view.Radio.Checked && !_powerPlanSelectionChanging)
                                SelectPowerPlan(view.Plan);
                        };
                        view.Row.SelectionRequested += (sender, args) => SelectPowerPlan(view.Plan);

                        int row = _powerPlanOptionsHost.RowCount++;
                        _powerPlanOptionsHost.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(50)));
                        _powerPlanOptionsHost.Controls.Add(view.Row, 0, row);
                        _powerPlanOptionViews.Add(view);

                        if (tabIndex < plans.Count - 1)
                        {
                            _powerPlanOptionsHost.RowCount++;
                            _powerPlanOptionsHost.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(4)));
                        }
                        tabIndex++;
                    }
                }

                _powerPlanSelectedPlan = selectedPlan;
                foreach (PowerPlanOptionView view in _powerPlanOptionViews)
                {
                    bool selected = selectedPlan != null && string.Equals(
                        view.Plan.SchemeGuid, selectedPlan.SchemeGuid, StringComparison.OrdinalIgnoreCase);
                    view.Radio.Checked = selected;
                    view.Row.Selected = selected;
                }
            }
            finally
            {
                _powerPlanOptionsHost.ResumeLayout(true);
                _powerPlanSelectionChanging = false;
            }

            RefreshPowerPlanStrings();
            ThemeManager.Apply(_powerPlanOptionsHost);
            LayoutPowerPlanPage();
        }

        void SelectPowerPlan(PowerPlanInfo selectedPlan)
        {
            if (selectedPlan == null) return;

            _powerPlanSelectedPlan = selectedPlan;
            _powerPlanSelectionChanging = true;
            try
            {
                foreach (PowerPlanOptionView view in _powerPlanOptionViews)
                {
                    bool selected = string.Equals(view.Plan.SchemeGuid, selectedPlan.SchemeGuid,
                        StringComparison.OrdinalIgnoreCase);
                    view.Radio.Checked = selected;
                    view.Row.Selected = selected;
                }
            }
            finally
            {
                _powerPlanSelectionChanging = false;
            }

            ThemeManager.Apply(_powerPlanOptionsHost);
            UpdatePowerPlanControls();
        }

        async void PowerPlanApplyButton_Click(object sender, EventArgs e)
        {
            PowerPlanInfo selectedPlan = _powerPlanSelectedPlan;
            if (selectedPlan == null || _powerPlanBusy || _powerPlanLoading) return;

            if (string.IsNullOrWhiteSpace(_powerPlanActiveGuid))
            {
                FluentMessageBox.Show(T("powerPlanActiveUnknown", "The active power plan could not be determined."),
                    "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (string.Equals(selectedPlan.SchemeGuid, _powerPlanActiveGuid, StringComparison.OrdinalIgnoreCase))
                return;

            _powerPlanBusy = true;
            UpdatePowerPlanControls();

            ActivityLogScope activity = ActivityLogService.BeginGroup(
                "powerplan.activate", T("powerPlanActivityTitle", "Change Windows power plan"),
                T("powerPlanActivityDescription", "Change the active Windows power scheme."),
                "System", "Manual");
            Exception activityFailure = null;
            string failure = null;
            string previousGuid = _powerPlanActiveGuid;
            string appliedGuid = selectedPlan.SchemeGuid;
            string previousName = GetPowerPlanName(previousGuid);
            string appliedName = GetPowerPlanName(appliedGuid);
            bool succeeded = false;

            try
            {
                await ActivityLogService.RunBackgroundOperation(() =>
                {
                    string activeBefore;
                    string activeFailure;
                    if (!PowerPlanHelper.TryGetActiveSchemeGuid(out activeBefore, out activeFailure, T))
                    {
                        failure = activeFailure;
                        ActivityLogService.MarkFailure(T("powerPlanActivityTitle", "Change Windows power plan"), activeFailure);
                        return;
                    }

                    if (string.Equals(activeBefore, appliedGuid, StringComparison.OrdinalIgnoreCase))
                    {
                        succeeded = true;
                        previousGuid = activeBefore;
                        return;
                    }

                    previousGuid = activeBefore;
                    previousName = GetPowerPlanName(previousGuid);
                    string commandFailure;
                    bool commandSucceeded = PowerPlanHelper.TrySetActiveScheme(appliedGuid, out commandFailure, T);

                    // Verify the real system state even when powercfg reports an error or times out:
                    // it may have applied the plan before the process result became available.
                    string actualGuid;
                    string verificationFailure;
                    if (!PowerPlanHelper.TryGetActiveSchemeGuid(out actualGuid, out verificationFailure, T))
                    {
                        failure = string.IsNullOrWhiteSpace(commandFailure)
                            ? verificationFailure
                            : commandFailure + Environment.NewLine + verificationFailure;
                        ActivityLogService.MarkNonRestorable(
                            T("powerPlanActivityTitle", "Change Windows power plan"), appliedGuid,
                            T("powerPlanActivityUnknownState", "The activation command completed without a verifiable active scheme. Restoration is unavailable because the resulting state is unknown."));
                        ActivityLogService.MarkFailure(T("powerPlanActivityVerifyTitle", "Verify active power plan"), failure ?? T("powerPlanActiveUnknown", "The active power plan could not be determined."));
                        return;
                    }

                    if (string.Equals(actualGuid, appliedGuid, StringComparison.OrdinalIgnoreCase))
                    {
                        succeeded = true;
                        appliedGuid = actualGuid;
                        appliedName = GetPowerPlanName(appliedGuid);
                        PowerPlanHelper.RecordActivePlanChange(previousGuid, appliedGuid, previousName, appliedName);
                        if (!commandSucceeded) failure = commandFailure;
                        return;
                    }

                    if (string.Equals(actualGuid, activeBefore, StringComparison.OrdinalIgnoreCase))
                    {
                        failure = commandSucceeded
                            ? T("powerPlanActivityNotActivated", "Windows did not activate the selected power plan. The previous plan remains active.")
                            : commandFailure;
                        ActivityLogService.MarkFailure(T("powerPlanActivityVerifyTitle", "Verify active power plan"), failure ?? T("powerPlanApplyFailed", "Could not apply the selected power plan."));
                        return;
                    }

                    failure = commandSucceeded
                        ? T("powerPlanActivityUnexpected", "The active power plan changed to an unexpected scheme during activation.")
                        : string.Format(T("powerPlanActivityUnexpectedAfterFailure", "The activation command failed and the active plan changed to an unexpected scheme. {0}"), commandFailure ?? string.Empty);
                    ActivityLogService.MarkNonRestorable(
                        T("powerPlanActivityTitle", "Change Windows power plan"), actualGuid,
                        T("powerPlanActivityCannotAttribute", "The resulting active scheme differed from both the previous and requested plan. Optimizer cannot safely attribute the change or restore it automatically."));
                    ActivityLogService.MarkFailure(T("powerPlanActivityVerifyTitle", "Verify active power plan"), failure);
                }, T("powerPlanActivityTitle", "Change Windows power plan"));

                if (!succeeded && string.IsNullOrWhiteSpace(failure))
                    failure = T("powerPlanApplyFailed", "Could not apply the selected power plan.");
            }
            catch (Exception ex)
            {
                activityFailure = ex;
                failure = ex.Message;
                ActivityLogService.MarkFailure(T("powerPlanActivityTitle", "Change Windows power plan"), ex.Message);
                Logger.LogError("MainForm.PowerPlanApplyButton_Click", ex.Message, ex.StackTrace);
            }
            finally
            {
                if (activity != null) activity.Complete(activityFailure);
                _powerPlanBusy = false;
            }

            await RefreshPowerPlansAsync(false);
            if (succeeded)
            {
                _powerPlanStatus.Text = string.Format(T("powerPlanApplied", "Active: {0}"), GetPowerPlanName(appliedGuid));
                if (!string.IsNullOrWhiteSpace(failure))
                {
                    FluentMessageBox.Show(
                        T("powerPlanAppliedWithWarning", "The selected plan is active, but Windows reported an error while applying it.") + Environment.NewLine + failure,
                        "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            else
            {
                FluentMessageBox.Show(
                    T("powerPlanApplyFailed", "Could not apply the selected power plan.") + Environment.NewLine +
                    (string.IsNullOrWhiteSpace(failure) ? string.Empty : failure),
                    "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            UpdatePowerPlanControls();
        }

        async void PowerPlanAddUltimateButton_Click(object sender, EventArgs e)
        {
            if (_powerPlanBusy || _powerPlanLoading || _powerPlanUltimateAvailable) return;

            string confirmation = T("powerPlanUltimateConfirmation",
                "Create the Ultimate Performance power plan? This may increase power consumption, heat and fan noise, and reduce laptop battery life. The new plan will not be activated automatically.");
            if (FluentMessageBox.Show(confirmation, "Optimizer", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            _powerPlanBusy = true;
            _powerPlanCreatingUltimate = true;
            _powerPlanUltimateCreationNotice = null;
            _powerPlanUltimateFailureSummary = null;
            UpdatePowerPlanControls();

            ActivityLogScope activity = ActivityLogService.BeginGroup(
                "powerplan.create-ultimate-performance", T("powerPlanCreateActivityTitle", "Create Ultimate Performance plan"),
                T("powerPlanCreateActivityDescription", "Create the Windows Ultimate Performance power scheme without activating it."),
                "System", "Manual");
            Exception activityFailure = null;
            PowerPlanInfo createdPlan = null;
            bool alreadyExists = false;
            bool succeeded = false;
            string failure = null;
            string failureSummary = null;
            string trackingWarning = null;

            try
            {
                await ActivityLogService.RunBackgroundOperation(() =>
                {
                    succeeded = PowerPlanHelper.TryCreateUltimatePerformance(out createdPlan, out alreadyExists, out failure, out failureSummary, T);
                    if (!succeeded)
                    {
                        if (string.IsNullOrWhiteSpace(failure)) failure = T("powerPlanCreateFailed", "Could not create the Ultimate Performance power plan.");
                        ActivityLogService.MarkFailure(T("powerPlanCreateActivityTitle", "Create Ultimate Performance plan"), failure);
                        return;
                    }

                    if (!alreadyExists)
                    {
                        ActivityLogService.MarkNonRestorable(
                            T("powerPlanCreateActivityTitle", "Create Ultimate Performance plan"), createdPlan.SchemeGuid,
                            T("powerPlanActivityCreatedRetained", "The created power scheme is retained intentionally. Activity History does not delete power plans because users may customize or use them later."));
                    }
                }, T("powerPlanCreateActivityTitle", "Create Ultimate Performance plan"));

                if (succeeded && createdPlan != null)
                {
                    OptionsHelper.CurrentOptions.UltimatePerformancePlanGuid = createdPlan.SchemeGuid;
                    try
                    {
                        if (!OptionsHelper.SaveSettings())
                        {
                            string saveFailure = T("powerPlanSaveTrackingFailed", "The plan was created, but Optimizer could not save its identifier in the settings file.");
                            ActivityLogService.MarkFailure(T("powerPlanActivitySaveIdentifier", "Save Ultimate Performance plan identifier"), saveFailure);
                            trackingWarning = T("powerPlanSaveTrackingFailed",
                                "The plan was created, but Optimizer could not save its identifier. It will remain available, but may not be recognized automatically next time.");
                        }
                    }
                    catch (Exception ex)
                    {
                        ActivityLogService.MarkFailure(T("powerPlanActivitySaveIdentifier", "Save Ultimate Performance plan identifier"), ex.Message);
                        Logger.LogError("MainForm.PowerPlanAddUltimateButton_Click.SaveSettings", ex.Message, ex.StackTrace);
                        trackingWarning = T("powerPlanSaveTrackingFailed",
                            "The plan was created, but Optimizer could not save its identifier. It will remain available, but may not be recognized automatically next time.");
                    }
                }
            }
            catch (Exception ex)
            {
                activityFailure = ex;
                failure = ex.Message;
                ActivityLogService.MarkFailure(T("powerPlanCreateActivityTitle", "Create Ultimate Performance plan"), ex.Message);
                Logger.LogError("MainForm.PowerPlanAddUltimateButton_Click", ex.Message, ex.StackTrace);
            }
            finally
            {
                if (activity != null) activity.Complete(activityFailure);
                _powerPlanCreatingUltimate = false;
                _powerPlanBusy = false;
            }

            await RefreshPowerPlansAsync(false);
            if (_powerPlanUltimateAvailable)
            {
                _powerPlanUltimateCreationNotice = null;
                _powerPlanUltimateFailureSummary = null;
            }
            else if (succeeded && createdPlan != null)
            {
                _powerPlanUltimateCreationNotice = string.Format(T("powerPlanUltimatePreviouslyVerifiedButMissing", "powercfg initially verified {0}, but Optimizer could not confirm it on the latest refresh. Refresh again and check OEM or managed power policy."), createdPlan.SchemeGuid);
                _powerPlanUltimateFailureSummary = _powerPlanUltimateCreationNotice;
            }
            else
            {
                _powerPlanUltimateCreationNotice = failure;
                _powerPlanUltimateFailureSummary = string.IsNullOrWhiteSpace(failureSummary)
                    ? T("powerPlanUltimateCreationUnverified", "Windows did not confirm plan creation. See the creation details and Activity Logs for the powercfg result.")
                    : failureSummary;
            }
            RefreshPowerPlanStrings();
            UpdatePowerPlanControls();

            if (_powerPlanUltimateAvailable)
            {
                string message;
                MessageBoxIcon icon;
                if (!succeeded)
                {
                    message = T("powerPlanUltimateObservedDespiteError", "Windows now lists Ultimate Performance, although the creation command reported an error. The plan is available below and can be applied.");
                    icon = MessageBoxIcon.Warning;
                    if (!string.IsNullOrWhiteSpace(failure)) message += Environment.NewLine + Environment.NewLine + failure;
                }
                else
                {
                    message = alreadyExists
                        ? T("powerPlanUltimateAlreadyAvailable", "Ultimate Performance is already available.")
                        : T("powerPlanUltimateCreated", "Ultimate Performance is now available. Select it above and choose Apply plan to activate it.");
                    icon = MessageBoxIcon.Information;
                }
                if (!string.IsNullOrWhiteSpace(trackingWarning)) message += Environment.NewLine + Environment.NewLine + trackingWarning;

                FluentMessageBox.Show(message, "Optimizer", MessageBoxButtons.OK, icon);
            }
            else
            {
                string errorMessage = succeeded
                    ? T("powerPlanUltimatePostCreateUnverified", "powercfg returned success, but the latest Windows power-plan list did not confirm the new scheme.")
                    : T("powerPlanCreateFailed", "Could not create the Ultimate Performance power plan.");
                if (!string.IsNullOrWhiteSpace(failure)) errorMessage += Environment.NewLine + failure;
                FluentMessageBox.Show(errorMessage, "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void UpdatePowerPlanStatus()
        {
            if (_powerPlanStatus == null) return;
            if (!_powerPlanDiscoverySucceeded)
            {
                _powerPlanStatus.Text = T("powerPlanUnavailable", "Windows power plans could not be loaded.");
                return;
            }

            if (string.IsNullOrWhiteSpace(_powerPlanActiveGuid))
            {
                _powerPlanStatus.Text = T("powerPlanActiveUnknown", "The active power plan could not be determined.");
                return;
            }

            PowerPlanInfo activePlan = null;
            foreach (PowerPlanOptionView view in _powerPlanOptionViews)
            {
                if (string.Equals(view.Plan.SchemeGuid, _powerPlanActiveGuid, StringComparison.OrdinalIgnoreCase))
                {
                    activePlan = view.Plan;
                    break;
                }
            }

            string name = activePlan == null ? _powerPlanActiveGuid : activePlan.DisplayName;
            _powerPlanStatus.Text = string.Format(T("powerPlanActive", "Active: {0}"), name);
        }

        void UpdatePowerPlanControls()
        {
            if (_powerPlanCard == null) return;

            bool ready = _powerPlanDiscoverySucceeded && !_powerPlanLoading && !_powerPlanBusy;
            PowerPlanInfo selected = _powerPlanSelectedPlan;
            _powerPlanApplyButton.Enabled = ready && selected != null &&
                !string.IsNullOrWhiteSpace(_powerPlanActiveGuid) &&
                !string.Equals(selected.SchemeGuid, _powerPlanActiveGuid, StringComparison.OrdinalIgnoreCase);
            _powerPlanRefreshButton.Enabled = !_powerPlanLoading && !_powerPlanBusy;
            _powerPlanOptionsHost.Enabled = ready;
            // Keep this card visible after discovery even when the scheme already exists or
            // cannot be created, so the capability result is always explained in the tab.
            _powerPlanUltimateCard.Visible = true;
            bool canAttemptCreation = _powerPlanUltimateSupport == null || _powerPlanUltimateSupport.CanAttemptCreation;
            _powerPlanAddUltimateButton.Enabled = ready && !_powerPlanUltimateAvailable && canAttemptCreation;

            UpdateUltimatePerformanceStatus();
            LayoutPowerPlanPage();
        }

        void UpdateUltimatePerformanceStatus()
        {
            if (_powerPlanUltimateStatus == null || _powerPlanAddUltimateButton == null) return;

            string status;
            string fullStatus;
            LabelTone tone;
            string buttonText;

            if (_powerPlanCreatingUltimate)
            {
                status = T("powerPlanUltimateCreating", "Creating the scheme and verifying that Windows lists it…");
                fullStatus = status;
                tone = LabelTone.Accent;
                buttonText = T("powerPlanUltimateCreatingButton", "Creating…");
            }
            else if (_powerPlanLoading)
            {
                status = T("powerPlanUltimateChecking", "Checking Windows and device power capabilities…");
                fullStatus = status;
                tone = LabelTone.Accent;
                buttonText = T("powerPlanAddUltimate", "Test availability");
            }
            else if (_powerPlanUltimateAvailable)
            {
                status = T("powerPlanUltimateAvailableStatus", "Available in Windows. Select it above and choose Apply plan.");
                fullStatus = T("powerPlanUltimateAvailableDetails", "powercfg /list confirms that the scheme exists. Creation is complete, but this does not prove the device will accept every setting or that Control Panel will display it. If it is missing there, refresh Power Options and review OEM power-management software or managed power policy.");
                tone = LabelTone.Success;
                buttonText = T("powerPlanUltimateAlreadyAdded", "Already available");
            }
            else if (!string.IsNullOrWhiteSpace(_powerPlanUltimateCreationNotice))
            {
                status = string.IsNullOrWhiteSpace(_powerPlanUltimateFailureSummary)
                    ? T("powerPlanUltimateCreationUnverified", "Windows did not confirm plan creation. See the creation details and Activity Logs for the powercfg result.")
                    : _powerPlanUltimateFailureSummary;
                fullStatus = _powerPlanUltimateCreationNotice;
                tone = LabelTone.Danger;
                buttonText = T("powerPlanUltimateRetry", "Retry creation");
            }
            else if (!_powerPlanDiscoverySucceeded)
            {
                status = T("powerPlanUltimateCheckFailed", "Could not inspect installed power schemes. Refresh to retry.");
                fullStatus = status;
                tone = LabelTone.Warning;
                buttonText = T("powerPlanAddUltimate", "Add Ultimate Performance");
            }
            else
            {
                UltimatePerformanceSupportInfo support = _powerPlanUltimateSupport;
                UltimatePerformanceSupportState state = support == null
                    ? UltimatePerformanceSupportState.Unknown
                    : support.State;

                switch (state)
                {
                    case UltimatePerformanceSupportState.UnsupportedWindows:
                        status = T("powerPlanUltimateUnsupportedWindows", "Requires Windows 10 or Windows 11.");
                        fullStatus = status;
                        tone = LabelTone.NotApplicable;
                        buttonText = T("powerPlanUltimateNotAvailable", "Not available on this system");
                        break;
                    case UltimatePerformanceSupportState.UnsupportedBuild:
                        status = T("powerPlanUltimateUnsupportedBuild", "Requires Windows 10 version 1803 (build 17134) or later.");
                        fullStatus = status;
                        tone = LabelTone.NotApplicable;
                        buttonText = T("powerPlanUltimateNotAvailable", "Not available on this system");
                        break;
                    case UltimatePerformanceSupportState.UnsupportedServerMode:
                        status = T("powerPlanUltimateServerMode", "Windows Server: relaunch Optimizer with /unsafe to enable this operation.");
                        fullStatus = status;
                        tone = LabelTone.Warning;
                        buttonText = T("powerPlanUltimateNotAvailable", "Not available on this system");
                        break;
                    case UltimatePerformanceSupportState.ServerUnsafeMode:
                        status = T("powerPlanUltimateServerUnsafe", "Windows Server /unsafe mode: template support is not guaranteed. You can try; Optimizer will verify the result with powercfg.");
                        fullStatus = status;
                        tone = LabelTone.Warning;
                        buttonText = T("powerPlanAddUltimate", "Add Ultimate Performance");
                        break;
                    case UltimatePerformanceSupportState.ModernStandbyCaution:
                        status = T("powerPlanUltimateModernStandby", "S0 Modern Standby detected — legacy power plans may be restricted.");
                        fullStatus = T("powerPlanUltimateModernStandbyDetails", "This device uses the S0 low-power-idle model. Some systems expose only Balanced or restrict specialized schemes through firmware, OEM software or policy; other S0 devices can still create Ultimate Performance. This is a warning, not a definitive compatibility result. Optimizer will attempt the documented duplication command and only report success when powercfg /list confirms the new scheme.");
                        tone = LabelTone.Warning;
                        buttonText = T("powerPlanAddUltimate", "Test availability");
                        break;
                    case UltimatePerformanceSupportState.ReadyToAttempt:
                        string windowsName = support.WindowsName ?? "Windows 10/11";
                        string build = support.WindowsBuild.HasValue ? support.WindowsBuild.Value.ToString() : T("powerPlanUnknown", "Unknown");
                        status = string.Format(T("powerPlanUltimateSupported", "{0}, build {1}: prerequisites met; no S0 Modern Standby detected. Availability is not guaranteed."), windowsName, build);
                        fullStatus = status + " " + T("powerPlanUltimateEditionDetails", "This makes the scheme a reasonable candidate, not a guarantee. Edition alone is not a reliable blocker: reports show creation on Home editions as well. OEM firmware, managed policy or power-subsystem restrictions can still prevent creation or visibility. Test availability to duplicate the template; Optimizer verifies the generated GUID with powercfg /list and does not activate it automatically.");
                        tone = LabelTone.Warning;
                        buttonText = T("powerPlanAddUltimate", "Test availability");
                        break;
                    default:
                        status = T("powerPlanUltimateUnknown", "Windows cannot predict availability on this device. Test creation to find out.");
                        if (support != null && support.SupportsModernStandby == true)
                            fullStatus = status + " " + T("powerPlanUltimateUnknownS0", "S0 Modern Standby was detected. This is a caution only; it is not enough to rule out creation.");
                        else if (support != null && support.SupportsModernStandby == false)
                            fullStatus = status + " " + T("powerPlanUltimateUnknownNoS0", "S0 Modern Standby was not detected, but OEM firmware or policy can still restrict the scheme.");
                        else
                            fullStatus = status + " " + T("powerPlanUltimateUnknownCapability", "Windows could not report the S0 capability. Edition-based guesses are unreliable; the duplicate command and a fresh powercfg /list check are the authoritative test.");
                        tone = LabelTone.Warning;
                        buttonText = T("powerPlanAddUltimate", "Test availability");
                        break;
                }
            }

            string statusDetailsPreview = fullStatus;
            const int maximumPreviewLength = 640;
            if (statusDetailsPreview.Length > maximumPreviewLength)
                statusDetailsPreview = statusDetailsPreview.Substring(0, maximumPreviewLength) +
                    T("powerPlanStatusDetailsSuffix", "… See the creation result and Activity Logs for the complete diagnostic output.");

            _powerPlanUltimateStatus.Text = status;
            _powerPlanUltimateStatus.Tone = tone;
            _powerPlanUltimateStatus.Tag = statusDetailsPreview;
            _powerPlanUltimateStatus.AccessibleDescription = fullStatus;
            _powerPlanUltimateCard.AccessibleDescription = _powerPlanUltimateDescription.Text + " " + fullStatus;
            _powerPlanAddUltimateButton.Text = buttonText;
            _powerPlanAddUltimateButton.AccessibleName = buttonText;
            _powerPlanAddUltimateButton.AccessibleDescription = fullStatus;
        }

        string GetPowerPlanName(string schemeGuid)
        {
            foreach (PowerPlanOptionView view in _powerPlanOptionViews)
            {
                PowerPlanInfo plan = view.Plan;
                if (string.Equals(plan.SchemeGuid, schemeGuid, StringComparison.OrdinalIgnoreCase))
                    return plan.DisplayName ?? plan.Name;
            }

            if (string.Equals(schemeGuid, PowerPlanHelper.UltimatePerformanceSchemeGuid, StringComparison.OrdinalIgnoreCase))
                return T("powerPlanUltimate", "Ultimate Performance");
            return schemeGuid ?? string.Empty;
        }

        sealed class PowerPlanOptionView {
            internal PowerPlanInfo Plan;
            internal PowerPlanChoiceControl Row;
            internal MoonRadio Radio;
            internal FluentLabel Title;
            internal FluentLabel Detail;
        }
    }
}

namespace Optimizer {
    /// <summary>A compact, full-width Fluent-style selectable power-plan row.</summary>
    internal sealed class PowerPlanChoiceControl : Panel, IThemeable, IThemeContainer {
        readonly PowerPlanChoiceContentTable _content;
        bool _selected;
        bool _hovered;
        Palette _palette;

        internal MoonRadio Radio { get; private set; }
        internal FluentLabel Title { get; private set; }
        internal FluentLabel Detail { get; private set; }
        internal event EventHandler SelectionRequested;

        public Color ChildSurface { get { return SurfaceColor; } }

        internal Color SurfaceColor
        {
            get
            {
                Palette palette = _palette ?? ThemeManager.Current;
                return _selected
                    ? ColorMath.Blend(palette.Layer2, palette.Accent, palette.IsDark ? 0.20 : 0.12)
                    : (_hovered ? palette.Layer1Hover : palette.Layer2);
            }
        }

        internal bool Selected
        {
            get { return _selected; }
            set
            {
                if (_selected == value) return;
                _selected = value;
                UpdateChildSurface();
                Invalidate();
            }
        }

        void UpdateChildSurface()
        {
            Color surface = SurfaceColor;
            if (_content != null)
            {
                _content.BackColor = surface;
                _content.Invalidate(true);
            }
            if (Radio != null)
            {
                Radio.BackColor = surface;
                Radio.Invalidate();
            }
        }

        internal PowerPlanChoiceControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            DoubleBuffered = true;
            Height = Draw.SI(50);
            MinimumSize = new Size(0, Draw.SI(50));
            BackColor = Color.Transparent;
            Margin = Padding.Empty;
            Padding = Padding.Empty;
            TabStop = false;

            _content = new PowerPlanChoiceContentTable(this)
            {
                Name = "powerPlanChoiceContent",
                ColumnCount = 2,
                RowCount = 2,
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                Padding = new Padding(Draw.SI(10), Draw.SI(4), Draw.SI(10), Draw.SI(4)),
                BackColor = SurfaceColor,
                GrowStyle = TableLayoutPanelGrowStyle.FixedSize
            };
            _content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Draw.SI(30)));
            _content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _content.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(19)));
            _content.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(15)));

            Radio = new MoonRadio
            {
                Text = string.Empty,
                AutoSize = false,
                Size = new Size(Draw.SI(18), Draw.SI(18)),
                Anchor = AnchorStyles.None,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = SurfaceColor,
                TabStop = true
            };
            Title = new FluentLabel(Typography.Get(9.5f, Typography.Weight.Semibold), LabelTone.Primary)
            {
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                UseMnemonic = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = Color.Transparent
            };
            Detail = new FluentLabel(Typography.Get(8.2f, Typography.Weight.Regular), LabelTone.Secondary)
            {
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                UseMnemonic = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = Color.Transparent
            };

            _content.Controls.Add(Radio, 0, 0);
            _content.SetRowSpan(Radio, 2);
            _content.Controls.Add(Title, 1, 0);
            _content.Controls.Add(Detail, 1, 1);
            Controls.Add(_content);

            WireSelectionClick(this);
            WireSelectionClick(_content);
            WireSelectionClick(Title);
            WireSelectionClick(Detail);
            WireHover(this);
            WireHover(_content);
            WireHover(Title);
            WireHover(Detail);
            WireHover(Radio);
        }

        void WireSelectionClick(Control control)
        {
            control.Click += (sender, args) => SelectionRequested?.Invoke(this, EventArgs.Empty);
        }

        void WireHover(Control control)
        {
            control.MouseEnter += (sender, args) =>
            {
                if (_hovered) return;
                _hovered = true;
                UpdateChildSurface();
                Invalidate();
            };
            control.MouseLeave += (sender, args) =>
            {
                if (ClientRectangle.Contains(PointToClient(Control.MousePosition))) return;
                if (!_hovered) return;
                _hovered = false;
                UpdateChildSurface();
                Invalidate();
            };
        }

        public void ApplyTheme(Palette palette)
        {
            _palette = palette;
            BackColor = Color.Transparent;
            UpdateChildSurface();
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);

            Palette palette = _palette ?? ThemeManager.Current;
            if (palette == null || Width <= 0 || Height <= 0) return;

            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color border = _selected
                ? ColorMath.Blend(palette.Stroke, palette.Accent, 0.58)
                : palette.Stroke;

            RectangleF bounds = new RectangleF(0.5f, 0.5f, Math.Max(0, Width - 1f), Math.Max(0, Height - 1f));
            using (GraphicsPath path = Draw.RoundedRect(bounds, Draw.S(7)))
            using (SolidBrush brush = new SolidBrush(SurfaceColor))
            using (Pen pen = new Pen(border, Draw.S(1)))
            {
                graphics.FillPath(brush, path);
                graphics.DrawPath(pen, path);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            UpdateChildSurface();
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (!ClientRectangle.Contains(PointToClient(Control.MousePosition)))
            {
                _hovered = false;
                UpdateChildSurface();
                Invalidate();
            }
            base.OnMouseLeave(e);
        }
    }

    /// <summary>Opaque themed surface that preserves the option row's Fluent selection fill.</summary>
    internal sealed class PowerPlanChoiceContentTable : TableLayoutPanel, IThemeable, IThemeContainer {
        readonly PowerPlanChoiceControl _owner;

        internal PowerPlanChoiceContentTable(PowerPlanChoiceControl owner)
        {
            _owner = owner;
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public Color ChildSurface { get { return BackColor; } }

        public void ApplyTheme(Palette palette)
        {
            // ChoicePainter clears its own client area using Parent.BackColor. Keeping this
            // table transparent makes that clear operation render as black in WinForms.
            // Give the radio a real opaque surface matching the option card instead.
            BackColor = _owner.SurfaceColor;
            ForeColor = palette.TextPrimary;
        }
    }

    /// <summary>
    /// A table whose custom-painted descendants need a real surface color. FluentButton and
    /// MoonRadio clear their paint surface from Parent.BackColor; a transparent TableLayoutPanel
    /// therefore produces black/artefacted glyph and focus backgrounds.
    /// </summary>
    internal sealed class PowerPlanSurfaceTable : TableLayoutPanel, IThemeable, IThemeContainer {
        public Color ChildSurface { get { return BackColor; } }

        public void ApplyTheme(Palette palette)
        {
            Color surface = palette.WindowBg;
            for (Control ancestor = Parent; ancestor != null; ancestor = ancestor.Parent)
            {
                if (ancestor.BackColor.A == 255)
                {
                    surface = ancestor.BackColor;
                    break;
                }
            }

            BackColor = surface;
            ForeColor = palette.TextPrimary;
        }
    }
}

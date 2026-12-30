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
        Panel _powerPlanPageLayout;
        Panel _powerPlanHeader;
        FluentLabel _powerPlanPageTitle;
        FluentLabel _powerPlanPageDescription;
        CardPanel _powerPlanCard;
        TableLayoutPanel _powerPlanContent;
        TableLayoutPanel _powerPlanActionsPanel;
        FluentLabel _powerPlanTitle;
        FluentLabel _powerPlanDescription;
        FluentLabel _powerPlanStatus;
        FluentLabel _powerPlanEmptyState;
        Panel _powerPlanOptionsHost;
        readonly List<PowerPlanOptionView> _powerPlanOptionViews = new List<PowerPlanOptionView>();
        PowerPlanInfo _powerPlanSelectedPlan;
        FluentButton _powerPlanApplyButton;
        FluentButton _powerPlanRefreshButton;
        CardPanel _powerPlanUltimateCard;
        Panel _powerPlanUltimateContent;
        FluentLabel _powerPlanUltimateTitle;
        FluentLabel _powerPlanUltimateStatus;
        string _powerPlanUltimateDescription;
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
        bool _powerPlanLayoutInProgress;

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

            // A plain page panel owns the complete content bounds. Its height is measured
            // from the actual child controls and assigned to ScrollHost.AutoScrollMinSize.
            // Avoid TableLayoutPanel's fixed row allocation here: it can clip children when
            // the list grows after asynchronous plan discovery.
            _powerPlanScrollHost.AutoScroll = true;
            _powerPlanPageLayout = new Panel
            {
                Name = "powerPlanPageLayout",
                Location = Point.Empty,
                Size = new Size(Math.Max(1, _powerPlanScrollHost.ClientSize.Width), Draw.SI(300)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                AutoSize = false,
                Margin = Padding.Empty,
                Padding = new Padding(Draw.SI(16), Draw.SI(10), Draw.SI(16), Draw.SI(10)),
                BackColor = Color.Transparent
            };
            _powerPlanScrollHost.Controls.Add(_powerPlanPageLayout);
            _powerPlanScrollHost.ClientSizeChanged += PowerPlanScrollHost_ClientSizeChanged;

            _powerPlanHeader = new Panel
            {
                Name = "powerPlanHeader",
                Dock = DockStyle.None,
                AutoSize = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = Color.Transparent
            };
            _powerPlanPageTitle = CreatePowerPlanLabel("powerPlanPageTitle", 20f, Typography.Weight.Display, LabelTone.Primary);
            _powerPlanPageDescription = CreatePowerPlanLabel("powerPlanPageDescription", 9.5f, Typography.Weight.Regular, LabelTone.Secondary);
            _powerPlanHeader.Controls.Add(_powerPlanPageTitle);
            _powerPlanHeader.Controls.Add(_powerPlanPageDescription);
            _powerPlanPageLayout.Controls.Add(_powerPlanHeader);

            _powerPlanCard = new CardPanel
            {
                Name = "powerPlanCard",
                Dock = DockStyle.None,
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
            _powerPlanContent.RowStyles.Add(new RowStyle(SizeType.Absolute, 0F));
            _powerPlanContent.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(6)));
            _powerPlanContent.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(34)));

            _powerPlanTitle = CreatePowerPlanLabel("powerPlanTitle", 11.5f, Typography.Weight.Semibold, LabelTone.Primary);
            _powerPlanDescription = CreatePowerPlanLabel("powerPlanDescription", 9f, Typography.Weight.Regular, LabelTone.Secondary);
            // This panel is sized to the sum of the actual option-control bounds. It has no
            // internal scrolling and no automatic layout engine: the outer page ScrollHost
            // is the only scroll owner when the complete page exceeds the form viewport.
            _powerPlanOptionsHost = new Panel
            {
                Name = "powerPlanOptionsHost",
                AutoSize = false,
                Dock = DockStyle.Fill,
                AutoScroll = false,
                Margin = Padding.Empty,
                Padding = new Padding(Draw.SI(2)),
                BackColor = Color.Transparent,
                AccessibleRole = AccessibleRole.List,
                AccessibleName = T("powerPlanTitle", "Select a power plan"),
                TabStop = true
            };
            _powerPlanEmptyState = CreatePowerPlanLabel("powerPlanEmptyState", 9f, Typography.Weight.Regular, LabelTone.Secondary);
            _powerPlanEmptyState.Dock = DockStyle.None;
            _powerPlanEmptyState.Margin = Padding.Empty;
            _powerPlanEmptyState.Size = new Size(1, Draw.SI(36));
            _powerPlanEmptyState.Text = T("powerPlanLoading", "Loading available power plans…");
            _powerPlanOptionsHost.Controls.Add(_powerPlanEmptyState);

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
            _powerPlanPageLayout.Controls.Add(_powerPlanCard);

            // Keep the Ultimate Performance action directly above the available-plan list.
            // It is a full-width card rather than part of the page title/header, so its action
            // cannot be crowded out by localized heading text or responsive header sizing.
            _powerPlanUltimateCard = new CardPanel
            {
                Name = "powerPlanUltimateCard",
                Dock = DockStyle.None,
                AutoSize = false,
                Padding = new Padding(Draw.SI(10)),
                Margin = Padding.Empty,
                AccessibleRole = AccessibleRole.Grouping,
                Visible = true
            };
            _powerPlanUltimateContent = new Panel
            {
                Name = "powerPlanUltimateContent",
                Dock = DockStyle.Fill,
                AutoSize = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = Color.Transparent
            };
            _powerPlanUltimateTitle = CreatePowerPlanLabel("powerPlanUltimateTitle", 10.5f, Typography.Weight.Semibold, LabelTone.Primary);
            _powerPlanUltimateTitle.Dock = DockStyle.None;
            _powerPlanUltimateStatus = CreatePowerPlanLabel("powerPlanUltimateStatus", 8.2f, Typography.Weight.Regular, LabelTone.Warning);
            _powerPlanUltimateStatus.Dock = DockStyle.None;
            _powerPlanUltimateStatus.AutoEllipsis = false;
            _powerPlanUltimateStatus.TextAlign = ContentAlignment.TopLeft;
            _powerPlanUltimateStatus.AccessibleRole = AccessibleRole.StatusBar;
            _powerPlanUltimateStatus.AccessibleName = T("powerPlanUltimateAvailabilityAccessibleName", "Ultimate Performance availability");
            _powerPlanUltimateStatus.Cursor = Cursors.Help;
            _powerPlanUltimateStatus.TabStop = true;
            _powerPlanUltimateStatus.Margin = new Padding(0, Draw.SI(2), 0, 0);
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
                Kind = ButtonKind.Primary,
                Glyph = SidebarNav.Glyph.Add,
                GlyphAndText = true,
                Font = Typography.Get(9f, Typography.Weight.Semibold),
                AutoSize = false,
                Size = new Size(Draw.SI(208), Draw.SI(34)),
                MinimumSize = new Size(Draw.SI(150), Draw.SI(34)),
                Enabled = false,
                Visible = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                AccessibleRole = AccessibleRole.PushButton,
                Margin = Padding.Empty
            };
            _powerPlanUltimateContent.Controls.Add(_powerPlanUltimateTitle);
            _powerPlanUltimateContent.Controls.Add(_powerPlanAddUltimateButton);
            _powerPlanUltimateContent.Controls.Add(_powerPlanUltimateStatus);
            _powerPlanUltimateCard.Controls.Add(_powerPlanUltimateContent);
            _powerPlanPageLayout.Controls.Add(_powerPlanUltimateCard);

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
            LayoutPowerPlanPage();
        }

        void LayoutPowerPlanPage()
        {
            if (_powerPlanLayoutInProgress || _powerPlanPageLayout == null || _powerPlanScrollHost == null ||
                _powerPlanCard == null || _powerPlanContent == null || _powerPlanOptionsHost == null ||
                _powerPlanUltimateCard == null)
                return;

            _powerPlanLayoutInProgress = true;
            try
            {
                // Showing the vertical scrollbar reduces ClientSize.Width. Perform a second
                // pass after AutoScroll recalculates the viewport so the cards use the final width.
                for (int pass = 0; pass < 2; pass++)
                {
                    int viewportWidth = Math.Max(1, _powerPlanScrollHost.ClientSize.Width);
                    int contentWidth = Math.Max(1, viewportWidth - _powerPlanPageLayout.Padding.Horizontal);
                    int contentLeft = _powerPlanPageLayout.Padding.Left;
                    int y = _powerPlanPageLayout.Padding.Top;
                    int sectionGap = Draw.SI(8);

                    _powerPlanPageLayout.Width = viewportWidth;

                    int headerHeight = LayoutPowerPlanHeader(contentWidth);
                    _powerPlanHeader.SetBounds(contentLeft, y, contentWidth, headerHeight);
                    y += headerHeight + sectionGap;

                    int ultimateHeight = LayoutPowerPlanUltimateCard(contentWidth);
                    _powerPlanUltimateCard.SetBounds(contentLeft, y, contentWidth, ultimateHeight);
                    _powerPlanUltimateCard.PerformLayout();
                    y += ultimateHeight + sectionGap;

                    // Set the card width before measuring row widths. The option list uses
                    // the final client width of its parent card, then reports its exact height.
                    int fixedContentHeight = Draw.SI(22 + 18 + 6 + 6 + 34);
                    int initialCardHeight = _powerPlanCard.Padding.Vertical + fixedContentHeight + Draw.SI(40);
                    _powerPlanCard.SetBounds(contentLeft, y, contentWidth, initialCardHeight);
                    _powerPlanCard.PerformLayout();
                    _powerPlanContent.PerformLayout();

                    LayoutPowerPlanOptionRows();
                    int optionsHeight = GetPowerPlanOptionsContentHeight();
                    _powerPlanContent.RowStyles[3].SizeType = SizeType.Absolute;
                    _powerPlanContent.RowStyles[3].Height = optionsHeight;

                    int cardHeight = _powerPlanCard.Padding.Vertical + fixedContentHeight + optionsHeight;
                    _powerPlanCard.Height = cardHeight;
                    _powerPlanCard.PerformLayout();
                    _powerPlanContent.PerformLayout();
                    y += cardHeight + _powerPlanPageLayout.Padding.Bottom;

                    _powerPlanPageLayout.Height = Math.Max(y, _powerPlanScrollHost.ClientSize.Height);
                    _powerPlanScrollHost.AutoScrollMinSize = new Size(0, y);
                    _powerPlanScrollHost.PerformLayout();

                    if (_powerPlanScrollHost.ClientSize.Width == viewportWidth)
                        break;
                }
            }
            finally
            {
                _powerPlanLayoutInProgress = false;
            }
        }

        int LayoutPowerPlanHeader(int width)
        {
            if (_powerPlanHeader == null || _powerPlanPageLayout == null)
                return Draw.SI(54);

            width = Math.Max(1, width);
            int titleHeight = Draw.SI(32);
            int descriptionTop = Draw.SI(34);
            int descriptionHeight = Draw.SI(20);

            _powerPlanPageTitle.SetBounds(0, 0, width, titleHeight);
            _powerPlanPageDescription.SetBounds(0, descriptionTop, width, descriptionHeight);
            _powerPlanHeader.Height = descriptionTop + descriptionHeight;
            return Math.Max(Draw.SI(54), _powerPlanHeader.Height);
        }

        int LayoutPowerPlanUltimateCard(int width)
        {
            if (_powerPlanUltimateCard == null || _powerPlanUltimateTitle == null ||
                _powerPlanUltimateStatus == null || _powerPlanAddUltimateButton == null ||
                _powerPlanPageLayout == null)
                return Draw.SI(72);

            width = Math.Max(1, width);
            int innerWidth = Math.Max(1, width - _powerPlanUltimateCard.Padding.Horizontal);
            int buttonHeight = Draw.SI(34);
            int buttonWidth = Math.Min(Draw.SI(216), innerWidth);
            int titleHeight = Draw.SI(24);
            int gap = Draw.SI(6);
            bool stackButton = innerWidth < Draw.SI(390);

            int buttonTop = stackButton ? titleHeight + gap : 0;
            int statusTop = (stackButton ? buttonTop + buttonHeight : buttonHeight) + gap;
            int statusHeight = GetUltimatePerformanceStatusHeight(innerWidth);
            int contentHeight = statusTop + statusHeight;
            int cardHeight = _powerPlanUltimateCard.Padding.Vertical + contentHeight;

            _powerPlanUltimateTitle.SetBounds(0, 0,
                stackButton ? innerWidth : Math.Max(1, innerWidth - buttonWidth - gap), titleHeight);
            _powerPlanAddUltimateButton.SetBounds(innerWidth - buttonWidth, buttonTop,
                buttonWidth, buttonHeight);
            _powerPlanUltimateStatus.SetBounds(0, statusTop, innerWidth, statusHeight);
            _powerPlanUltimateCard.Height = cardHeight;

            return Math.Max(Draw.SI(72), cardHeight);
        }

        int GetUltimatePerformanceStatusHeight(int availableWidth)
        {
            string text = _powerPlanUltimateStatus.Text ?? string.Empty;
            if (string.IsNullOrEmpty(text)) return Draw.SI(22);

            TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            Size measured = TextRenderer.MeasureText(text, _powerPlanUltimateStatus.Font,
                new Size(Math.Max(1, availableWidth), 0), flags);
            return Math.Max(Draw.SI(22), measured.Height + Draw.SI(4));
        }

        static int GetPowerPlanOptionRowHeight()
        {
            return Draw.SI(62);
        }

        static int GetPowerPlanOptionRowGap()
        {
            return Draw.SI(6);
        }

        int GetPowerPlanOptionsContentHeight()
        {
            if (_powerPlanOptionsHost == null)
                return Draw.SI(40);

            int bottom = _powerPlanOptionsHost.Padding.Top;
            foreach (Control child in _powerPlanOptionsHost.Controls)
                bottom = Math.Max(bottom, child.Bottom + child.Margin.Bottom);

            return Math.Max(Draw.SI(40), bottom + _powerPlanOptionsHost.Padding.Bottom);
        }

        void LayoutPowerPlanOptionRows()
        {
            if (_powerPlanOptionsHost == null) return;

            int width = Math.Max(1, _powerPlanOptionsHost.ClientSize.Width -
                _powerPlanOptionsHost.Padding.Horizontal);
            int x = _powerPlanOptionsHost.Padding.Left;
            int y = _powerPlanOptionsHost.Padding.Top;

            foreach (Control child in _powerPlanOptionsHost.Controls)
            {
                y += child.Margin.Top;
                int childWidth = Math.Max(1, width - child.Margin.Horizontal);
                child.SetBounds(x + child.Margin.Left, y, childWidth, child.Height);
                y += child.Height + child.Margin.Bottom;
            }
        }

        void EnsurePowerPlanOptionVisible(PowerPlanChoiceControl row)
        {
            if (_powerPlanScrollHost == null || row == null || row.IsDisposed ||
                _powerPlanOptionsHost == null || !ReferenceEquals(row.Parent, _powerPlanOptionsHost))
                return;

            // The whole page owns scrolling; bring the selected nested row into that viewport.
            _powerPlanScrollHost.ScrollControlIntoView(row);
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

                bool isActive = !string.IsNullOrWhiteSpace(_powerPlanActiveGuid) &&
                    string.Equals(view.Plan.SchemeGuid, _powerPlanActiveGuid, StringComparison.OrdinalIgnoreCase);
                string state = isActive ? T("powerPlanOptionActive", "Currently active") : string.Empty;
                if (view.Plan.IsRecommended)
                {
                    string recommended = T("powerPlanRecommended", "Recommended");
                    state = string.IsNullOrEmpty(state) ? recommended : state + " · " + recommended;
                }
                if (string.IsNullOrEmpty(state)) state = T("powerPlanOptionAvailable", "Available");
                view.Row.TitleText = view.Plan.DisplayName;
                view.Row.DetailText = state;
                view.Row.Active = isActive;
                view.Row.AccessibleName = view.Plan.DisplayName;
                view.Row.AccessibleDescription = state;
                view.Row.Invalidate();
            }
            _powerPlanApplyButton.Text = T("powerPlanApply", "Apply plan");
            _powerPlanApplyButton.AccessibleName = _powerPlanApplyButton.Text;
            _powerPlanRefreshButton.Text = T("powerPlanRefresh", "Refresh");
            _powerPlanRefreshButton.AccessibleName = _powerPlanRefreshButton.Text;
            _powerPlanUltimateTitle.Text = T("powerPlanUltimateTitle", "Ultimate Performance");
            _powerPlanUltimateCard.AccessibleName = _powerPlanUltimateTitle.Text;
            _powerPlanUltimateDescription = T("powerPlanUltimateDescription",
                "Create this scheme only when explicitly requested. Higher power consumption, heat and fan noise may result.");
            _powerPlanUltimateCard.AccessibleDescription = _powerPlanUltimateDescription;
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

            _powerPlanOptionsHost.SuspendLayout();
            try
            {
                foreach (Control control in _powerPlanOptionsHost.Controls.Cast<Control>().ToArray())
                {
                    _powerPlanOptionsHost.Controls.Remove(control);
                    // The empty-state label is reused after later refreshes; never dispose it.
                    if (!ReferenceEquals(control, _powerPlanEmptyState))
                        control.Dispose();
                }

                _powerPlanOptionViews.Clear();

                if (plans == null || plans.Count == 0)
                {
                    _powerPlanEmptyState.Text = _powerPlanDiscoverySucceeded
                        ? T("powerPlanNoPlans", "Windows did not report any available power plans.")
                        : T("powerPlanUnavailable", "Windows power plans could not be loaded.");
                    _powerPlanEmptyState.Size = new Size(
                        Math.Max(1, _powerPlanOptionsHost.ClientSize.Width - _powerPlanOptionsHost.Padding.Horizontal),
                        Draw.SI(36));
                    _powerPlanEmptyState.Margin = Padding.Empty;
                    _powerPlanOptionsHost.Controls.Add(_powerPlanEmptyState);
                }
                else
                {
                    for (int i = 0; i < plans.Count; i++)
                    {
                        PowerPlanInfo plan = plans[i];
                        plan.DisplayName = PowerPlanHelper.GetDisplayName(plan, T);
                        PowerPlanOptionView view = new PowerPlanOptionView { Plan = plan };
                        view.Row = new PowerPlanChoiceControl
                        {
                            Name = "powerPlanOptionRow" + i,
                            Size = new Size(1, GetPowerPlanOptionRowHeight()),
                            Margin = new Padding(0, 0, 0,
                                i < plans.Count - 1 ? GetPowerPlanOptionRowGap() : 0),
                            TabIndex = i,
                            AccessibleRole = AccessibleRole.RadioButton,
                            AccessibleName = plan.DisplayName,
                            AccessibleDescription = plan.Name
                        };
                        view.Row.SelectionRequested += (sender, args) => SelectPowerPlan(view.Plan);
                        view.Row.NavigationRequested += PowerPlanOptionRow_NavigationRequested;
                        _powerPlanOptionsHost.Controls.Add(view.Row);
                        _powerPlanOptionViews.Add(view);
                    }
                }

                _powerPlanSelectedPlan = selectedPlan;
                foreach (PowerPlanOptionView view in _powerPlanOptionViews)
                {
                    bool selected = selectedPlan != null && string.Equals(
                        view.Plan.SchemeGuid, selectedPlan.SchemeGuid, StringComparison.OrdinalIgnoreCase);
                    view.Row.Selected = selected;
                }
            }
            finally
            {
                _powerPlanOptionsHost.ResumeLayout(true);
            }

            RefreshPowerPlanStrings();
            ThemeManager.Apply(_powerPlanOptionsHost);
            LayoutPowerPlanOptionRows();
            LayoutPowerPlanPage();
            PowerPlanOptionView selectedView = _powerPlanOptionViews.FirstOrDefault(view =>
                selectedPlan != null && string.Equals(view.Plan.SchemeGuid, selectedPlan.SchemeGuid,
                    StringComparison.OrdinalIgnoreCase));
            if (selectedView != null)
                EnsurePowerPlanOptionVisible(selectedView.Row);
        }

        void PowerPlanOptionRow_NavigationRequested(object sender, KeyEventArgs e)
        {
            PowerPlanChoiceControl currentRow = sender as PowerPlanChoiceControl;
            if (currentRow == null || _powerPlanOptionViews.Count == 0) return;

            int currentIndex = _powerPlanOptionViews.FindIndex(view => ReferenceEquals(view.Row, currentRow));
            if (currentIndex < 0) return;

            int nextIndex = currentIndex;
            switch (e.KeyCode)
            {
                case Keys.Up:
                    nextIndex = Math.Max(0, currentIndex - 1);
                    break;
                case Keys.Down:
                    nextIndex = Math.Min(_powerPlanOptionViews.Count - 1, currentIndex + 1);
                    break;
                case Keys.Home:
                    nextIndex = 0;
                    break;
                case Keys.End:
                    nextIndex = _powerPlanOptionViews.Count - 1;
                    break;
                default:
                    return;
            }

            e.Handled = true;
            e.SuppressKeyPress = true;
            SelectPowerPlan(_powerPlanOptionViews[nextIndex].Plan);
            _powerPlanOptionViews[nextIndex].Row.Focus();
            EnsurePowerPlanOptionVisible(_powerPlanOptionViews[nextIndex].Row);
        }

        void SelectPowerPlan(PowerPlanInfo selectedPlan)
        {
            if (selectedPlan == null) return;

            _powerPlanSelectedPlan = selectedPlan;
            foreach (PowerPlanOptionView view in _powerPlanOptionViews)
            {
                bool selected = string.Equals(view.Plan.SchemeGuid, selectedPlan.SchemeGuid,
                    StringComparison.OrdinalIgnoreCase);
                view.Row.Selected = selected;
            }

            _powerPlanOptionsHost.Invalidate(true);
            UpdatePowerPlanControls();
            PowerPlanOptionView selectedView = _powerPlanOptionViews.FirstOrDefault(view =>
                string.Equals(view.Plan.SchemeGuid, selectedPlan.SchemeGuid, StringComparison.OrdinalIgnoreCase));
            if (selectedView != null)
                EnsurePowerPlanOptionVisible(selectedView.Row);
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
            _powerPlanAddUltimateButton.Visible = true;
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

            string statusDetailsPreview = string.IsNullOrWhiteSpace(_powerPlanUltimateDescription)
                ? fullStatus
                : _powerPlanUltimateDescription + Environment.NewLine + fullStatus;
            const int maximumPreviewLength = 640;
            if (statusDetailsPreview.Length > maximumPreviewLength)
                statusDetailsPreview = statusDetailsPreview.Substring(0, maximumPreviewLength) +
                    T("powerPlanStatusDetailsSuffix", "… See the creation result and Activity Logs for the complete diagnostic output.");

            _powerPlanUltimateStatus.Text = status;
            _powerPlanUltimateStatus.Tone = tone;
            _powerPlanUltimateStatus.AutoEllipsis = false;
            _powerPlanUltimateStatus.Tag = statusDetailsPreview;
            _powerPlanUltimateStatus.AccessibleDescription = _powerPlanUltimateDescription + " " + fullStatus;
            _powerPlanUltimateCard.AccessibleDescription = _powerPlanUltimateDescription + " " + fullStatus;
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
        }
    }
}

namespace Optimizer {
    /// <summary>A self-contained, keyboard-accessible Fluent radio card for a Windows power scheme.</summary>
    internal sealed class PowerPlanChoiceControl : Control, IThemeable, IThemeContainer {
        bool _selected;
        bool _active;
        bool _hovered;
        Palette _palette;
        string _titleText = string.Empty;
        string _detailText = string.Empty;

        internal event EventHandler SelectionRequested;
        internal event EventHandler<KeyEventArgs> NavigationRequested;

        public Color ChildSurface { get { return SurfaceColor; } }

        internal string TitleText
        {
            get { return _titleText; }
            set
            {
                if (string.Equals(_titleText, value, StringComparison.Ordinal)) return;
                _titleText = value ?? string.Empty;
                Invalidate();
            }
        }

        internal string DetailText
        {
            get { return _detailText; }
            set
            {
                if (string.Equals(_detailText, value, StringComparison.Ordinal)) return;
                _detailText = value ?? string.Empty;
                Invalidate();
            }
        }

        internal Color SurfaceColor
        {
            get
            {
                Palette palette = _palette ?? ThemeManager.Current;
                if (_selected)
                    return ColorMath.Blend(palette.Layer2, palette.Accent, palette.IsDark ? 0.20 : 0.12);
                return _hovered ? palette.Layer1Hover : palette.Layer2;
            }
        }

        internal bool Active
        {
            get { return _active; }
            set
            {
                if (_active == value) return;
                _active = value;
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

        internal PowerPlanChoiceControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            DoubleBuffered = true;
            BackColor = Color.Transparent;
            Margin = Padding.Empty;
            TabStop = true;
        }

        public void ApplyTheme(Palette palette)
        {
            _palette = palette;
            BackColor = Color.Transparent;
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Up || key == Keys.Down || key == Keys.Home || key == Keys.End)
                return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                SelectionRequested?.Invoke(this, EventArgs.Empty);
            }
            else if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down ||
                e.KeyCode == Keys.Home || e.KeyCode == Keys.End)
            {
                NavigationRequested?.Invoke(this, e);
            }

            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && CanFocus)
                Focus();
            base.OnMouseDown(e);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            SelectionRequested?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (Parent != null)
            {
                using (SolidBrush brush = new SolidBrush(Parent.BackColor))
                    e.Graphics.FillRectangle(brush, ClientRectangle);
            }
            else
            {
                base.OnPaintBackground(e);
            }

            Palette palette = _palette ?? ThemeManager.Current;
            if (palette == null || Width <= 0 || Height <= 0) return;

            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            int inset = Draw.SI(1);
            RectangleF bounds = new RectangleF(inset + 0.5f, inset + 0.5f,
                Math.Max(0, Width - (inset * 2) - 1f), Math.Max(0, Height - (inset * 2) - 1f));
            Color border = _selected
                ? ColorMath.Blend(palette.Stroke, palette.Accent, 0.62)
                : (_hovered ? ColorMath.Blend(palette.Stroke, palette.Accent, 0.24) : palette.Stroke);

            using (GraphicsPath path = Draw.RoundedRect(bounds, Draw.S(8)))
            using (SolidBrush brush = new SolidBrush(SurfaceColor))
            using (Pen pen = new Pen(border, Draw.S(1)))
            {
                graphics.FillPath(brush, path);
                graphics.DrawPath(pen, path);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            Palette palette = _palette ?? ThemeManager.Current;
            if (palette == null || Width <= 0 || Height <= 0) return;

            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            int cardInset = Draw.SI(1);
            Rectangle card = new Rectangle(cardInset, cardInset,
                Math.Max(0, Width - cardInset * 2), Math.Max(0, Height - cardInset * 2));
            int radioSize = Draw.SI(18);
            int radioLeft = card.Left + Draw.SI(15);
            int radioTop = card.Top + (card.Height - radioSize) / 2;
            Rectangle radioBounds = new Rectangle(radioLeft, radioTop, radioSize, radioSize);
            Color radioColor = _selected ? palette.Accent : palette.TextSecondary;

            using (Pen radioPen = new Pen(radioColor, Draw.S(1.5f)))
            using (SolidBrush radioFill = new SolidBrush(SurfaceColor))
            {
                graphics.FillEllipse(radioFill, radioBounds);
                graphics.DrawEllipse(radioPen, radioBounds);
                if (_selected)
                {
                    int dotSize = Math.Max(Draw.SI(6), radioSize / 2);
                    Rectangle dot = new Rectangle(
                        radioBounds.Left + (radioSize - dotSize) / 2,
                        radioBounds.Top + (radioSize - dotSize) / 2,
                        dotSize, dotSize);
                    using (SolidBrush dotBrush = new SolidBrush(palette.Accent))
                        graphics.FillEllipse(dotBrush, dot);
                }
            }

            int textLeft = radioBounds.Right + Draw.SI(12);
            int textRight = card.Right - Draw.SI(12);
            int badgeWidth = 0;
            int badgeGap = 0;
            int titleTextRight = textRight - badgeWidth - badgeGap;
            int textWidth = Math.Max(0, titleTextRight - textLeft);
            int titleHeight = Draw.SI(21);
            int detailHeight = Draw.SI(17);
            int textGap = Draw.SI(2);
            int textTop = card.Top + Math.Max(0, (card.Height - titleHeight - detailHeight - textGap) / 2);
            Rectangle titleBounds = new Rectangle(textLeft, textTop, textWidth, titleHeight);
            Rectangle detailBounds = new Rectangle(textLeft, textTop + titleHeight + textGap, textWidth, detailHeight);

            TextRenderer.DrawText(graphics, _titleText, Typography.Get(9.5f, Typography.Weight.Semibold),
                titleBounds, palette.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            TextRenderer.DrawText(graphics, _detailText, Typography.Get(8.2f, Typography.Weight.Regular),
                detailBounds, _active ? Tones.Success(palette) : palette.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);


            if (Focused)
            {
                Rectangle focus = Rectangle.Inflate(card, -Draw.SI(5), -Draw.SI(5));
                ControlPaint.DrawFocusRectangle(graphics, focus, palette.AccentText, SurfaceColor);
            }
        }
    }

    /// <summary>
    /// A table whose custom-painted descendants need a real surface color. FluentButton clears
    /// its paint surface from Parent.BackColor; a transparent TableLayoutPanel therefore produces
    /// black or artefacted glyph and focus backgrounds.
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

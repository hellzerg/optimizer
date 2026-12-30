using Microsoft.Win32;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Optimizer {
    /// <summary>Searchable, themed view of Optimizer's append-only activity journal.</summary>
    internal sealed class ActivityHistoryControl : UserControl, IThemeable {
        readonly TableLayoutPanel _layout;
        readonly Label _title;
        readonly Label _subtitle;
        readonly Label _retentionLabel;
        readonly FlowLayoutPanel _summary;
        readonly TextBox _search;
        readonly FluentButton _categoryFilter;
        readonly FluentButton _outcomeFilter;
        readonly FluentButton _dateFilter;
        readonly FluentButton _retentionFilter;
        readonly List<FilterChoice> _categoryChoices = new List<FilterChoice>();
        ActivityChoicePopup _activeFilterPopup;
        string _selectedCategory = string.Empty;
        string _selectedOutcome = string.Empty;
        string _selectedDateRange = string.Empty;
        int _selectedRetentionDays = 365;
        readonly FluentButton _refreshButton;
        readonly FluentButton _exportButton;
        readonly SplitContainer _split;
        readonly DataGridView _grid;
        readonly Label _detailTitle;
        readonly FluentLabel _detailStatus;
        readonly Label _detailTimestamp;
        readonly TextBox _detailText;
        readonly Font _detailFont;
        readonly ActivityCopyButton _copyDetailsButton;
        readonly Panel _detailPanel;
        readonly Panel _detailTitleBar;
        readonly Label _emptyDetails;
        ActivityRowActionPopup _activeRowActionPopup;
        bool _restoring;
        readonly List<ActivityRecord> _records = new List<ActivityRecord>();
        readonly List<ActivityRecord> _visibleRecords = new List<ActivityRecord>();

        internal event Action<ActivityRecord> ActivityRestored;
        readonly System.Windows.Forms.Timer _refreshTimer;
        readonly System.Windows.Forms.Timer _searchTimer;
        int _reloadVersion;
        int _recordsChangeVersion;
        bool _hasLoadedRecords;
        bool _recordsDirty = true;
        bool _refreshTimerDisposed;
        ActivityRecord _selectedRecord;
        string _baseSubtitle = string.Empty;
        Func<string, string, string> _translate = (key, fallback) => fallback;
        bool _updatingGrid;
        bool _settingRetention;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")]
        static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, string lParam);
        bool _stringsReady;

        sealed class FilterChoice {
            internal readonly string Value;
            internal string Label;

            internal FilterChoice(string value, string label)
            {
                Value = value ?? string.Empty;
                Label = label ?? string.Empty;
            }

            public override string ToString() { return Label; }
        }

        void LayoutHeader(Panel header)
        {
            if (_title == null || _subtitle == null || _retentionFilter == null) return;
            int right = _retentionFilter.Width + _retentionLabel.Width + Draw.SI(18);
            int textWidth = Math.Max(Draw.SI(220), header.ClientSize.Width - right);
            _title.Location = new Point(0, 0);
            _title.Size = new Size(textWidth, Draw.SI(30));
            _subtitle.Location = new Point(0, Draw.SI(30));
            _subtitle.Size = new Size(textWidth, Math.Max(Draw.SI(24), header.ClientSize.Height - Draw.SI(30)));
            _retentionFilter.Location = new Point(Math.Max(0, header.ClientSize.Width - _retentionFilter.Width), Draw.SI(10));
            _retentionLabel.Location = new Point(Math.Max(0, _retentionFilter.Left - _retentionLabel.Width - Draw.SI(6)), Draw.SI(10));
        }

        void RetentionFilter_ChoiceSelected(FilterChoice choice)
        {
            if (_settingRetention || choice == null || OptionsHelper.CurrentOptions == null) return;

            int retentionDays;
            if (!int.TryParse(choice.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out retentionDays)) return;

            int previous = OptionsHelper.CurrentOptions.ActivityLogRetentionDays;
            try
            {
                _settingRetention = true;
                OptionsHelper.CurrentOptions.ActivityLogRetentionDays = retentionDays;
                OptionsHelper.SaveSettings();
                _selectedRetentionDays = retentionDays;
                UpdateFilterButtonTexts();
                Task.Run(() => ActivityLogService.ApplyRetentionPolicy()).ContinueWith(task =>
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    try
                    {
                        BeginInvoke((MethodInvoker)(() =>
                        {
                            if (IsDisposed || Disposing) return;
                            if (Visible) ReloadRecords();
                            else _recordsDirty = true;
                            UpdateStorageWarning();
                        }));
                    }
                    catch (InvalidOperationException) { }
                }, TaskScheduler.Default);
            }
            catch (Exception ex)
            {
                OptionsHelper.CurrentOptions.ActivityLogRetentionDays = previous;
                _selectedRetentionDays = previous;
                UpdateFilterButtonTexts();
                FluentMessageBox.Show(FindForm(), "The activity retention setting could not be saved.\r\n\r\n" + ex.Message,
                    "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                _settingRetention = false;
            }
        }

        void ShowFilterChoices(FluentButton anchor, IList<FilterChoice> choices, string selectedValue, Action<FilterChoice> onSelected)
        {
            if (anchor == null || anchor.IsDisposed || choices == null || choices.Count == 0) return;
            Form owner = FindForm();
            if (owner == null || owner.IsDisposed) return;

            if (_activeFilterPopup != null && !_activeFilterPopup.IsDisposed)
                _activeFilterPopup.Close();

            ActivityChoicePopup popup = new ActivityChoicePopup(anchor, choices, selectedValue, onSelected);
            _activeFilterPopup = popup;
            popup.FormClosed += (s, e) =>
            {
                if (ReferenceEquals(_activeFilterPopup, popup)) _activeFilterPopup = null;
                popup.Dispose();
            };
            popup.Show(owner);
        }

        List<FilterChoice> GetOutcomeChoices()
        {
            return new List<FilterChoice>
            {
                new FilterChoice(string.Empty, T("activityAllResults", "All results")),
                new FilterChoice(ActivityOutcome.Applied, T("activityApplied", "Applied")),
                new FilterChoice(ActivityOutcome.Completed, T("activityCompleted", "Completed")),
                new FilterChoice(ActivityOutcome.Partial, T("activityPartial", "Partial")),
                new FilterChoice(ActivityOutcome.Failed, T("activityFailed", "Failed")),
                new FilterChoice(ActivityOutcome.Interrupted, T("activityInterrupted", "Interrupted")),
                new FilterChoice("Restored", T("activityRestored", "Restored"))
            };
        }

        List<FilterChoice> GetDateChoices()
        {
            return new List<FilterChoice>
            {
                new FilterChoice(string.Empty, T("activityAnyTime", "Any time")),
                new FilterChoice("24h", T("activityLast24Hours", "Last 24 hours")),
                new FilterChoice("7d", T("activityLast7Days", "Last 7 days")),
                new FilterChoice("30d", T("activityLast30Days", "Last 30 days"))
            };
        }

        List<FilterChoice> GetRetentionChoices()
        {
            return new List<FilterChoice>
            {
                new FilterChoice("30", T("activityRetention30", "30 days")),
                new FilterChoice("90", T("activityRetention90", "90 days")),
                new FilterChoice("180", T("activityRetention180", "180 days")),
                new FilterChoice("365", T("activityRetention365", "365 days")),
                new FilterChoice("0", T("activityRetentionForever", "Keep forever"))
            };
        }

        void UpdateFilterButtonTexts()
        {
            if (_categoryFilter == null) return;

            if (_categoryChoices.Count > 0 && string.IsNullOrEmpty(_categoryChoices[0].Value))
                _categoryChoices[0].Label = T("activityAllCategories", "All categories");

            FilterChoice category = _categoryChoices.FirstOrDefault(choice => string.Equals(choice.Value, _selectedCategory, StringComparison.OrdinalIgnoreCase));
            string categoryText = string.IsNullOrEmpty(_selectedCategory)
                ? T("activityAllCategories", "All categories")
                : category == null ? _selectedCategory : category.Label;
            FilterChoice outcome = GetOutcomeChoices().FirstOrDefault(choice => string.Equals(choice.Value, _selectedOutcome, StringComparison.OrdinalIgnoreCase));
            FilterChoice date = GetDateChoices().FirstOrDefault(choice => string.Equals(choice.Value, _selectedDateRange, StringComparison.OrdinalIgnoreCase));
            FilterChoice retention = GetRetentionChoices().FirstOrDefault(choice => string.Equals(choice.Value, _selectedRetentionDays.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase));

            _categoryFilter.Text = T("activityCategory", "Category") + ": " + categoryText + "  ▾";
            _outcomeFilter.Text = T("activityResult", "Result") + ": " + (outcome == null ? T("activityAllResults", "All results") : outcome.Label) + "  ▾";
            _dateFilter.Text = T("activityDateTime", "Date & time") + ": " + (date == null ? T("activityAnyTime", "Any time") : date.Label) + "  ▾";
            _retentionFilter.Text = (retention == null ? T("activityRetention365", "365 days") : retention.Label) + "  ▾";

            _categoryFilter.Kind = string.IsNullOrEmpty(_selectedCategory) ? ButtonKind.Standard : ButtonKind.Primary;
            _outcomeFilter.Kind = string.IsNullOrEmpty(_selectedOutcome) ? ButtonKind.Standard : ButtonKind.Primary;
            _dateFilter.Kind = string.IsNullOrEmpty(_selectedDateRange) ? ButtonKind.Standard : ButtonKind.Primary;
            _retentionFilter.Kind = ButtonKind.Standard;
        }

        internal ActivityHistoryControl()
        {
            Dock = DockStyle.Fill;
            BackColor = ThemeManager.Current.WindowBg;
            Padding = new Padding(Draw.SI(20));
            Font = Typography.Get(9.5f, Typography.Weight.Regular);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);

            _layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = Color.Transparent,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(62)));
            _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(82)));
            _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Draw.SI(70)));
            _layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(_layout);

            Panel header = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = Padding.Empty };
            _title = CreateLabel(15f, Typography.Weight.Semibold, LabelTone.Primary);
            _subtitle = CreateLabel(9.2f, Typography.Weight.Regular, LabelTone.Secondary);
            _retentionFilter = CreateFilterButton(Draw.SI(148));
            _retentionLabel = CreateLabel(8.3f, Typography.Weight.Regular, LabelTone.Secondary);
            _retentionLabel.Text = "Keep history";
            _retentionLabel.TextAlign = ContentAlignment.MiddleRight;
            _retentionLabel.Size = new Size(Draw.SI(84), Draw.SI(28));
            _retentionFilter.Name = "activityRetention";
            _retentionFilter.AccessibleName = "Activity history retention";
            _selectedRetentionDays = OptionsHelper.CurrentOptions == null ? 365 : OptionsHelper.CurrentOptions.ActivityLogRetentionDays;
            _retentionFilter.Click += (s, e) => ShowFilterChoices(_retentionFilter, GetRetentionChoices(), _selectedRetentionDays.ToString(CultureInfo.InvariantCulture), RetentionFilter_ChoiceSelected);
            header.Controls.Add(_subtitle);
            header.Controls.Add(_title);
            header.Controls.Add(_retentionLabel);
            header.Controls.Add(_retentionFilter);
            header.Resize += (s, e) => LayoutHeader(header);
            LayoutHeader(header);
            UpdateFilterButtonTexts();
            _layout.Controls.Add(header, 0, 0);

            _summary = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoScroll = true,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 0, 0, Draw.SI(8)),
                Padding = Padding.Empty
            };
            _layout.Controls.Add(_summary, 0, 1);
            AddSummaryCard("Total activities", "0", "summaryTotal", LabelTone.Primary);
            AddSummaryCard("Applied", "0", "summaryApplied", LabelTone.Success);
            AddSummaryCard("Failed / partial", "0", "summaryFailed", LabelTone.Warning);
            AddSummaryCard("Restorable", "0", "summaryRestorable", LabelTone.Accent);
            AddSummaryCard("Restart required", "0", "summaryRestart", LabelTone.Warning);

            Panel filters = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = Padding.Empty };
            _search = new TextBox
            {
                Name = "activitySearch",
                AccessibleName = "Search activity history",
                AccessibleDescription = T("activitySearchDescription", "Search activity names, categories, outcomes and affected resources."),
                Font = Typography.Get(9.5f, Typography.Weight.Regular),
                BorderStyle = BorderStyle.FixedSingle,
                Width = Draw.SI(230),
                Height = Draw.SI(30),
                Anchor = AnchorStyles.Left | AnchorStyles.Top
            };
            SetCue(_search, "Search activity, tweak or resource");
            _search.TextChanged += (s, e) =>
            {
                if (_searchTimer == null) { RefreshGrid(); return; }
                _searchTimer.Stop();
                _searchTimer.Start();
            };
            filters.Controls.Add(_search);

            _categoryFilter = CreateFilterButton(Draw.SI(178));
            _categoryFilter.Name = "activityCategoryFilter";
            _categoryFilter.AccessibleName = "Filter activity by category";
            _categoryFilter.Click += (s, e) => ShowFilterChoices(_categoryFilter, _categoryChoices, _selectedCategory, choice =>
            {
                _selectedCategory = choice == null ? string.Empty : choice.Value;
                UpdateFilterButtonTexts();
                RefreshGrid();
            });
            filters.Controls.Add(_categoryFilter);

            _outcomeFilter = CreateFilterButton(Draw.SI(164));
            _outcomeFilter.Name = "activityOutcomeFilter";
            _outcomeFilter.AccessibleName = "Filter activity by result";
            _outcomeFilter.Click += (s, e) => ShowFilterChoices(_outcomeFilter, GetOutcomeChoices(), _selectedOutcome, choice =>
            {
                _selectedOutcome = choice == null ? string.Empty : choice.Value;
                UpdateFilterButtonTexts();
                RefreshGrid();
            });
            filters.Controls.Add(_outcomeFilter);

            _dateFilter = CreateFilterButton(Draw.SI(178));
            _dateFilter.Name = "activityDateFilter";
            _dateFilter.AccessibleName = "Filter activity by date";
            _dateFilter.Click += (s, e) => ShowFilterChoices(_dateFilter, GetDateChoices(), _selectedDateRange, choice =>
            {
                _selectedDateRange = choice == null ? string.Empty : choice.Value;
                UpdateFilterButtonTexts();
                RefreshGrid();
            });
            filters.Controls.Add(_dateFilter);
            _categoryChoices.Add(new FilterChoice(string.Empty, "All categories"));
            UpdateFilterButtonTexts();

            _refreshButton = new FluentButton
            {
                Text = "Refresh",
                Kind = ButtonKind.Standard,
                Font = Typography.Get(9f, Typography.Weight.Semibold),
                Size = new Size(Draw.SI(88), Draw.SI(32)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _refreshButton.Click += (s, e) => ReloadRecords();
            filters.Controls.Add(_refreshButton);

            _exportButton = new FluentButton
            {
                Text = "Export",
                Kind = ButtonKind.Subtle,
                Font = Typography.Get(9f, Typography.Weight.Semibold),
                Size = new Size(Draw.SI(82), Draw.SI(32)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _exportButton.Click += (s, e) => ExportRecords();
            filters.Controls.Add(_exportButton);

            filters.Resize += (s, e) => LayoutFilters(filters);
            LayoutFilters(filters);
            _layout.Controls.Add(filters, 0, 2);

            _split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterWidth = Draw.SI(8),
                BackColor = ThemeManager.Current.WindowBg,
                BorderStyle = BorderStyle.None,
                Margin = Padding.Empty
            };
            _layout.Controls.Add(_split, 0, 3);

            _grid = new DataGridView
            {
                Name = "activityGrid",
                AccessibleName = "Activity history",
                AccessibleDescription = T("activityGridDescription", "Select an activity to inspect its details. Use the context menu to restore a previous configuration when available."),
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                MultiSelect = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoGenerateColumns = false,
                VirtualMode = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = ThemeManager.Current.Layer1,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                EnableHeadersVisualStyles = false,
                GridColor = ThemeManager.Current.Stroke,
                Font = Typography.Get(8.7f, Typography.Weight.Regular),
                RowTemplate = { Height = Draw.SI(34) }
            };
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "time", HeaderText = "Date & time", FillWeight = 22, MinimumWidth = Draw.SI(118) });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "setting", HeaderText = "Setting", FillWeight = 30, MinimumWidth = Draw.SI(150) });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "category", HeaderText = "Category", FillWeight = 16, MinimumWidth = Draw.SI(86) });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "change", HeaderText = "Change", FillWeight = 16, MinimumWidth = Draw.SI(88) });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "result", HeaderText = "Result", FillWeight = 16, MinimumWidth = Draw.SI(86) });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "restore", HeaderText = "Restore", FillWeight = 12, MinimumWidth = Draw.SI(78) });
            _grid.SelectionChanged += (s, e) => SelectGridRecord();
            _grid.CellValueNeeded += Grid_CellValueNeeded;
            _grid.CellToolTipTextNeeded += Grid_CellToolTipTextNeeded;
            _grid.CellFormatting += Grid_CellFormatting;
            _grid.CellMouseDown += Grid_CellMouseDown;
            _grid.KeyDown += Grid_KeyDown;
            _split.Panel1.Controls.Add(_grid);

            _detailPanel = new Panel { Dock = DockStyle.Fill, BackColor = ThemeManager.Current.WindowBg, Padding = new Padding(Draw.SI(14), Draw.SI(8), Draw.SI(4), Draw.SI(4)) };
            _detailTitle = CreateLabel(11.5f, Typography.Weight.Semibold, LabelTone.Primary);
            // Bounds are managed by LayoutDetailTitleBar so the copy glyph always has its own hit target.
            _detailTitle.Dock = DockStyle.None;
            _detailTitle.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _detailStatus = CreateLabel(9f, Typography.Weight.Semibold, LabelTone.Secondary);
            _detailStatus.Dock = DockStyle.Top;
            _detailStatus.Height = Draw.SI(24);
            _detailTimestamp = CreateLabel(8.5f, Typography.Weight.Regular, LabelTone.Secondary);
            _detailTimestamp.Dock = DockStyle.Top;
            _detailTimestamp.Height = Draw.SI(24);
            _detailFont = new Font("Consolas", 10.5f, FontStyle.Regular, GraphicsUnit.Point);
            _detailText = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                WordWrap = true,
                ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.FixedSingle,
                Dock = DockStyle.Fill,
                Font = _detailFont,
                BackColor = ThemeManager.Current.Layer1,
                ForeColor = ThemeManager.Current.TextPrimary
            };
            _emptyDetails = CreateLabel(9f, Typography.Weight.Regular, LabelTone.Secondary);
            _emptyDetails.Text = "Select an activity to inspect its details.";
            _emptyDetails.Dock = DockStyle.Fill;
            _emptyDetails.TextAlign = ContentAlignment.MiddleCenter;

            _detailTitleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = Draw.SI(30),
                BackColor = _detailPanel.BackColor
            };
            _copyDetailsButton = new ActivityCopyButton
            {
                Size = new Size(Draw.SI(28), Draw.SI(26)),
                AccessibleName = T("activityCopyDetails", "Copy activity details"),
                AccessibleDescription = T("activityCopyDetailsDescription", "Copies the complete activity details to the clipboard."),
                AccessibleRole = AccessibleRole.PushButton,
                Enabled = false
            };
            _copyDetailsButton.Click += (s, e) => CopyDetails();
            _detailTitleBar.Controls.Add(_detailTitle);
            _detailTitleBar.Controls.Add(_copyDetailsButton);
            _copyDetailsButton.Visible = true;
            _copyDetailsButton.BringToFront();
            _detailTitleBar.Resize += (s, e) => LayoutDetailTitleBar(_detailTitleBar);
            LayoutDetailTitleBar(_detailTitleBar);

            _detailPanel.Controls.Add(_detailText);
            _detailPanel.Controls.Add(_emptyDetails);
            _detailPanel.Controls.Add(_detailTimestamp);
            _detailPanel.Controls.Add(_detailStatus);
            _detailPanel.Controls.Add(_detailTitleBar);
            _split.Panel2.Controls.Add(_detailPanel);

            _split.SizeChanged += (s, e) => AdjustSplitter();
            _stringsReady = true;
            _refreshTimer = new System.Windows.Forms.Timer { Interval = 300 };
            _refreshTimer.Tick += (s, e) =>
            {
                _refreshTimer.Stop();
                if (Visible) ReloadRecords();
            };
            _searchTimer = new System.Windows.Forms.Timer { Interval = 180 };
            _searchTimer.Tick += (s, e) =>
            {
                _searchTimer.Stop();
                if (Visible) RefreshGrid();
            };
            RefreshDetails(null);
            ApplyTheme(ThemeManager.Current);
            ActivityLogService.RecordsChanged += ActivityLogService_RecordsChanged;
            Load += (s, e) => { AdjustSplitter(); ReloadRecords(); };
            VisibleChanged += (s, e) =>
            {
                if (Visible && IsHandleCreated && (_recordsDirty || !_hasLoadedRecords)) ReloadRecords();
            };
        }

        FluentLabel CreateLabel(float size, Typography.Weight weight, LabelTone tone)
        {
            return new FluentLabel(Typography.Get(size, weight), tone) { AutoSize = false, BackColor = Color.Transparent };
        }

        FluentButton CreateFilterButton(int width)
        {
            return new FluentButton
            {
                Kind = ButtonKind.Standard,
                Font = Typography.Get(8.5f, Typography.Weight.Regular),
                Width = width,
                Height = Draw.SI(32),
                Padding = new Padding(Draw.SI(4), 0, Draw.SI(4), 0),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                AccessibleRole = AccessibleRole.PushButton
            };
        }

        sealed class ActivityRowActionPopup : Form {
            internal ActivityRowActionPopup(Point screenLocation, string command, Action onClick)
            {
                Palette palette = ThemeManager.Current;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                KeyPreview = true;
                BackColor = palette.Stroke;
                Padding = new Padding(Draw.SI(1));
                Size = new Size(Draw.SI(238), Draw.SI(42));
                MinimumSize = Size;
                MaximumSize = Size;

                Panel surface = new Panel
                {
                    Dock = DockStyle.Fill,
                    BackColor = palette.Layer1,
                    Padding = new Padding(Draw.SI(4))
                };
                FluentButton action = new FluentButton
                {
                    Text = command,
                    Kind = ButtonKind.Subtle,
                    Font = Typography.Get(8.7f, Typography.Weight.Semibold),
                    Dock = DockStyle.Fill,
                    AccessibleRole = AccessibleRole.MenuItem,
                    AccessibleName = command,
                    TabStop = true
                };
                action.Click += (s, e) =>
                {
                    Close();
                    if (onClick != null) onClick();
                };
                surface.Controls.Add(action);
                Controls.Add(surface);

                KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Escape)
                    {
                        Close();
                        e.Handled = true;
                    }
                };
                Shown += (s, e) =>
                {
                    Deactivate += (sender, args) =>
                    {
                        if (!IsDisposed && Visible) Close();
                    };
                    action.Focus();
                };

                Rectangle workingArea = Screen.FromPoint(screenLocation).WorkingArea;
                Point location = screenLocation;
                if (location.X + Width > workingArea.Right) location.X = workingArea.Right - Width;
                if (location.X < workingArea.Left) location.X = workingArea.Left;
                if (location.Y + Height > workingArea.Bottom) location.Y = Math.Max(workingArea.Top, location.Y - Height);
                Location = location;
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams parameters = base.CreateParams;
                    parameters.ClassStyle |= 0x00020000;
                    return parameters;
                }
            }
        }

        sealed class ActivityCopyButton : Button, IThemeable {
            bool _hover;
            bool _pressed;

            internal ActivityCopyButton()
            {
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
                BackColor = Parent != null ? Parent.BackColor : palette.WindowBg;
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
                Color surface = Parent != null ? Parent.BackColor : palette.WindowBg;
                g.Clear(surface);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                if (_hover || _pressed)
                {
                    using (GraphicsPath background = Draw.RoundedRect(bounds, Draw.S(4f)))
                    using (SolidBrush fill = new SolidBrush(_pressed ? palette.ControlPressed : palette.ControlHover))
                        g.FillPath(fill, background);
                }

                Color glyphColor = _hover || _pressed ? palette.TextPrimary : palette.TextSecondary;
                using (Pen glyph = new Pen(glyphColor, Draw.S(1.55f))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                })
                {
                    float cx = Width / 2f;
                    float cy = Height / 2f;
                    RectangleF rear = new RectangleF(cx - Draw.S(0.5f), cy - Draw.S(7f), Draw.S(10f), Draw.S(12f));
                    RectangleF front = new RectangleF(cx - Draw.S(7f), cy - Draw.S(1f), Draw.S(10f), Draw.S(12f));
                    using (GraphicsPath rearPath = Draw.RoundedRect(rear, Draw.S(1.5f)))
                        g.DrawPath(glyph, rearPath);
                    using (GraphicsPath frontPath = Draw.RoundedRect(front, Draw.S(1.5f)))
                    {
                        Color buttonSurface = _pressed ? palette.ControlPressed : (_hover ? palette.ControlHover : surface);
                        using (SolidBrush cover = new SolidBrush(buttonSurface)) g.FillPath(cover, frontPath);
                        g.DrawPath(glyph, frontPath);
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

        sealed class ActivityChoicePopup : Form {
            internal ActivityChoicePopup(Control anchor, IList<FilterChoice> choices, string selectedValue, Action<FilterChoice> onSelected)
            {
                Palette palette = ThemeManager.Current;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                KeyPreview = true;
                BackColor = palette.Stroke;
                Padding = new Padding(Draw.SI(1));
                Font = Typography.Get(8.8f, Typography.Weight.Regular);

                int width = Math.Max(Draw.SI(164), anchor.Width);
                int itemHeight = Draw.SI(28);
                int itemGap = Draw.SI(2);
                int desiredHeight = Draw.SI(14) + choices.Count * (itemHeight + itemGap);
                int height = Math.Min(Draw.SI(260), Math.Max(Draw.SI(56), desiredHeight));
                Size = new Size(width, height);
                MinimumSize = new Size(width, Draw.SI(56));

                Panel surface = new Panel
                {
                    Dock = DockStyle.Fill,
                    BackColor = palette.Layer1,
                    Padding = new Padding(Draw.SI(6))
                };
                Controls.Add(surface);

                FlowLayoutPanel list = new FlowLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    FlowDirection = FlowDirection.TopDown,
                    WrapContents = false,
                    AutoScroll = true,
                    BackColor = palette.Layer1,
                    Margin = Padding.Empty,
                    Padding = Padding.Empty
                };
                surface.Controls.Add(list);

                foreach (FilterChoice choice in choices)
                {
                    bool selected = string.Equals(choice.Value, selectedValue ?? string.Empty, StringComparison.OrdinalIgnoreCase);
                    FluentButton option = new FluentButton
                    {
                        Text = choice.Label,
                        Kind = selected ? ButtonKind.Primary : ButtonKind.Subtle,
                        Font = Typography.Get(8.5f, selected ? Typography.Weight.Semibold : Typography.Weight.Regular),
                        Size = new Size(Math.Max(Draw.SI(120), width - Draw.SI(14)), itemHeight),
                        Margin = new Padding(0, 0, 0, itemGap),
                        Padding = new Padding(Draw.SI(4), 0, Draw.SI(4), 0),
                        AccessibleRole = AccessibleRole.RadioButton,
                        AccessibleName = choice.Label,
                        TabStop = true
                    };
                    option.Click += (s, e) =>
                    {
                        if (onSelected != null) onSelected(choice);
                        DialogResult = DialogResult.OK;
                        Close();
                    };
                    list.Controls.Add(option);
                }

                KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Escape)
                    {
                        DialogResult = DialogResult.Cancel;
                        Close();
                        e.Handled = true;
                    }
                };
                Shown += (s, e) =>
                {
                    Deactivate += (sender, args) =>
                    {
                        if (!IsDisposed && Visible) Close();
                    };
                    if (list.Controls.Count > 0) list.Controls[0].Focus();
                };

                Rectangle workingArea = Screen.FromControl(anchor).WorkingArea;
                Point anchorLocation = anchor.PointToScreen(Point.Empty);
                Point location = new Point(anchorLocation.X, anchorLocation.Y + anchor.Height);
                if (location.X + Width > workingArea.Right) location.X = workingArea.Right - Width;
                if (location.X < workingArea.Left) location.X = workingArea.Left;
                if (location.Y + Height > workingArea.Bottom)
                    location.Y = Math.Max(workingArea.Top, anchorLocation.Y - Height);
                Location = location;
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams parameters = base.CreateParams;
                    parameters.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                    return parameters;
                }
            }
        }

        void AddSummaryCard(string title, string initialValue, string name, LabelTone tone)
        {
            CardPanel card = new CardPanel
            {
                Name = name,
                Size = new Size(Draw.SI(190), Draw.SI(68)),
                Margin = new Padding(0, 0, Draw.SI(10), 0)
            };
            FluentLabel value = CreateLabel(17f, Typography.Weight.Semibold, tone);
            value.Name = name + "Value";
            value.Text = initialValue;
            value.Location = new Point(Draw.SI(12), Draw.SI(7));
            value.Size = new Size(Draw.SI(150), Draw.SI(27));
            FluentLabel caption = CreateLabel(8.3f, Typography.Weight.Regular, LabelTone.Secondary);
            caption.Name = name + "Caption";
            caption.Text = title;
            caption.Location = new Point(Draw.SI(12), Draw.SI(38));
            caption.Size = new Size(Draw.SI(165), Draw.SI(20));
            card.Controls.Add(value);
            card.Controls.Add(caption);
            _summary.Controls.Add(card);
        }

        void LayoutFilters(Panel panel)
        {
            if (_search == null) return;
            int y = Draw.SI(2);
            int x = 0;
            int gap = Draw.SI(8);
            _search.Location = new Point(x, y);
            x += _search.Width + gap;
            _categoryFilter.Location = new Point(x, y);
            x += _categoryFilter.Width + gap;
            _outcomeFilter.Location = new Point(x, y);
            x += _outcomeFilter.Width + gap;
            _dateFilter.Location = new Point(x, y);
            x += _dateFilter.Width + gap;

            int buttonWidth = _refreshButton.Width + _exportButton.Width + gap;
            if (x + buttonWidth <= panel.ClientSize.Width)
            {
                _refreshButton.Location = new Point(panel.ClientSize.Width - buttonWidth, y - Draw.SI(1));
                _exportButton.Location = new Point(panel.ClientSize.Width - _exportButton.Width, y - Draw.SI(1));
            }
            else
            {
                _refreshButton.Location = new Point(Math.Max(0, panel.ClientSize.Width - buttonWidth), Draw.SI(36));
                _exportButton.Location = new Point(Math.Max(0, panel.ClientSize.Width - _exportButton.Width), Draw.SI(36));
            }
        }

        void AdjustSplitter()
        {
            int available = _split.ClientSize.Width - _split.SplitterWidth;
            if (available < Draw.SI(360)) return;

            int desired = available >= Draw.SI(900)
                ? Math.Min(Draw.SI(760), available - Draw.SI(320))
                : (int)(available * 0.62f);
            desired = Math.Max(_split.Panel1MinSize, Math.Min(desired, available - _split.Panel2MinSize));
            if (desired > 0 && _split.SplitterDistance != desired)
            {
                try { _split.SplitterDistance = desired; }
                catch (ArgumentOutOfRangeException) { }
                catch (InvalidOperationException) { }
            }
        }

        internal void RefreshStrings(string title, string subtitle, string searchHint, Func<string, string, string> translate)
        {
            if (!_stringsReady) return;
            _translate = translate ?? ((key, fallback) => fallback);
            _title.Text = title;
            _search.AccessibleName = searchHint ?? T("activitySearchHint", "Search activity, tweak or resource");
            _search.AccessibleDescription = T("activitySearchDescription", "Search activity names, categories, outcomes and affected resources.");
            _categoryFilter.AccessibleName = T("activityFilterCategory", "Filter activity by category");
            _outcomeFilter.AccessibleName = T("activityFilterResult", "Filter activity by result");
            _dateFilter.AccessibleName = T("activityFilterDate", "Filter activity by date");
            _retentionFilter.AccessibleName = T("activityRetentionLabel", "Activity history retention");
            _grid.AccessibleName = title ?? T("activityHistoryTitle", "Activity Logs");
            _grid.AccessibleDescription = T("activityGridDescription", "Select an activity to inspect its details. Use the context menu to restore a previous configuration when available.");
            _baseSubtitle = subtitle ?? string.Empty;
            UpdateStorageWarning();
            SetCue(_search, searchHint);
            _refreshButton.Text = T("activityRefresh", "Refresh");
            _exportButton.Text = T("activityExport", "Export");
            _copyDetailsButton.AccessibleName = T("activityCopyDetails", "Copy activity details");
            _copyDetailsButton.AccessibleDescription = T("activityCopyDetailsDescription", "Copies the complete activity details to the clipboard.");
            _emptyDetails.Text = T("activitySelectDetails", "Select an activity to inspect its details.");
            _retentionLabel.Text = T("activityRetentionLabel", "Keep history");
            UpdateFilterButtonTexts();

            SetSummaryCaption("summaryTotal", T("activityTotal", "Total activities"));
            SetSummaryCaption("summaryApplied", T("activityApplied", "Applied"));
            SetSummaryCaption("summaryFailed", T("activityFailedPartial", "Failed / partial"));
            SetSummaryCaption("summaryRestorable", T("activityRestorable", "Restorable"));
            SetSummaryCaption("summaryRestart", T("activityRestartRequired", "Restart required"));
            _grid.Columns[0].HeaderText = T("activityDateTime", "Date & time");
            _grid.Columns[1].HeaderText = T("activitySetting", "Setting");
            _grid.Columns[2].HeaderText = T("activityCategory", "Category");
            _grid.Columns[3].HeaderText = T("activityChange", "Change");
            _grid.Columns[4].HeaderText = T("activityResult", "Result");
            _grid.Columns[5].HeaderText = T("activityRestoreColumn", "Restore");
            RefreshGrid();
        }

        string T(string key, string fallback)
        {
            return _translate == null ? fallback : _translate(key, fallback);
        }


        void SetSummaryCaption(string name, string text)
        {
            foreach (Control control in _summary.Controls)
            {
                Control found = FindNamed(control, name + "Caption");
                if (found != null) { found.Text = text; return; }
            }
        }

        void ActivityLogService_RecordsChanged(object sender, EventArgs e)
        {
            if (IsDisposed || Disposing) return;
            Interlocked.Increment(ref _recordsChangeVersion);
            _recordsDirty = true;
            if (!IsHandleCreated) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((MethodInvoker)ScheduleReload); }
                catch (InvalidOperationException) { }
                return;
            }
            ScheduleReload();
        }

        void ScheduleReload()
        {
            if (IsDisposed || Disposing || !Visible || _refreshTimerDisposed || _refreshTimer == null) return;
            _refreshTimer.Stop();
            _refreshTimer.Start();
        }

        void ReloadRecords()
        {
            if (IsDisposed || Disposing) return;
            string selectedId = _selectedRecord == null ? null : _selectedRecord.Id;
            int version = ++_reloadVersion;
            int changeVersion = Interlocked.CompareExchange(ref _recordsChangeVersion, 0, 0);

            Task.Run(() => ActivityLogService.GetRecords()).ContinueWith(task =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((MethodInvoker)(() =>
                    {
                        if (IsDisposed || Disposing || version != _reloadVersion) return;
                        if (task.IsFaulted)
                        {
                            UpdateStorageWarning();
                            return;
                        }

                        _records.Clear();
                        _records.AddRange(task.Result);
                        _hasLoadedRecords = true;
                        _recordsDirty = false;
                        if (changeVersion != Interlocked.CompareExchange(ref _recordsChangeVersion, 0, 0))
                            _recordsDirty = true;
                        UpdateStorageWarning();
                        PopulateCategoryFilter();
                        UpdateSummary();
                        RefreshGrid(selectedId);
                        if (_recordsDirty && Visible) ScheduleReload();
                    }));
                }
                catch (InvalidOperationException) { }
            }, TaskScheduler.Default);
        }

        void UpdateStorageWarning()
        {
            if (_subtitle == null) return;

            string error = ActivityLogService.LastWriteError;
            if (string.IsNullOrWhiteSpace(error))
            {
                _subtitle.Text = _baseSubtitle;
                _subtitle.ForeColor = ThemeManager.Current.TextSecondary;
                return;
            }

            string message = error.Replace("\r", " ").Replace("\n", " ");
            if (message.Length > 150) message = message.Substring(0, 147) + "…";
            _subtitle.Text = T("activityStorageWarning", "Activity log storage warning: ") + message;
            _subtitle.ForeColor = Tones.Warning(ThemeManager.Current);
        }

        void PopulateCategoryFilter()
        {
            string selected = _selectedCategory;
            List<string> categories = _records.Select(record => record.Category)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            _categoryChoices.Clear();
            _categoryChoices.Add(new FilterChoice(string.Empty, T("activityAllCategories", "All categories")));
            foreach (string category in categories) _categoryChoices.Add(new FilterChoice(category, category));

            if (!_categoryChoices.Any(choice => string.Equals(choice.Value, selected, StringComparison.OrdinalIgnoreCase)))
                _selectedCategory = string.Empty;

            UpdateFilterButtonTexts();
        }

        void UpdateSummary()
        {
            int applied = 0;
            int failed = 0;
            int restorable = 0;
            int restartRequired = 0;
            foreach (ActivityRecord record in _records)
            {
                if (record.Outcome == ActivityOutcome.Applied) applied++;
                if (record.Outcome == ActivityOutcome.Failed || record.Outcome == ActivityOutcome.Partial || record.Outcome == ActivityOutcome.Interrupted) failed++;
                if (record.CanRestore && !record.IsRestored) restorable++;
                if (record.RestartRequired) restartRequired++;
            }

            SetSummary("summaryTotal", _records.Count.ToString(CultureInfo.CurrentCulture));
            SetSummary("summaryApplied", applied.ToString(CultureInfo.CurrentCulture));
            SetSummary("summaryFailed", failed.ToString(CultureInfo.CurrentCulture));
            SetSummary("summaryRestorable", restorable.ToString(CultureInfo.CurrentCulture));
            SetSummary("summaryRestart", restartRequired.ToString(CultureInfo.CurrentCulture));
        }

        void SetSummary(string name, string value)
        {
            foreach (Control control in _summary.Controls)
            {
                Control found = FindNamed(control, name + "Value");
                if (found != null) { found.Text = value; return; }
            }
        }

        static Control FindNamed(Control parent, string name)
        {
            foreach (Control child in parent.Controls)
            {
                if (string.Equals(child.Name, name, StringComparison.Ordinal)) return child;
            }
            return null;
        }

        void RefreshGrid(string selectedId = null)
        {
            if (_grid == null || _grid.IsDisposed) return;
            IEnumerable<ActivityRecord> query = _records;
            string search = (_search.Text ?? string.Empty).Trim();
            if (search.Length > 0)
            {
                query = query.Where(record => Contains(record.DisplayName, search) || Contains(record.TweakId, search) ||
                    Contains(record.Description, search) || Contains(record.Category, search) || Contains(record.FailureSummary, search) ||
                    (record.ResourceChanges != null && record.ResourceChanges.Any(change => Contains(change.ResourceName, search) || Contains(change.ValueName, search) || Contains(change.Details, search))));
            }

            string category = _selectedCategory;
            if (!string.IsNullOrWhiteSpace(category))
                query = query.Where(record => string.Equals(record.Category, category, StringComparison.OrdinalIgnoreCase));

            string outcome = _selectedOutcome;
            if (string.Equals(outcome, "Restored", StringComparison.OrdinalIgnoreCase))
                query = query.Where(record => record.IsRestored);
            else if (!string.IsNullOrWhiteSpace(outcome))
                query = query.Where(record => string.Equals(record.Outcome, outcome, StringComparison.OrdinalIgnoreCase));

            DateTime cutoff = DateTime.MinValue;
            string range = _selectedDateRange;
            if (range == "24h") cutoff = DateTime.UtcNow.AddHours(-24);
            else if (range == "7d") cutoff = DateTime.UtcNow.AddDays(-7);
            else if (range == "30d") cutoff = DateTime.UtcNow.AddDays(-30);
            if (cutoff != DateTime.MinValue) query = query.Where(record => record.StartedAtUtc >= cutoff);

            List<ActivityRecord> filtered = query.OrderByDescending(record => record.StartedAtUtc).ToList();
            _updatingGrid = true;
            try
            {
                _grid.ClearSelection();
                _grid.CurrentCell = null;
                _visibleRecords.Clear();
                _visibleRecords.AddRange(filtered);
                _grid.RowCount = _visibleRecords.Count;

                int selectedIndex = -1;
                if (!string.IsNullOrEmpty(selectedId))
                    selectedIndex = _visibleRecords.FindIndex(record => string.Equals(record.Id, selectedId, StringComparison.Ordinal));
                if (selectedIndex < 0 && _visibleRecords.Count > 0) selectedIndex = 0;

                if (selectedIndex >= 0)
                {
                    _grid.CurrentCell = _grid.Rows[selectedIndex].Cells[0];
                    _grid.Rows[selectedIndex].Selected = true;
                }
                else
                {
                    _selectedRecord = null;
                    RefreshDetails(null);
                }
                _grid.Invalidate();
            }
            finally { _updatingGrid = false; }
            SelectGridRecord();
        }

        void Grid_CellValueNeeded(object sender, DataGridViewCellValueEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _visibleRecords.Count) return;
            ActivityRecord record = _visibleRecords[e.RowIndex];
            switch (e.ColumnIndex)
            {
                case 0: e.Value = record.StartedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture); break;
                case 1: e.Value = record.DisplayName; break;
                case 2: e.Value = record.Category; break;
                case 3: e.Value = FormatToggleChange(record); break;
                case 4: e.Value = GetOutcomeLabel(record); break;
                case 5: e.Value = record.IsRestored ? T("activityRestored", "Restored") : record.CanRestore ? T("activityYes", "Yes") : T("activityNo", "No"); break;
            }
        }

        void Grid_CellToolTipTextNeeded(object sender, DataGridViewCellToolTipTextNeededEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _visibleRecords.Count || e.ColumnIndex != 5) return;
            ActivityRecord record = _visibleRecords[e.RowIndex];
            e.ToolTipText = record.CanRestore && !record.IsRestored
                ? T("activityRestoreHint", "Right-click to restore the previous configuration")
                : T("activityRestoreUnavailableHint", "A safe restoration snapshot is not available.");
        }

        static bool Contains(string value, string search)
        {
            return !string.IsNullOrEmpty(value) && value.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        string FormatToggleChange(ActivityRecord record)
        {
            if (record.IsGroup) return T("activityGroupedOperation", "Grouped operation");
            if (!record.PreviousToggleState.HasValue || !record.RequestedToggleState.HasValue) return "—";
            string change = (record.PreviousToggleState.Value ? T("activityOn", "On") : T("activityOff", "Off")) + " → " +
                (record.RequestedToggleState.Value ? T("activityOn", "On") : T("activityOff", "Off"));
            if (record.ResultingToggleState.HasValue && record.ResultingToggleState.Value != record.RequestedToggleState.Value)
                change += " (" + T("activityActual", "actual") + ": " +
                    (record.ResultingToggleState.Value ? T("activityOn", "On") : T("activityOff", "Off")) + ")";
            return change;
        }

        string GetOutcomeLabel(ActivityRecord record)
        {
            if (record.IsRestored) return T("activityRestored", "Restored");
            if (record.Outcome == ActivityOutcome.Partial) return T("activityPartial", "Partial");
            if (record.Outcome == ActivityOutcome.Failed) return T("activityFailed", "Failed");
            if (record.Outcome == ActivityOutcome.Interrupted) return T("activityInterrupted", "Interrupted");
            if (record.Outcome == ActivityOutcome.Applied) return T("activityApplied", "Applied");
            if (record.Outcome == ActivityOutcome.Running) return T("activityRunning", "Running");
            return T("activityCompleted", "Completed");
        }

        void Grid_CellMouseDown(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right || e.RowIndex < 0 || e.RowIndex >= _grid.Rows.Count)
                return;

            DataGridViewRow row = _grid.Rows[e.RowIndex];
            ActivityRecord record = _visibleRecords[e.RowIndex];
            _grid.ClearSelection();
            row.Selected = true;
            if (e.ColumnIndex >= 0 && e.ColumnIndex < row.Cells.Count)
                _grid.CurrentCell = row.Cells[e.ColumnIndex];
            SelectGridRecord();

            if (record != null && record.CanRestore && !record.IsRestored)
                ShowRestoreActionPopup(Cursor.Position, record);
        }

        void Grid_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Apps && !(e.KeyCode == Keys.F10 && e.Shift)) return;
            ActivityRecord record = _selectedRecord;
            if (record == null || !record.CanRestore || record.IsRestored) return;

            Rectangle cellBounds = Rectangle.Empty;
            if (_grid.CurrentCell != null)
                cellBounds = _grid.GetCellDisplayRectangle(_grid.CurrentCell.ColumnIndex, _grid.CurrentCell.RowIndex, true);
            Point location = cellBounds.IsEmpty
                ? _grid.PointToScreen(new Point(Draw.SI(12), Draw.SI(12)))
                : _grid.PointToScreen(new Point(cellBounds.Left + Draw.SI(24), cellBounds.Bottom));
            ShowRestoreActionPopup(location, record);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }

        void ShowRestoreActionPopup(Point screenLocation, ActivityRecord record)
        {
            if (record == null || !record.CanRestore || record.IsRestored || _restoring) return;
            Form owner = FindForm();
            if (owner == null || owner.IsDisposed) return;

            if (_activeRowActionPopup != null && !_activeRowActionPopup.IsDisposed)
                _activeRowActionPopup.Close();

            ActivityRowActionPopup popup = new ActivityRowActionPopup(
                screenLocation,
                T("activityRestore", "Restore previous configuration"),
                () => RestoreRecord(record));
            _activeRowActionPopup = popup;
            popup.FormClosed += (s, e) =>
            {
                if (ReferenceEquals(_activeRowActionPopup, popup)) _activeRowActionPopup = null;
                popup.Dispose();
            };
            popup.Show(owner);
        }

        void LayoutDetailTitleBar(Panel titleBar)
        {
            if (titleBar == null || _detailTitle == null || _copyDetailsButton == null) return;
            int buttonWidth = _copyDetailsButton.Width;
            _detailTitle.Bounds = new Rectangle(0, 0,
                Math.Max(0, titleBar.ClientSize.Width - buttonWidth - Draw.SI(8)), titleBar.ClientSize.Height);
            _copyDetailsButton.Bounds = new Rectangle(
                Math.Max(0, titleBar.ClientSize.Width - buttonWidth),
                Math.Max(0, (titleBar.ClientSize.Height - _copyDetailsButton.Height) / 2),
                buttonWidth, _copyDetailsButton.Height);
            _copyDetailsButton.BringToFront();
        }

        void CopyDetails()
        {
            if (_detailText == null || string.IsNullOrEmpty(_detailText.Text)) return;
            try
            {
                Clipboard.SetText(_detailText.Text);
            }
            catch (Exception ex)
            {
                FluentMessageBox.Show(FindForm(), "The activity details could not be copied.\r\n\r\n" + ex.Message,
                    "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void Grid_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _visibleRecords.Count) return;
            ActivityRecord record = _visibleRecords[e.RowIndex];

            if (e.ColumnIndex == 4)
                e.CellStyle.ForeColor = GetOutcomeTone(record) == LabelTone.Success ? Tones.Success(ThemeManager.Current) :
                    GetOutcomeTone(record) == LabelTone.Warning ? Tones.Warning(ThemeManager.Current) : ThemeManager.Current.TextSecondary;
            else if (e.ColumnIndex == 5)
                e.CellStyle.ForeColor = record.CanRestore && !record.IsRestored ? Tones.Success(ThemeManager.Current) : ThemeManager.Current.TextSecondary;
        }

        void SelectGridRecord()
        {
            if (_updatingGrid || _grid.CurrentCell == null) return;
            int rowIndex = _grid.CurrentCell.RowIndex;
            if (rowIndex < 0 || rowIndex >= _visibleRecords.Count) return;
            ActivityRecord record = _visibleRecords[rowIndex];
            if (ReferenceEquals(_selectedRecord, record)) return;
            _selectedRecord = record;
            RefreshDetails(_selectedRecord);
        }

        void RefreshDetails(ActivityRecord record)
        {
            bool selected = record != null;
            _detailTitle.Text = selected ? record.DisplayName : T("activityDetailsTitle", "Activity details");
            _detailStatus.Text = selected ? GetOutcomeLabel(record) + (record.CanRestore && !record.IsRestored ? "  ·  " + T("activityRestorable", "Restorable") : string.Empty) : string.Empty;
            _detailStatus.Tone = selected ? GetOutcomeTone(record) : LabelTone.Secondary;
            _detailTimestamp.Text = selected ? record.StartedAtUtc.ToLocalTime().ToString("dddd, dd MMMM yyyy · HH:mm:ss", CultureInfo.CurrentCulture) : string.Empty;
            _emptyDetails.Visible = !selected;
            _detailText.Visible = selected;
            _copyDetailsButton.Enabled = selected && !string.IsNullOrEmpty(_detailText.Text);
            _detailText.Text = selected ? BuildDetails(record) : string.Empty;
            _copyDetailsButton.Enabled = selected && !string.IsNullOrEmpty(_detailText.Text);
        }

        static LabelTone GetOutcomeTone(ActivityRecord record)
        {
            if (record.IsRestored || record.Outcome == ActivityOutcome.Applied) return LabelTone.Success;
            if (record.Outcome == ActivityOutcome.Failed || record.Outcome == ActivityOutcome.Partial || record.Outcome == ActivityOutcome.Interrupted) return LabelTone.Warning;
            if (record.Outcome == ActivityOutcome.Running) return LabelTone.Accent;
            return LabelTone.Secondary;
        }

        string BuildDetails(ActivityRecord record)
        {
            StringBuilder details = new StringBuilder();
            details.AppendLine(T("activitySection", "Activity"));
            details.AppendLine(new string('-', 32));
            details.AppendLine(T("activityId", "ID") + ": " + record.Id);
            if (!string.IsNullOrWhiteSpace(record.ParentActivityId))
                details.AppendLine(T("activityParent", "Parent activity") + ": " + record.ParentActivityId);
            if (!string.IsNullOrWhiteSpace(record.RestoreOfActivityId))
                details.AppendLine(T("activityRestoreOf", "Restores activity") + ": " + record.RestoreOfActivityId);
            if (!string.IsNullOrWhiteSpace(record.RestoredByActivityId))
                details.AppendLine(T("activityRestoredBy", "Restored by activity") + ": " + record.RestoredByActivityId);
            details.AppendLine(T("activityTweak", "Tweak") + ": " + record.TweakId);
            details.AppendLine(T("activityCategory", "Category") + ": " + record.Category);
            details.AppendLine(T("activitySource", "Source") + ": " + GetSourceLabel(record.Source));
            details.AppendLine(T("activityOptimizer", "Optimizer") + ": " + record.AppVersion);
            details.AppendLine(T("activityWindows", "Windows") + ": " + record.WindowsVersion);
            if (record.PreviousToggleState.HasValue && record.RequestedToggleState.HasValue)
                details.AppendLine(T("activityToggle", "Toggle") + ": " + (record.PreviousToggleState.Value ? T("activityOn", "On") : T("activityOff", "Off")) +
                    " -> " + (record.RequestedToggleState.Value ? T("activityOn", "On") : T("activityOff", "Off")));
            if (record.ResultingToggleState.HasValue)
                details.AppendLine(T("activityActual", "Actual state") + ": " +
                    (record.ResultingToggleState.Value ? T("activityOn", "On") : T("activityOff", "Off")));
            details.AppendLine(T("activityOutcome", "Outcome") + ": " + GetOutcomeLabel(record));
            if (record.CompletedAtUtc.HasValue)
                details.AppendLine(T("activityCompletedAt", "Completed") + ": " + record.CompletedAtUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture));
            details.AppendLine(T("activityRestoration", "Restoration") + ": " + (record.IsRestored ? T("activityAlreadyRestored", "Already restored") : record.CanRestore ? T("activityAvailable", "Available") : T("activityNotAvailable", "Not available")));
            details.AppendLine(T("activityRestartRequired", "Restart required") + ": " + (record.RestartRequired ? T("activityYes", "Yes") : T("activityNo", "No")));

            List<ActivityRecord> childActivities = _records
                .Where(item => string.Equals(item.ParentActivityId, record.Id, StringComparison.OrdinalIgnoreCase))
                .OrderBy(item => item.StartedAtUtc)
                .ToList();
            if (childActivities.Count > 0)
            {
                details.AppendLine();
                details.AppendLine(T("activityChildOperations", "Grouped operations") + " (" + childActivities.Count + ")");
                details.AppendLine(new string('-', 24));
                foreach (ActivityRecord child in childActivities)
                {
                    string change = child.PreviousToggleState.HasValue && child.RequestedToggleState.HasValue
                        ? (child.PreviousToggleState.Value ? T("activityOn", "On") : T("activityOff", "Off")) + " -> " +
                          (child.RequestedToggleState.Value ? T("activityOn", "On") : T("activityOff", "Off"))
                        : string.Empty;
                    details.AppendLine("• " + child.DisplayName +
                        (string.IsNullOrWhiteSpace(change) ? string.Empty : " — " + change) +
                        " — " + GetOutcomeLabel(child) +
                        " — " + T("activityRestoration", "Restoration") + ": " +
                        (child.IsRestored ? T("activityAlreadyRestored", "Already restored") : child.CanRestore ? T("activityAvailable", "Available") : T("activityNotAvailable", "Not available")));
                    details.AppendLine("  " + T("activityAffectedResources", "Affected resources") + ": " +
                        (child.ResourceChanges == null ? 0 : child.ResourceChanges.Count(resourceChange => resourceChange != null && !resourceChange.IsSkipped)).ToString(CultureInfo.CurrentCulture));
                }
            }

            if (!string.IsNullOrWhiteSpace(record.Description))
            {
                details.AppendLine();
                details.AppendLine(T("activityDescription", "Description"));
                details.AppendLine(new string('-', 24));
                details.AppendLine(record.Description);
            }

            if (!string.IsNullOrWhiteSpace(record.FailureSummary))
            {
                details.AppendLine();
                details.AppendLine(T("activityErrorsWarnings", "Errors and warnings"));
                details.AppendLine(new string('-', 24));
                details.AppendLine(record.FailureSummary);
            }

            details.AppendLine();
            if (record.ResourceChanges == null) record.ResourceChanges = new List<ActivityResourceChange>();
            int affectedResourceCount = record.ResourceChanges.Count(change => change != null && !change.IsSkipped);
            int skippedResourceCount = record.ResourceChanges.Count(change => change != null && change.IsSkipped);
            details.AppendLine(T("activityAffectedResources", "Affected resources") + " (" + affectedResourceCount + ")");
            details.AppendLine(new string('-', 24));
            if (affectedResourceCount == 0 && skippedResourceCount == 0)
            {
                details.AppendLine(T("activityNoResourceChanges", "No registry or service mutations were captured for this operation."));
                details.AppendLine(T("activityNoResourceChangesHint", "It may have completed without a resource change, or it may use an operation that is not currently instrumented."));
            }
            if (skippedResourceCount > 0)
            {
                details.AppendLine();
                details.AppendLine(string.Format(CultureInfo.CurrentCulture,
                    T("taDetailsSkippedCount", "{0} optional component(s) skipped"), skippedResourceCount));
                details.AppendLine(new string('-', 24));
            }
            for (int i = 0; i < record.ResourceChanges.Count; i++)
            {
                ActivityResourceChange change = record.ResourceChanges[i];
                if (change == null) continue;
                details.AppendLine();
                if (change.IsSkipped)
                {
                    details.AppendLine((i + 1).ToString(CultureInfo.InvariantCulture) + ". " +
                        T("taDetailsSkipped", "Skipped") + " — " + change.ResourceName);
                    if (!string.IsNullOrWhiteSpace(change.Details))
                        details.AppendLine("   " + T("activityDetails", "Details") + ": " + change.Details);
                    continue;
                }

                details.AppendLine((i + 1).ToString(CultureInfo.InvariantCulture) + ". " + change.ResourceType + " — " + change.ResourceName +
                    (string.IsNullOrEmpty(change.ValueName) ? string.Empty : "\\" + change.ValueName) +
                    (change.ResourceType == ActivityResourceType.RegistryValue && !string.IsNullOrEmpty(change.RegistryView) && !string.Equals(change.RegistryView, RegistryView.Default.ToString(), StringComparison.OrdinalIgnoreCase)
                        ? " [" + change.RegistryView + "]" : string.Empty));
                details.AppendLine("   " + T("activityBefore", "Before") + ": " + FormatSnapshot(change.PreviousState));
                details.AppendLine("   " + T("activityAfter", "After") + ":  " + FormatSnapshot(change.AppliedState));
                details.AppendLine("   " + T("activityRestore", "Restore") + ": " + (change.CanRestore ? T("activityAvailable", "Available") : T("activityNotAvailable", "Not available")));
                if (!string.IsNullOrWhiteSpace(change.Details)) details.AppendLine("   " + T("activityDetails", "Details") + ": " + change.Details);
            }
            return details.ToString();
        }

        string GetSourceLabel(string source)
        {
            if (string.Equals(source, "Manual", StringComparison.OrdinalIgnoreCase)) return T("activitySourceManual", "Manual");
            if (string.Equals(source, "Programmatic", StringComparison.OrdinalIgnoreCase)) return T("activitySourceProgrammatic", "Programmatic");
            if (string.Equals(source, "Profile import", StringComparison.OrdinalIgnoreCase)) return T("activitySourceProfileImport", "Profile import");
            if (string.Equals(source, "Manual restore", StringComparison.OrdinalIgnoreCase)) return T("activitySourceRestore", "Manual restore");
            return source ?? string.Empty;
        }

        static string FormatSnapshot(ActivityValueSnapshot snapshot)
        {
            if (snapshot == null) return "Unavailable";
            if (snapshot.Kind == "ServiceStatus") return snapshot.Data ?? "Unknown";
            if (!snapshot.KeyExists) return "Key did not exist";
            if (!snapshot.Exists) return "Value did not exist";
            string data = snapshot.Data ?? string.Empty;
            if (data.Length > 180) data = data.Substring(0, 180) + "…";
            return snapshot.Kind + " = " + data;
        }

        async void RestoreRecord(ActivityRecord record)
        {
            if (_restoring || record == null || !record.CanRestore || record.IsRestored) return;

            StringBuilder preview = new StringBuilder();
            foreach (ActivityResourceChange change in (record.ResourceChanges ?? new List<ActivityResourceChange>()).Where(change => change != null && !change.IsSkipped).Take(8))
            {
                preview.AppendLine("• " + change.ResourceName +
                    (string.IsNullOrEmpty(change.ValueName) ? string.Empty : "\\" + change.ValueName) +
                    ": " + FormatSnapshot(change.AppliedState) + " → " + FormatSnapshot(change.PreviousState));
            }
            int restorableChangeCount = (record.ResourceChanges ?? new List<ActivityResourceChange>()).Count(change => change != null && !change.IsSkipped);
            if (restorableChangeCount > 8)
                preview.AppendLine("… " + (restorableChangeCount - 8).ToString(CultureInfo.CurrentCulture) + " more resource changes");

            string message = T("activityRestoreConfirm", "Optimizer will compare every affected resource with the recorded post-change state before restoring it. If another application or Windows has changed any of those resources, restoration will be blocked.") +
                "\r\n\r\n" + T("activityRestorePreview", "Recorded changes to be restored:") + "\r\n" + preview +
                "\r\n" + T("activityRestorePrompt", "Restore the previous configuration for") + " '" + record.DisplayName + "'?";
            if (FluentMessageBox.Show(FindForm(), message, T("activityRestoreTitle", "Restore activity"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            _restoring = true;
            UseWaitCursor = true;
            ActivityRestoreResult result;
            try
            {
                result = await Task.Run(() => ActivityRestoreService.TryRestore(record.Id));
            }
            catch (Exception ex)
            {
                result = new ActivityRestoreResult { Succeeded = false, Message = "Restoration failed unexpectedly.\r\n\r\n" + ex.Message };
            }
            finally
            {
                UseWaitCursor = false;
                _restoring = false;
            }
            FluentMessageBox.Show(FindForm(), result.Message, "Optimizer", MessageBoxButtons.OK,
                result.Succeeded ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            if (result.Succeeded)
            {
                Action<ActivityRecord> handler = ActivityRestored;
                if (handler != null)
                {
                    try { handler(record); }
                    catch (Exception ex)
                    {
                        Logger.LogError("ActivityHistoryControl.ActivityRestored", ex.Message, ex.StackTrace);
                    }
                }
            }
            ReloadRecords();
        }

        void ExportRecords()
        {
            if (_records.Count == 0)
            {
                FluentMessageBox.Show(FindForm(), T("activityNoExport", "There are no activity records to export."), "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (SaveFileDialog dialog = new SaveFileDialog
            {
                Title = T("activityExportTitle", "Export Optimizer activity history"),
                Filter = "JSON activity archive (*.json)|*.json|CSV spreadsheet (*.csv)|*.csv",
                DefaultExt = "json",
                AddExtension = true,
                FileName = "Optimizer-Activity-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".json"
            })
            {
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
                string outputPath = dialog.FileName;
                bool csv = dialog.FilterIndex == 2;
                List<ActivityRecord> exportSnapshot = _records.ToList();
                _exportButton.Enabled = false;
                Task.Run(() =>
                {
                    try
                    {
                        string content = csv ? ExportCsv(exportSnapshot) : JsonConvert.SerializeObject(exportSnapshot, Formatting.Indented);
                        File.WriteAllText(outputPath, content, new UTF8Encoding(true));
                        BeginInvoke((MethodInvoker)(() =>
                        {
                            if (IsDisposed || Disposing) return;
                            _exportButton.Enabled = true;
                            FluentMessageBox.Show(FindForm(), T("activityExported", "Activity history exported successfully."), "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }));
                    }
                    catch (Exception ex)
                    {
                        try
                        {
                            BeginInvoke((MethodInvoker)(() =>
                            {
                                if (IsDisposed || Disposing) return;
                                _exportButton.Enabled = true;
                                FluentMessageBox.Show(FindForm(), T("activityExportFailed", "The activity history could not be exported.") + "\r\n\r\n" + ex.Message,
                                    "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }));
                        }
                        catch (InvalidOperationException) { }
                    }
                });
            }
        }

        string ExportCsv(IEnumerable<ActivityRecord> records)
        {
            StringBuilder csv = new StringBuilder();
            csv.AppendLine("Timestamp UTC,Completed UTC,Activity ID,Parent Activity ID,Restores Activity ID,Restored By Activity ID,Grouped operation,Tweak ID,Display name,Category,Source,Optimizer version,Windows version,Description,Previous state,Requested state,Resulting state,Outcome,Failure summary,Restorable,Restored,Restart required,Resource type,Resource name,Value name,Registry view,Before,After,Resource restorable,Resource details");
            foreach (ActivityRecord record in records)
            {
                string[] common = {
                    Csv(record.StartedAtUtc.ToString("o", CultureInfo.InvariantCulture)),
                    Csv(record.CompletedAtUtc.HasValue ? record.CompletedAtUtc.Value.ToString("o", CultureInfo.InvariantCulture) : string.Empty),
                    Csv(record.Id), Csv(record.ParentActivityId), Csv(record.RestoreOfActivityId), Csv(record.RestoredByActivityId),
                    Csv(record.IsGroup.ToString()), Csv(record.TweakId), Csv(record.DisplayName), Csv(record.Category), Csv(record.Source),
                    Csv(record.AppVersion), Csv(record.WindowsVersion), Csv(record.Description),
                    Csv(record.PreviousToggleState.HasValue ? (record.PreviousToggleState.Value ? "On" : "Off") : string.Empty),
                    Csv(record.RequestedToggleState.HasValue ? (record.RequestedToggleState.Value ? "On" : "Off") : string.Empty),
                    Csv(record.ResultingToggleState.HasValue ? (record.ResultingToggleState.Value ? "On" : "Off") : string.Empty),
                    Csv(GetOutcomeLabel(record)), Csv(record.FailureSummary), Csv(record.CanRestore.ToString()),
                    Csv(record.IsRestored.ToString()), Csv(record.RestartRequired.ToString())
                };

                if (record.ResourceChanges == null || record.ResourceChanges.Count == 0)
                {
                    string[] fields = common.Concat(new[] { "", "", "", "", "", "", "", "" }).ToArray();
                    csv.AppendLine(string.Join(",", fields));
                    continue;
                }

                foreach (ActivityResourceChange change in record.ResourceChanges)
                {
                    string[] fields = common.Concat(new[] {
                        Csv(change.ResourceType), Csv(change.ResourceName), Csv(change.ValueName), Csv(change.RegistryView),
                        Csv(FormatSnapshot(change.PreviousState)), Csv(FormatSnapshot(change.AppliedState)),
                        Csv(change.CanRestore.ToString()), Csv(change.Details)
                    }).ToArray();
                    csv.AppendLine(string.Join(",", fields));
                }
            }
            return csv.ToString();
        }

        static string Csv(string value)
        {
            string text = value ?? string.Empty;
            string firstMeaningful = text.TrimStart(' ', '\t', '\r', '\n');
            if (firstMeaningful.Length > 0 && "=+-@".IndexOf(firstMeaningful[0]) >= 0)
                text = "'" + text;
            return "\"" + text.Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
        }

        static void SetCue(TextBox box, string text)
        {
            const int EM_SETCUEBANNER = 0x1501;
            if (box.IsHandleCreated)
            {
                SendMessage(box.Handle, EM_SETCUEBANNER, new IntPtr(1), text);
                return;
            }
            EventHandler handler = null;
            handler = (s, e) =>
            {
                box.HandleCreated -= handler;
                SendMessage(box.Handle, EM_SETCUEBANNER, new IntPtr(1), text);
            };
            box.HandleCreated += handler;
        }

        public void ApplyTheme(Palette palette)
        {
            BackColor = palette.WindowBg;
            _layout.BackColor = palette.WindowBg;
            _summary.BackColor = palette.WindowBg;
            _split.BackColor = palette.WindowBg;
            _detailPanel.BackColor = palette.WindowBg;
            _detailTitleBar.BackColor = palette.WindowBg;
            _grid.BackgroundColor = palette.Layer1;
            _grid.GridColor = palette.Stroke;
            _grid.DefaultCellStyle.BackColor = palette.Layer1;
            _grid.DefaultCellStyle.ForeColor = palette.TextPrimary;
            _grid.DefaultCellStyle.SelectionBackColor = palette.Accent;
            _grid.DefaultCellStyle.SelectionForeColor = palette.OnAccent;
            _grid.AlternatingRowsDefaultCellStyle.BackColor = palette.IsDark ? ColorMath.Blend(palette.Layer1, palette.WindowBg, 0.35) : ColorMath.Blend(palette.Layer1, Color.White, 0.35);
            _grid.AlternatingRowsDefaultCellStyle.ForeColor = palette.TextPrimary;
            _grid.ColumnHeadersDefaultCellStyle.BackColor = palette.Layer2;
            _grid.ColumnHeadersDefaultCellStyle.ForeColor = palette.TextSecondary;
            _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = palette.Layer2;
            _grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = palette.TextSecondary;
            _grid.EnableHeadersVisualStyles = false;
            _detailText.BackColor = palette.Layer1;
            _detailText.ForeColor = palette.TextPrimary;
            _search.BackColor = palette.Layer1;
            _search.ForeColor = palette.TextPrimary;
            foreach (FluentButton button in new[] { _categoryFilter, _outcomeFilter, _dateFilter, _retentionFilter })
                button.ApplyTheme(palette);
            _detailText.BorderStyle = BorderStyle.FixedSingle;
            foreach (Control control in _summary.Controls)
            {
                IThemeable themeable = control as IThemeable;
                if (themeable != null) themeable.ApplyTheme(palette);
            }
            foreach (Control control in ControlsRecursive(this))
            {
                IThemeable themeable = control as IThemeable;
                if (themeable != null && !ReferenceEquals(themeable, this))
                {
                    try { themeable.ApplyTheme(palette); }
                    catch { }
                }
            }
            UpdateStorageWarning();
            Invalidate(true);
        }

        static IEnumerable<Control> ControlsRecursive(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child;
                foreach (Control nested in ControlsRecursive(child)) yield return nested;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ActivityLogService.RecordsChanged -= ActivityLogService_RecordsChanged;
                if (_activeFilterPopup != null && !_activeFilterPopup.IsDisposed)
                {
                    _activeFilterPopup.Close();
                    _activeFilterPopup = null;
                }
                if (_activeRowActionPopup != null && !_activeRowActionPopup.IsDisposed)
                {
                    _activeRowActionPopup.Close();
                    _activeRowActionPopup = null;
                }
                if (_refreshTimer != null && !_refreshTimerDisposed)
                {
                    _refreshTimerDisposed = true;
                    _refreshTimer.Stop();
                    _refreshTimer.Dispose();
                }
                if (_searchTimer != null)
                {
                    _searchTimer.Stop();
                    _searchTimer.Dispose();
                }
            }
            base.Dispose(disposing);
            if (disposing && _detailFont != null)
                _detailFont.Dispose();
        }
    }
}

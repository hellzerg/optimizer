using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Optimizer {
    /// <summary>
    /// Windows 11 Settings-style row: label on the left, switch on the right.
    /// </summary>
    public sealed partial class ToggleCard : UserControl, IThemeable {
        const int WmContextMenu = 0x007B;

        public event EventHandler ToggleClicked;
        internal event EventHandler<ToggleActivityEventArgs> ActivityActionStarting;
        internal event EventHandler<ToggleActivityEventArgs> ActivityActionCompleted;

        bool _activityTrackingEnabled;
        bool _toggleActionActive;
        bool _activityPending;
        bool _toggleEnabledBeforeActivityPending;
        bool _lastActivityChecked;
        bool _hover;
        bool _labelHovered;
        bool _pointerTrackingRegistered;
        bool _suppressToggleClicked;
        bool _hasCompatibility;
        bool _searchHighlighted;
        Timer _searchHighlightTimer;
        CompatibilityState _compatibilityState = CompatibilityState.Unknown;
        string _compatibilityExplanation = string.Empty;

        public ToggleCard()
        {
            InitializeComponent();
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;

            IsAccessible = true;
            Label.IsAccessible = true;
            Toggle.IsAccessible = true;
            Panel.IsAccessible = true;

            AccessibleRole = AccessibleRole.Grouping;
            Label.AccessibleRole = AccessibleRole.StaticText;
            Toggle.AccessibleRole = AccessibleRole.CheckButton;
            UpdateAccessibleMetadata();

            Label.ContextMenuRequested += Setting_ContextMenuRequested;
            Toggle.ContextMenuRequested += Setting_ContextMenuRequested;
            Panel.ContextMenuRequested += Setting_ContextMenuRequested;

            foreach (Control control in new Control[] { this, Panel, Label, Toggle })
            {
                control.MouseEnter += Card_MouseEnter;
                control.MouseLeave += Card_MouseLeave;
            }

            ApplyTheme(ThemeManager.Current);
        }

        public string LabelText
        {
            get { return Label.Text; }
            set
            {
                Label.Text = value;
                UpdateAccessibleMetadata();
            }
        }

        /// <summary>
        /// Localized explanation shown by the explicit description action and keyboard-accessible
        /// dialog. It is also exposed as the toggle's accessible description.
        /// </summary>
        public string Description
        {
            get { return Label.Tag as string ?? string.Empty; }
            set
            {
                string description = value ?? string.Empty;
                Label.Tag = description;
                UpdateAccessibleMetadata();
                SetLabelHovered(_labelHovered);
            }
        }

        void UpdateAccessibleMetadata()
        {
            string name = Label.Text ?? string.Empty;
            string description = DetailedDescription;

            AccessibleName = name;
            AccessibleDescription = description;
            Label.AccessibleName = name;
            Label.AccessibleDescription = description;
            Toggle.AccessibleName = name;
            Toggle.AccessibleDescription = description;
            Panel.AccessibleName = name;
            Panel.AccessibleDescription = description;
            Toggle.NotifyAccessibleMetadataChanged();
        }

        internal void SetCompatibility(CompatibilityState state, string explanation = null, bool requireSupported = false)
        {
            explanation = explanation ?? string.Empty;
            if (_hasCompatibility && _compatibilityState == state &&
                string.Equals(_compatibilityExplanation, explanation, StringComparison.Ordinal)) return;

            _hasCompatibility = true;
            _compatibilityState = state;
            _compatibilityExplanation = explanation;

            // Some settings must remain blocked until their supported platform is confirmed.
            // Keep the card and its description accessible so the compatibility reason can be read.
            if (requireSupported)
            {
                bool enabled = state == CompatibilityState.Supported;
                if (_activityPending)
                    _toggleEnabledBeforeActivityPending = enabled;
                else
                    Toggle.Enabled = enabled;
            }
            UpdateAccessibleMetadata();
            Invalidate();
        }

        string DetailedDescription
        {
            get
            {
                string description = Description;
                if (string.IsNullOrWhiteSpace(_compatibilityExplanation)) return description;
                return string.IsNullOrWhiteSpace(description)
                    ? _compatibilityExplanation
                    : description + Environment.NewLine + Environment.NewLine + _compatibilityExplanation;
            }
        }

        void Setting_ContextMenuRequested(object sender, EventArgs e)
        {
            ShowDescriptionDialog();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmContextMenu && !string.IsNullOrWhiteSpace(Description))
            {
                ShowDescriptionDialog();
                m.Result = IntPtr.Zero;
                return;
            }

            base.WndProc(ref m);
        }

        void ShowDescriptionDialog()
        {
            TipBubble.CloseAll();
            string description = DetailedDescription;
            if (string.IsNullOrWhiteSpace(description)) return;

            Form owner = FindForm();
            using (InfoForm dialog = new InfoForm(LabelText, description))
            {
                if (owner != null && !owner.IsDisposed)
                    dialog.ShowDialog(owner);
                else
                    dialog.ShowDialog();
            }

            if (!IsDisposed && Toggle.CanFocus)
                Toggle.Focus();
        }

        public bool ToggleChecked
        {
            get { return Toggle.Checked; }
            set { Toggle.Checked = value; }
        }

        /// <summary>
        /// Re-executes the existing ON handler without changing the checked state. This is used
        /// by Tweak Audit so repairs follow exactly the same implementation and activity lifecycle
        /// as the normal toggle action.
        /// </summary>
        internal void ReapplyCurrentState()
        {
            if (!Toggle.Checked)
                throw new InvalidOperationException("The toggle must be ON before its current configuration can be reapplied.");
            if (_toggleActionActive)
                throw new InvalidOperationException("This toggle is already processing an action.");

            bool current = Toggle.Checked;
            ToggleActivityEventArgs activity = _activityTrackingEnabled
                ? new ToggleActivityEventArgs(current, current, false)
                : null;

            _toggleActionActive = true;
            try
            {
                if (activity != null)
                    ActivityActionStarting?.Invoke(this, activity);
                ToggleClicked?.Invoke(Toggle, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                if (activity != null) activity.Exception = ex;
                throw;
            }
            finally
            {
                _lastActivityChecked = Toggle.Checked;
                if (activity != null)
                {
                    activity.ResultingChecked = Toggle.Checked;
                    try { ActivityActionCompleted?.Invoke(this, activity); }
                    finally { _toggleActionActive = false; }
                }
                else
                {
                    _toggleActionActive = false;
                }
            }
        }

        internal void SetActivityPending(bool pending)
        {
            if (_activityPending == pending) return;

            if (pending)
            {
                _toggleEnabledBeforeActivityPending = Toggle.Enabled;
                _activityPending = true;
                Toggle.Enabled = false;
            }
            else
            {
                _activityPending = false;
                Toggle.Enabled = _toggleEnabledBeforeActivityPending;
            }
        }

        /// <summary>Updates the visual state without treating it as a user action.</summary>
        public void SetToggleCheckedSilently(bool value)
        {
            if (Toggle.Checked == value) return;

            _suppressToggleClicked = true;
            try { Toggle.Checked = value; }
            finally
            {
                _lastActivityChecked = Toggle.Checked;
                _suppressToggleClicked = false;
            }
        }

        /// <summary>Temporarily highlights this setting after navigating from global search.</summary>
        internal void HighlightForSearch()
        {
            if (_searchHighlightTimer == null)
            {
                if (components == null) components = new System.ComponentModel.Container();
                _searchHighlightTimer = new Timer(components) { Interval = 1500 };
                _searchHighlightTimer.Tick += (s, e) =>
                {
                    _searchHighlightTimer.Stop();
                    if (IsDisposed) return;
                    _searchHighlighted = false;
                    Invalidate();
                };
            }

            _searchHighlightTimer.Stop();
            _searchHighlighted = true;
            Invalidate();
            _searchHighlightTimer.Start();
        }

        /// <summary>Moves keyboard focus to the actual switch rather than the containing card.</summary>
        internal void FocusToggle()
        {
            if (Toggle.CanFocus) Toggle.Focus();
            else if (CanFocus) Focus();
        }

        /// <summary>Starts auditing after initial settings have been loaded.</summary>
        internal void EnableActivityTracking()
        {
            _lastActivityChecked = Toggle.Checked;
            _activityTrackingEnabled = true;
        }

        Color CardFill
        {
            get { return _hover ? ThemeManager.Current.Layer1Hover : ThemeManager.Current.Layer1; }
        }

        public void ApplyTheme(Palette palette)
        {
            ApplyCardSurface();
            Label.ForeColor = _labelHovered && !string.IsNullOrWhiteSpace(Description) ? palette.AccentText : palette.TextPrimary;
            Toggle.ApplyTheme(palette);
            Invalidate();
        }

        void ApplyCardSurface()
        {
            Color fill = CardFill;

            if (BackColor != fill) BackColor = fill;
            if (Panel.BackColor != fill) Panel.BackColor = fill;
            if (Label.BackColor != fill) Label.BackColor = fill;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette palette = ThemeManager.Current;
            Graphics graphics = e.Graphics;
            graphics.Clear(Parent != null ? Parent.BackColor : palette.WindowBg);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Draw.RoundedRect(bounds, Draw.S(5)))
            using (SolidBrush brush = new SolidBrush(CardFill))
            {
                graphics.FillPath(brush, path);
            }

            if (_hasCompatibility)
            {
                Color indicatorColor;
                if (SystemInformation.HighContrast)
                    indicatorColor = SystemColors.Highlight;
                else
                {
                    switch (_compatibilityState)
                    {
                        case CompatibilityState.Supported: indicatorColor = Tones.CompatibilitySupported(palette); break;
                        case CompatibilityState.Warning: indicatorColor = Tones.Warning(palette); break;
                        case CompatibilityState.NotApplicable: indicatorColor = Tones.NotApplicable(palette); break;
                        default: indicatorColor = palette.AccentText; break;
                    }
                }

                float diameter = Math.Max(7f, Draw.S(8));
                float x = Math.Max(2f, (Padding.Left - diameter) / 2f);
                float y = (Height - diameter) / 2f;
                using (SolidBrush indicator = new SolidBrush(indicatorColor))
                    graphics.FillEllipse(indicator, x, y, diameter, diameter);
            }

            if (_searchHighlighted)
            {
                RectangleF highlightBounds = new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f);
                using (GraphicsPath path = Draw.RoundedRect(highlightBounds, Draw.S(5)))
                using (Pen pen = new Pen(palette.AccentText, Math.Max(1f, Draw.S(2f))))
                    graphics.DrawPath(pen, path);
            }
        }

        protected override void OnParentBackColorChanged(EventArgs e)
        {
            Invalidate();
            base.OnParentBackColorChanged(e);
        }

        void SetHover(bool hover)
        {
            if (_hover == hover) return;

            _hover = hover;
            ApplyCardSurface();

            // The card, panel, label and switch paint independently. Invalidate only
            // these affected surfaces so a queued child paint cannot retain an old fill.
            Invalidate();
            Panel.Invalidate();
            Label.Invalidate();
            Toggle.Invalidate();
        }

        void SetPointerState(bool hovered, bool labelHovered, bool toggleHovered)
        {
            SetHover(hovered);
            SetLabelHovered(labelHovered);
            Toggle.SetHovered(toggleHovered);
        }

        void Card_MouseEnter(object sender, EventArgs e)
        {
            PointerTracker.RefreshCurrentThread();
        }

        void Card_MouseLeave(object sender, EventArgs e)
        {
            PointerTracker.RefreshCurrentThread();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            if (LicenseManager.UsageMode != LicenseUsageMode.Designtime && !_pointerTrackingRegistered)
            {
                PointerTracker.Register(this);
                _pointerTrackingRegistered = true;
            }

            PointerTracker.RefreshCurrentThread();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (_pointerTrackingRegistered)
            {
                PointerTracker.Unregister(this);
                _pointerTrackingRegistered = false;
            }

            base.OnHandleDestroyed(e);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            PointerTracker.RefreshCurrentThread();
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            PointerTracker.RefreshCurrentThread();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            PointerTracker.RefreshCurrentThread();
        }

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            PointerTracker.RefreshCurrentThread();
        }

        private void Toggle_CheckedChanged(object sender, EventArgs e)
        {
            // A handler may roll the switch back or synchronize it with the actual Windows
            // state. That programmatic CheckedChanged event must never invoke the action again.
            if (_suppressToggleClicked || _toggleActionActive) return;

            bool previous = _lastActivityChecked;
            bool requested = Toggle.Checked;
            _lastActivityChecked = requested;
            bool trackActivity = _activityTrackingEnabled && previous != requested;

            ToggleActivityEventArgs activity = trackActivity
                ? new ToggleActivityEventArgs(previous, requested, Toggle.UserInputActive)
                : null;

            _toggleActionActive = true;
            try
            {
                if (trackActivity)
                    ActivityActionStarting?.Invoke(this, activity);

                ToggleClicked?.Invoke(sender, e);
            }
            catch (Exception ex)
            {
                if (activity != null) activity.Exception = ex;
                throw;
            }
            finally
            {
                _lastActivityChecked = Toggle.Checked;
                if (activity != null)
                {
                    activity.ResultingChecked = Toggle.Checked;
                    try { ActivityActionCompleted?.Invoke(this, activity); }
                    finally { _toggleActionActive = false; }
                }
                else
                {
                    _toggleActionActive = false;
                }
            }
        }

        void SetLabelHovered(bool hovered)
        {
            hovered = hovered && !string.IsNullOrWhiteSpace(Description);
            Cursor desiredCursor = string.IsNullOrWhiteSpace(Description) ? Cursors.Default : Cursors.Hand;
            if (Label.Cursor != desiredCursor) Label.Cursor = desiredCursor;

            if (_labelHovered == hovered) return;

            _labelHovered = hovered;
            Label.Font = Typography.WithStyle(Label.Font, hovered ? FontStyle.Underline : FontStyle.Regular);
            Label.ForeColor = hovered ? ThemeManager.Current.AccentText : ThemeManager.Current.TextPrimary;
            Label.Invalidate();
        }

        private void Label_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(Description)) return;
            TipBubble.Toggle(Label, LabelText, Description);
        }

        /// <summary>
        /// Owns hover state for all ToggleCards on the current WinForms UI thread.
        /// A single hit test decides which card is active; cards do not independently
        /// infer hover from their own bounds or compete with the switch's mouse events.
        /// </summary>
        static class PointerTracker {
            [ThreadStatic]
            static HoverMessageFilter _filter;

            internal static void Register(ToggleCard card)
            {
                if (_filter == null)
                {
                    _filter = new HoverMessageFilter();
                    Application.AddMessageFilter(_filter);
                }

                _filter.Register();
            }

            internal static void Unregister(ToggleCard card)
            {
                if (_filter == null) return;

                _filter.Unregister(card);
                if (_filter.RegistrationCount == 0)
                {
                    Application.RemoveMessageFilter(_filter);
                    _filter = null;
                }
            }

            internal static void RefreshCurrentThread()
            {
                _filter?.RefreshFromCursor();
            }

            sealed class HoverMessageFilter : IMessageFilter {
                const int WmMouseMove = 0x0200;
                const int WmNcMouseMove = 0x00A0;
                const int WmMouseLeave = 0x02A3;
                const int WmNcMouseLeave = 0x02A2;
                const int WmMouseWheel = 0x020A;
                const int WmMouseHWheel = 0x020E;
                const int WmVScroll = 0x0115;
                const int WmHScroll = 0x0114;
                const int WmCaptureChanged = 0x0215;
                const int WmCancelMode = 0x001F;
                const int WmActivateApp = 0x001C;

                ToggleCard _activeCard;

                internal int RegistrationCount { get; private set; }

                internal void Register()
                {
                    RegistrationCount++;
                    RefreshFromCursor();
                }

                internal void Unregister(ToggleCard card)
                {
                    if (ReferenceEquals(_activeCard, card))
                    {
                        ClearActiveCard();
                    }

                    if (RegistrationCount > 0) RegistrationCount--;
                }

                public bool PreFilterMessage(ref Message message)
                {
                    switch (message.Msg)
                    {
                        case WmMouseMove:
                        case WmNcMouseMove:
                        case WmMouseLeave:
                        case WmNcMouseLeave:
                        case WmMouseWheel:
                        case WmMouseHWheel:
                        case WmVScroll:
                        case WmHScroll:
                        case WmCaptureChanged:
                        case WmCancelMode:
                            RefreshFromCursor();
                            break;

                        case WmActivateApp:
                            if (message.WParam == IntPtr.Zero)
                                SetActiveCard(null, false, false);
                            else
                                RefreshFromCursor();
                            break;
                    }

                    return false;
                }

                internal void RefreshFromCursor()
                {
                    NativePoint cursorPosition;
                    if (!GetCursorPos(out cursorPosition))
                    {
                        SetActiveCard(null, false, false);
                        return;
                    }

                    IntPtr windowHandle = WindowFromPoint(cursorPosition);
                    Control target = windowHandle == IntPtr.Zero ? null : Control.FromChildHandle(windowHandle);
                    ToggleCard targetCard = FindOwningCard(target);

                    if (!IsUsable(targetCard)) targetCard = null;

                    bool labelHovered = targetCard != null && IsWithin(target, targetCard.Label);
                    bool toggleHovered = targetCard != null && IsWithin(target, targetCard.Toggle);
                    SetActiveCard(targetCard, labelHovered, toggleHovered);
                }

                void SetActiveCard(ToggleCard card, bool labelHovered, bool toggleHovered)
                {
                    if (!ReferenceEquals(_activeCard, card))
                    {
                        ClearActiveCard();
                        _activeCard = card;
                    }

                    if (IsUsable(_activeCard))
                        _activeCard.SetPointerState(true, labelHovered, toggleHovered);
                }

                void ClearActiveCard()
                {
                    if (_activeCard != null && !_activeCard.IsDisposed)
                        _activeCard.SetPointerState(false, false, false);

                    _activeCard = null;
                }

                static ToggleCard FindOwningCard(Control control)
                {
                    for (Control current = control; current != null; current = current.Parent)
                    {
                        ToggleCard card = current as ToggleCard;
                        if (card != null) return card;
                    }

                    return null;
                }

                static bool IsWithin(Control control, Control ancestor)
                {
                    for (Control current = control; current != null; current = current.Parent)
                    {
                        if (ReferenceEquals(current, ancestor)) return true;
                    }

                    return false;
                }

                static bool IsUsable(ToggleCard card)
                {
                    return card != null && !card.IsDisposed && !card.Disposing &&
                        card.IsHandleCreated && card.Visible;
                }

                [DllImport("user32.dll", SetLastError = true)]
                [return: MarshalAs(UnmanagedType.Bool)]
                static extern bool GetCursorPos(out NativePoint point);

                [DllImport("user32.dll")]
                static extern IntPtr WindowFromPoint(NativePoint point);

                [StructLayout(LayoutKind.Sequential)]
                struct NativePoint {
                    public int X;
                    public int Y;
                }
            }
        }
    }

    /// <summary>Label that exposes the standard Windows context-menu gesture to its owner.
    /// This covers both a right-click and keyboard-generated WM_CONTEXTMENU messages.
    /// </summary>
    internal sealed class SettingDescriptionLabel : Label {
        const int WmContextMenu = 0x007B;

        internal event EventHandler ContextMenuRequested;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmContextMenu && ContextMenuRequested != null)
            {
                ContextMenuRequested(this, EventArgs.Empty);
                m.Result = IntPtr.Zero;
                return;
            }

            base.WndProc(ref m);
        }
    }

    /// <summary>Panel that forwards Windows context-menu gestures to the owning setting.
    /// </summary>
    internal sealed class SettingDescriptionPanel : Panel {
        const int WmContextMenu = 0x007B;

        internal event EventHandler ContextMenuRequested;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmContextMenu && ContextMenuRequested != null)
            {
                ContextMenuRequested(this, EventArgs.Empty);
                m.Result = IntPtr.Zero;
                return;
            }

            base.WndProc(ref m);
        }
    }
    internal sealed class ToggleActivityEventArgs : EventArgs {
        internal ToggleActivityEventArgs(bool previousChecked, bool requestedChecked, bool userInitiated)
        {
            PreviousChecked = previousChecked;
            RequestedChecked = requestedChecked;
            UserInitiated = userInitiated;
        }

        internal bool PreviousChecked { get; private set; }
        internal bool RequestedChecked { get; private set; }
        internal bool UserInitiated { get; private set; }
        internal bool? ResultingChecked { get; set; }
        internal Exception Exception { get; set; }
    }
}

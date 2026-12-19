using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Optimizer {
    public sealed partial class FirstRunForm : Form {
        const int EmSetCueBanner = 0x1501;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, string lParam);

        readonly bool _allowCancel;
        readonly List<LanguageTile> _tiles = new List<LanguageTile>();
        LanguageCode _selectedLanguageCode;
        Label _titleLabel, _descriptionLabel, _footerLabel;
        TextBox _searchBox;
        Panel _languagesPanel;
        Label _emptyLabel;
        FluentButton _cancelButton, _applyButton;
        bool _built;

        public LanguageCode SelectedLanguageCode { get; private set; }

        public FirstRunForm(bool allowCancel = false)
        {
            InitializeComponent();
            _allowCancel = allowCancel;
            _selectedLanguageCode = LanguageCatalog.Get(OptionsHelper.CurrentOptions.LanguageCode).Code;
            BuildLanguagePicker();
            OptionsHelper.ApplyTheme(this);
        }

        void BuildLanguagePicker()
        {
            SuspendLayout();

            _titleLabel = new Label
            {
                AutoSize = false,
                Font = Typography.Get(22f, Typography.Weight.Display),
                Text = "Choose your language",
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };
            Controls.Add(_titleLabel);

            _descriptionLabel = new Label
            {
                AutoSize = false,
                Font = Typography.Get(9.5f, Typography.Weight.Regular),
                Text = "Select the language you want Optimizer to use.",
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };
            Controls.Add(_descriptionLabel);

            _searchBox = new TextBox
            {
                Name = "languageSearchBox",
                AccessibleName = "Search languages",
                AccessibleDescription = "Filter by native name, English name, or language code.",
                BorderStyle = BorderStyle.FixedSingle,
                Font = Typography.Get(10f, Typography.Weight.Regular),
                TabIndex = 0
            };
            _searchBox.TextChanged += SearchBox_TextChanged;
            _searchBox.HandleCreated += SearchBox_HandleCreated;
            Controls.Add(_searchBox);

            _languagesPanel = new Panel
            {
                AutoScroll = true,
                BorderStyle = BorderStyle.None,
                TabIndex = 1
            };
            _languagesPanel.Resize += (s, e) => LayoutLanguageTiles();
            Controls.Add(_languagesPanel);

            _emptyLabel = new Label
            {
                AutoSize = false,
                Font = Typography.Get(9.5f, Typography.Weight.Regular),
                Text = "No matching languages found.",
                TextAlign = ContentAlignment.MiddleCenter,
                Visible = false
            };
            _languagesPanel.Controls.Add(_emptyLabel);

            foreach (LanguageOption option in LanguageCatalog.All)
            {
                LanguageTile tile = new LanguageTile(option);
                tile.TabIndex = _tiles.Count;
                tile.LanguageChosen += LanguageTile_LanguageChosen;
                tile.Selected = option.Code == _selectedLanguageCode;
                tile.MatchesFilter = true;
                _tiles.Add(tile);
                _languagesPanel.Controls.Add(tile);
            }

            _footerLabel = new Label
            {
                AutoSize = false,
                Font = Typography.Get(8.5f, Typography.Weight.Regular),
                Text = _allowCancel
                    ? "Your current language stays active until you select Apply."
                    : "You can change this later in Options.",
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };
            Controls.Add(_footerLabel);

            if (_allowCancel)
            {
                _cancelButton = new FluentButton
                {
                    Text = "Cancel",
                    Kind = ButtonKind.Standard,
                    Font = Typography.Get(9.5f, Typography.Weight.Semibold),
                    TabIndex = 2
                };
                _cancelButton.Click += (s, e) => CloseWithResult(DialogResult.Cancel);
                Controls.Add(_cancelButton);
            }

            _applyButton = new FluentButton
            {
                Text = _allowCancel ? "Apply" : "Continue",
                Kind = ButtonKind.Primary,
                Font = Typography.Get(9.5f, Typography.Weight.Semibold),
                TabIndex = 3
            };
            _applyButton.Click += (s, e) => CloseWithResult(DialogResult.OK);
            Controls.Add(_applyButton);

            AcceptButton = _applyButton;
            CancelButton = _cancelButton;
            _built = true;
            LayoutPicker();
            LayoutLanguageTiles();

            ResumeLayout(true);
        }

        void LayoutPicker()
        {
            if (!_built) return;

            int pad = Draw.SI(24);
            int width = Math.Max(1, ClientSize.Width - pad * 2);
            int titleY = Draw.SI(20);
            int titleHeight = Draw.SI(36);
            int descriptionY = titleY + titleHeight + Draw.SI(2);
            int searchY = Draw.SI(100);
            int searchHeight = Draw.SI(36);
            int footerY = ClientSize.Height - Draw.SI(52);
            int listY = searchY + searchHeight + Draw.SI(12);
            int listHeight = Math.Max(Draw.SI(180), footerY - listY - Draw.SI(12));

            _titleLabel.SetBounds(pad, titleY, width, titleHeight);
            _descriptionLabel.SetBounds(pad, descriptionY, width, Draw.SI(22));
            _searchBox.SetBounds(pad, searchY, width, searchHeight);
            _languagesPanel.SetBounds(pad, listY, width, listHeight);

            int buttonHeight = Draw.SI(36);
            int applyWidth = Draw.SI(116);
            int cancelWidth = Draw.SI(92);
            int buttonTop = ClientSize.Height - pad - buttonHeight;
            _applyButton.SetBounds(ClientSize.Width - pad - applyWidth, buttonTop, applyWidth, buttonHeight);

            if (_cancelButton != null)
            {
                _cancelButton.SetBounds(ClientSize.Width - pad - applyWidth - Draw.SI(10) - cancelWidth,
                    buttonTop, cancelWidth, buttonHeight);
            }

            int footerWidth = width - applyWidth - (_cancelButton == null ? 0 : cancelWidth + Draw.SI(10)) - Draw.SI(20);
            _footerLabel.SetBounds(pad, buttonTop, Math.Max(Draw.SI(140), footerWidth), buttonHeight);
            LayoutLanguageTiles();
        }

        void LayoutLanguageTiles()
        {
            if (_languagesPanel == null || _emptyLabel == null) return;

            int pad = Draw.SI(3);
            int gap = Draw.SI(10);
            int tileHeight = Draw.SI(58);
            int availableWidth = Math.Max(1, _languagesPanel.ClientSize.Width - pad * 2);
            int columns = availableWidth >= Draw.SI(560) ? 2 : 1;
            int tileWidth = columns == 2 ? Math.Max(Draw.SI(180), (availableWidth - gap) / 2) : availableWidth;
            int visibleCount = 0;

            foreach (LanguageTile tile in _tiles)
            {
                if (!tile.MatchesFilter) continue;
                tile.Visible = true;
                int column = visibleCount % columns;
                int row = visibleCount / columns;
                tile.SetBounds(pad + column * (tileWidth + gap), pad + row * (tileHeight + gap), tileWidth, tileHeight);
                visibleCount++;
            }

            int rows = visibleCount == 0 ? 0 : (visibleCount + columns - 1) / columns;
            int contentHeight = pad * 2 + rows * tileHeight + Math.Max(0, rows - 1) * gap;
            _languagesPanel.AutoScrollMinSize = new Size(0, contentHeight);
            _emptyLabel.Visible = visibleCount == 0;
            _emptyLabel.SetBounds(pad, pad, availableWidth, Draw.SI(40));
        }

        void SearchBox_HandleCreated(object sender, EventArgs e)
        {
            SendMessage(_searchBox.Handle, EmSetCueBanner, (IntPtr)1, "Search by language name or code");
        }

        void SearchBox_TextChanged(object sender, EventArgs e)
        {
            string query = _searchBox.Text.Trim();
            _languagesPanel.AutoScrollPosition = Point.Empty;

            foreach (LanguageTile tile in _tiles)
            {
                tile.MatchesFilter = tile.Language.Matches(query);
                tile.Visible = tile.MatchesFilter;
            }

            LayoutLanguageTiles();
        }

        void LanguageTile_LanguageChosen(object sender, EventArgs e)
        {
            LanguageTile chosen = sender as LanguageTile;
            if (chosen == null) return;

            _selectedLanguageCode = chosen.Language.Code;
            foreach (LanguageTile tile in _tiles)
                tile.Selected = tile.Language.Code == _selectedLanguageCode;
        }

        void CloseWithResult(DialogResult result)
        {
            if (result == DialogResult.OK) SelectedLanguageCode = _selectedLanguageCode;
            DialogResult = result;
            Close();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutPicker();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _searchBox.Focus();
        }
    }

    internal sealed class LanguageTile : Control {
        readonly LanguageOption _language;
        bool _hovered;
        bool _pressed;
        bool _selected;

        internal event EventHandler LanguageChosen;
        internal LanguageOption Language { get { return _language; } }
        internal bool MatchesFilter { get; set; }

        internal bool Selected
        {
            get { return _selected; }
            set
            {
                if (_selected == value) return;
                _selected = value;
                Invalidate();
            }
        }

        internal LanguageTile(LanguageOption language)
        {
            _language = language;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
                | ControlStyles.Selectable, true);
            Font = Typography.Get(10.5f, Typography.Weight.Semibold);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.RadioButton;
            AccessibleName = language.EnglishName + " — " + language.NativeName;
            AccessibleDescription = "Select " + language.EnglishName;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette palette = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : palette.WindowBg);

            RectangleF bounds = new RectangleF(0.5f, 0.5f, Math.Max(0, Width - 1.5f), Math.Max(0, Height - 1.5f));
            Color fill = _selected ? palette.Selection : (_pressed ? palette.ControlPressed : (_hovered ? palette.Layer1Hover : palette.Layer1));
            Color border = _selected ? palette.Accent : palette.Stroke;

            using (GraphicsPath path = Draw.RoundedRect(bounds, Draw.S(7)))
            using (SolidBrush brush = new SolidBrush(fill))
            using (Pen pen = new Pen(border, _selected ? Draw.S(1.5f) : Draw.S(1f)))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }

            int flagWidth = Draw.SI(30);
            int flagHeight = Draw.SI(20);
            int flagX = Draw.SI(12);
            int flagY = (Height - flagHeight) / 2;
            g.DrawImage(_language.Flag, new Rectangle(flagX, flagY, flagWidth, flagHeight));

            int textX = flagX + flagWidth + Draw.SI(12);
            int markerWidth = Draw.SI(20);
            int textWidth = Math.Max(1, Width - textX - Draw.SI(12) - markerWidth);
            int primaryY = Draw.SI(8);
            int primaryHeight = Draw.SI(21);
            int secondaryY = primaryY + primaryHeight - Draw.SI(1);
            int secondaryHeight = Draw.SI(18);
            bool rtl = _language.Code == LanguageCode.AR || _language.Code == LanguageCode.FA
                || _language.Code == LanguageCode.UR || _language.Code == LanguageCode.KU;
            TextFormatFlags primaryFlags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter
                | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
            if (rtl) primaryFlags |= TextFormatFlags.RightToLeft | TextFormatFlags.Right;

            TextRenderer.DrawText(g, _language.NativeName, Font,
                new Rectangle(textX, primaryY, textWidth, primaryHeight), palette.TextPrimary, primaryFlags);
            if (!string.Equals(_language.NativeName, _language.EnglishName, StringComparison.CurrentCultureIgnoreCase))
            {
                TextRenderer.DrawText(g, _language.EnglishName, Typography.Get(8.5f, Typography.Weight.Regular),
                    new Rectangle(textX, secondaryY, textWidth, secondaryHeight), palette.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }

            if (_selected)
            {
                int diameter = Draw.SI(16);
                int x = Width - Draw.SI(12) - diameter;
                int y = (Height - diameter) / 2;
                using (SolidBrush brush = new SolidBrush(palette.Accent))
                using (Pen check = new Pen(palette.OnAccent, Draw.S(1.7f)))
                {
                    g.FillEllipse(brush, x, y, diameter, diameter);
                    g.DrawLines(check, new[]
                    {
                        new Point(x + Draw.SI(4), y + Draw.SI(8)),
                        new Point(x + Draw.SI(7), y + Draw.SI(11)),
                        new Point(x + Draw.SI(12), y + Draw.SI(5))
                    });
                }
            }

            if (Focused)
            {
                RectangleF focusBounds = new RectangleF(Draw.S(2), Draw.S(2), Width - Draw.S(4), Height - Draw.S(4));
                using (GraphicsPath focusPath = Draw.RoundedRect(focusBounds, Draw.S(6)))
                using (Pen focusPen = new Pen(palette.TextPrimary, Draw.S(1f)))
                {
                    focusPen.DashStyle = DashStyle.Dot;
                    g.DrawPath(focusPen, focusPath);
                }
            }
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                if (CanFocus) Focus();
                Invalidate();
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnClick(EventArgs e)
        {
            EventHandler handler = LanguageChosen;
            if (handler != null) handler(this, e);
            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }
    }
}

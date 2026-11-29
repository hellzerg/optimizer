using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Optimizer {
    internal sealed class MoonProgress : ProgressBar, IThemeable {
        readonly System.Windows.Forms.Timer _marqueeTimer;
        bool _isIndeterminate;
        bool _marqueeTimerDisposed;
        int _marqueeOffset;

        public MoonProgress()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

            _marqueeTimer = new System.Windows.Forms.Timer { Interval = 30 };
            _marqueeTimer.Tick += (s, e) =>
            {
                int segmentWidth = Math.Max(8, Width / 4);
                int travelWidth = Math.Max(1, Width + segmentWidth);
                _marqueeOffset = (_marqueeOffset + Math.Max(2, Width / 80)) % travelWidth;
                Invalidate();
            };

            Style = ProgressBarStyle.Continuous;
        }

        internal bool IsIndeterminate
        {
            get { return _isIndeterminate; }
            set
            {
                if (_isIndeterminate == value) return;

                _isIndeterminate = value;
                _marqueeOffset = 0;
                UpdateMarqueeTimer();
                Invalidate();
            }
        }

        void UpdateMarqueeTimer()
        {
            if (_marqueeTimerDisposed) return;

            if (_isIndeterminate && Visible && IsHandleCreated && !IsDisposed)
                _marqueeTimer.Start();
            else
                _marqueeTimer.Stop();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateMarqueeTimer();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            _marqueeTimer.Stop();
            base.OnHandleDestroyed(e);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            UpdateMarqueeTimer();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;

            Palette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : p.WindowBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float h = Math.Max(1f, Math.Min(Height - 1, Draw.S(6)));
            float y = (Height - h) / 2f;
            RectangleF track = new RectangleF(0.5f, y, Width - 1.5f, h);
            if (track.Width <= 0 || track.Height <= 0) return;

            using (GraphicsPath path = Draw.RoundedRect(track, h / 2))
            using (SolidBrush b = new SolidBrush(p.Stroke))
            {
                g.FillPath(b, path);
            }

            if (_isIndeterminate)
            {
                float segmentWidth = Math.Min(track.Width, Math.Max(h * 3, track.Width * 0.28f));
                int travelWidth = Math.Max(1, (int)Math.Ceiling(track.Width + segmentWidth));
                float left = track.Left + (_marqueeOffset % travelWidth) - segmentWidth;
                GraphicsState state = g.Save();
                try
                {
                    g.SetClip(track);
                    using (GraphicsPath path = Draw.RoundedRect(new RectangleF(left, track.Y, segmentWidth, track.Height), h / 2))
                    using (SolidBrush b = new SolidBrush(p.Accent))
                    {
                        g.FillPath(b, path);
                    }
                }
                finally
                {
                    g.Restore(state);
                }
                return;
            }

            int range = Math.Max(1, Maximum - Minimum);
            float fraction = Math.Max(0f, Math.Min(1f, (float)(Value - Minimum) / range));
            if (fraction <= 0) return;

            RectangleF bar = new RectangleF(track.X, track.Y, Math.Max(h, track.Width * fraction), h);
            using (GraphicsPath path = Draw.RoundedRect(bar, h / 2))
            using (SolidBrush b = new SolidBrush(p.Accent))
            {
                g.FillPath(b, path);
            }
        }

        public void ApplyTheme(Palette palette)
        {
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_marqueeTimerDisposed)
            {
                _marqueeTimerDisposed = true;
                _marqueeTimer.Stop();
                _marqueeTimer.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

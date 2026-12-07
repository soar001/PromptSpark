using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PromptSpark
{
    public enum BubbleState
    {
        Hidden,
        Ready,
        Loading,
        Success,
        Error
    }

    public class FloatingBubbleForm : Form
    {
        public event EventHandler OptimizeClicked;
        public event EventHandler CancelClicked;
        public event EventHandler ErrorClicked;

        private BubbleState _state = BubbleState.Hidden;
        private string _displayText = "优化提示词";
        private bool _hoverMain = false;
        private bool _hoverClose = false;
        private readonly Stopwatch _animWatch = new Stopwatch();
        private IntPtr _sourceHwnd = IntPtr.Zero;
        private int _autoHideMs = 4500;
        private Rectangle _closeRect = Rectangle.Empty;

        private readonly Timer _autoHideTimer;
        private readonly Timer _animTimer;
        private readonly Timer _fgWatchTimer;

        public BubbleState CurrentState
        {
            get { return _state; }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeWin32.WS_EX_NOACTIVATE
                            | NativeWin32.WS_EX_TOPMOST
                            | NativeWin32.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        public FloatingBubbleForm()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            this.BackColor = Color.FromArgb(28, 30, 38);
            this.Cursor = Cursors.Hand;

            _autoHideTimer = new Timer();
            _autoHideTimer.Tick += delegate
            {
                if (_state == BubbleState.Ready || _state == BubbleState.Success || _state == BubbleState.Error)
                {
                    HideBubble();
                }
            };

            _animTimer = new Timer();
            _animTimer.Interval = 16; // ~60 FPS smooth spinner
            _animTimer.Tick += delegate
            {
                if (_state == BubbleState.Loading)
                {
                    this.Invalidate();
                }
            };

            _fgWatchTimer = new Timer();
            _fgWatchTimer.Interval = 220;
            _fgWatchTimer.Tick += delegate
            {
                if (_state == BubbleState.Ready && _sourceHwnd != IntPtr.Zero)
                {
                    IntPtr fg = NativeWin32.GetForegroundWindow();
                    if (fg != IntPtr.Zero && fg != _sourceHwnd && fg != this.Handle)
                    {
                        HideBubble();
                    }
                }
            };

            this.MouseMove += OnMouseMoveHandler;
            this.MouseLeave += OnMouseLeaveHandler;
            this.MouseDown += OnMouseDownHandler;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeWin32.ApplyWin11RoundedCorners(this.Handle);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeWin32.WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(NativeWin32.MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        public void ShowReady(Point cursorPos, IntPtr sourceHwnd, int autoHideMs)
        {
            _sourceHwnd = sourceHwnd;
            _autoHideMs = autoHideMs > 1000 ? autoHideMs : 4500;
            _state = BubbleState.Ready;
            _displayText = "优化提示词";
            _hoverMain = false;
            _hoverClose = false;
            _animTimer.Stop();

            Size targetSize = MeasureBubbleSize(_displayText, true);
            this.Size = targetSize;

            Point pos = ComputeClampedPosition(cursorPos, targetSize);
            this.Location = pos;

            ShowNoActivate();
            _fgWatchTimer.Start();
            RestartAutoHide(_autoHideMs);
            this.Invalidate();
        }

        public void ShowLoading()
        {
            _state = BubbleState.Loading;
            _displayText = "优化中";
            _animWatch.Restart();
            _hoverMain = false;
            _hoverClose = false;
            _autoHideTimer.Stop();
            _fgWatchTimer.Stop();

            Size targetSize = MeasureBubbleSize("优化中...", false);
            UpdateSizeKeepClamped(targetSize);
            ShowNoActivate();
            _animTimer.Start();
            this.Invalidate();
        }

        public void ShowSuccess(string message, int durationMs)
        {
            _state = BubbleState.Success;
            _displayText = message;
            _hoverMain = false;
            _hoverClose = false;
            _animTimer.Stop();
            _fgWatchTimer.Stop();

            Size targetSize = MeasureBubbleSize(_displayText, false);
            UpdateSizeKeepClamped(targetSize);
            ShowNoActivate();
            RestartAutoHide(durationMs);
            this.Invalidate();
        }

        public void ShowError(string message, int durationMs)
        {
            _state = BubbleState.Error;
            _displayText = message.Length > 28 ? message.Substring(0, 28) + "..." : message;
            _hoverMain = false;
            _hoverClose = false;
            _animTimer.Stop();
            _fgWatchTimer.Stop();

            Size targetSize = MeasureBubbleSize(_displayText, false);
            UpdateSizeKeepClamped(targetSize);
            ShowNoActivate();
            RestartAutoHide(durationMs);
            this.Invalidate();
        }

        public void HideBubble()
        {
            _state = BubbleState.Hidden;
            _autoHideTimer.Stop();
            _animTimer.Stop();
            _fgWatchTimer.Stop();
            _hoverMain = false;
            _hoverClose = false;
            if (this.Visible)
            {
                this.Hide();
            }
        }

        private void ShowNoActivate()
        {
            if (!this.IsHandleCreated)
            {
                this.CreateControl();
            }
            NativeWin32.ShowWindow(this.Handle, NativeWin32.SW_SHOWNOACTIVATE);
            NativeWin32.SetWindowPos(
                this.Handle,
                NativeWin32.HWND_TOPMOST,
                this.Left,
                this.Top,
                this.Width,
                this.Height,
                NativeWin32.SWP_NOACTIVATE | NativeWin32.SWP_SHOWWINDOW);
        }

        private void RestartAutoHide(int ms)
        {
            _autoHideTimer.Stop();
            _autoHideTimer.Interval = ms > 500 ? ms : 1500;
            _autoHideTimer.Start();
        }

        private float GetScale()
        {
            using (Graphics g = this.CreateGraphics())
            {
                return g.DpiX / 96.0f;
            }
        }

        private Size MeasureBubbleSize(string text, bool withCloseBtn)
        {
            float scale = GetScale();
            int height = (int)Math.Round(36 * scale);
            int leftIconW = (int)Math.Round(28 * scale);
            int rightPad = (int)Math.Round((withCloseBtn ? 32 : 14) * scale);

            using (Graphics g = this.CreateGraphics())
            using (Font font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular))
            {
                SizeF textSize = g.MeasureString(text, font);
                int width = leftIconW + (int)Math.Ceiling(textSize.Width) + rightPad;
                if (width < (int)(110 * scale)) width = (int)(110 * scale);
                return new Size(width, height);
            }
        }

        private Point ComputeClampedPosition(Point cursorPos, Size size)
        {
            float scale = GetScale();
            int offsetX = (int)(14 * scale);
            int offsetY = (int)(14 * scale);

            Screen scr = Screen.FromPoint(cursorPos);
            Rectangle wa = scr.WorkingArea;

            int x = cursorPos.X + offsetX;
            int y = cursorPos.Y - size.Height - offsetY;

            // If too close to top edge, show below cursor
            if (y < wa.Top + 6)
            {
                y = cursorPos.Y + offsetY + (int)(8 * scale);
            }
            if (x + size.Width > wa.Right - 8)
            {
                x = wa.Right - size.Width - 8;
            }
            if (x < wa.Left + 8)
            {
                x = wa.Left + 8;
            }
            if (y + size.Height > wa.Bottom - 8)
            {
                y = wa.Bottom - size.Height - 8;
            }
            return new Point(x, y);
        }

        private void UpdateSizeKeepClamped(Size newSize)
        {
            Screen scr = Screen.FromPoint(this.Location);
            Rectangle wa = scr.WorkingArea;
            int x = this.Left;
            int y = this.Top;
            if (x + newSize.Width > wa.Right - 8) x = wa.Right - newSize.Width - 8;
            if (x < wa.Left + 8) x = wa.Left + 8;
            if (y + newSize.Height > wa.Bottom - 8) y = wa.Bottom - newSize.Height - 8;
            if (y < wa.Top + 8) y = wa.Top + 8;
            this.Bounds = new Rectangle(x, y, newSize.Width, newSize.Height);
        }

        private void OnMouseMoveHandler(object sender, MouseEventArgs e)
        {
            if (_state == BubbleState.Ready)
            {
                _autoHideTimer.Stop();
                bool overClose = !_closeRect.IsEmpty && _closeRect.Contains(e.Location);
                bool overMain = !overClose;
                if (overClose != _hoverClose || overMain != _hoverMain)
                {
                    _hoverClose = overClose;
                    _hoverMain = overMain;
                    this.Invalidate();
                }
            }
            else if (_state == BubbleState.Loading || _state == BubbleState.Error)
            {
                if (!_hoverMain)
                {
                    _hoverMain = true;
                    this.Invalidate();
                }
            }
        }

        private void OnMouseLeaveHandler(object sender, EventArgs e)
        {
            _hoverMain = false;
            _hoverClose = false;
            this.Invalidate();
            if (_state == BubbleState.Ready)
            {
                RestartAutoHide(1800);
            }
        }

        private void OnMouseDownHandler(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                if (_state == BubbleState.Loading)
                {
                    EventHandler cancel = CancelClicked;
                    if (cancel != null) cancel(this, EventArgs.Empty);
                }
                HideBubble();
                return;
            }

            if (e.Button != MouseButtons.Left) return;

            if (_state == BubbleState.Ready)
            {
                if (!_closeRect.IsEmpty && _closeRect.Contains(e.Location))
                {
                    HideBubble();
                    return;
                }
                EventHandler handler = OptimizeClicked;
                if (handler != null) handler(this, EventArgs.Empty);
            }
            else if (_state == BubbleState.Loading)
            {
                EventHandler cancel = CancelClicked;
                if (cancel != null) cancel(this, EventArgs.Empty);
            }
            else if (_state == BubbleState.Error)
            {
                EventHandler errHandler = ErrorClicked;
                if (errHandler != null) errHandler(this, EventArgs.Empty);
                HideBubble();
            }
            else if (_state == BubbleState.Success)
            {
                HideBubble();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            float scale = g.DpiX / 96.0f;
            Rectangle rect = new Rectangle(0, 0, this.Width - 1, this.Height - 1);

            Color bg;
            Color border;
            Color accent;
            Color textColor = Color.FromArgb(244, 246, 250);

            if (_state == BubbleState.Success)
            {
                bg = Color.FromArgb(20, 62, 46);
                border = Color.FromArgb(46, 160, 108);
                accent = Color.FromArgb(88, 224, 158);
            }
            else if (_state == BubbleState.Error)
            {
                bg = Color.FromArgb(68, 28, 32);
                border = Color.FromArgb(196, 76, 86);
                accent = Color.FromArgb(255, 130, 138);
            }
            else if (_state == BubbleState.Loading)
            {
                bg = Color.FromArgb(30, 34, 48);
                border = Color.FromArgb(98, 134, 245);
                accent = Color.FromArgb(132, 168, 255);
            }
            else
            {
                bg = _hoverMain ? Color.FromArgb(42, 46, 62) : Color.FromArgb(28, 30, 38);
                border = _hoverMain ? Color.FromArgb(124, 152, 255) : Color.FromArgb(64, 68, 86);
                accent = Color.FromArgb(250, 204, 82);
            }

            using (SolidBrush bgBrush = new SolidBrush(bg))
            {
                g.FillRectangle(bgBrush, this.ClientRectangle);
            }
            using (GraphicsPath borderPath = CreateRoundedRect(new RectangleF(0.6f, 0.6f, this.Width - 1.4f, this.Height - 1.4f), 8f * scale))
            using (Pen borderPen = new Pen(border, Math.Max(1f, 1.2f * scale)))
            {
                g.DrawPath(borderPen, borderPath);
            }

            int centerY = this.Height / 2;
            int iconX = (int)(16 * scale);

            if (_state == BubbleState.Ready)
            {
                DrawSparkleIcon(g, iconX, centerY, 6.2f * scale, accent);
            }
            else if (_state == BubbleState.Loading)
            {
                DrawSmoothSpinner(g, iconX, centerY, 5.8f * scale, accent, _animWatch.Elapsed.TotalSeconds, scale);
            }
            else if (_state == BubbleState.Success)
            {
                DrawCheckIcon(g, iconX, centerY, 5.2f * scale, accent);
            }
            else if (_state == BubbleState.Error)
            {
                DrawCrossIcon(g, iconX, centerY, 4.5f * scale, accent);
            }

            string label = _displayText;
            if (_state == BubbleState.Loading)
            {
                int dots = ((int)(_animWatch.Elapsed.TotalSeconds / 0.36)) % 4;
                label = "优化中" + new string('.', dots);
            }

            int textX = (int)(28 * scale);
            using (Font font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular))
            using (SolidBrush textBrush = new SolidBrush(textColor))
            {
                SizeF sz = g.MeasureString(label, font);
                float textY = (this.Height - sz.Height) / 2.0f + 0.5f;
                g.DrawString(label, font, textBrush, textX, textY);
            }

            if (_state == BubbleState.Ready)
            {
                int closeSize = (int)(20 * scale);
                int closeX = this.Width - closeSize - (int)(6 * scale);
                int closeY = (this.Height - closeSize) / 2;
                _closeRect = new Rectangle(closeX, closeY, closeSize, closeSize);

                if (_hoverClose)
                {
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(68, 72, 92)))
                    {
                        g.FillEllipse(hb, _closeRect);
                    }
                }
                Color closeColor = _hoverClose ? Color.White : Color.FromArgb(148, 154, 174);
                DrawCrossIcon(g, closeX + closeSize / 2f, closeY + closeSize / 2f, 3.6f * scale, closeColor);
            }
            else
            {
                _closeRect = Rectangle.Empty;
            }
        }

        private static void DrawSparkleIcon(Graphics g, float cx, float cy, float r, Color color)
        {
            PointF[] pts = new PointF[]
            {
                new PointF(cx, cy - r),
                new PointF(cx + r * 0.28f, cy - r * 0.28f),
                new PointF(cx + r, cy),
                new PointF(cx + r * 0.28f, cy + r * 0.28f),
                new PointF(cx, cy + r),
                new PointF(cx - r * 0.28f, cy + r * 0.28f),
                new PointF(cx - r, cy),
                new PointF(cx - r * 0.28f, cy - r * 0.28f)
            };
            using (SolidBrush b = new SolidBrush(color))
            {
                g.FillPolygon(b, pts);
            }
        }

        private static void DrawSmoothSpinner(Graphics g, float cx, float cy, float r, Color color, double elapsedSec, float scale)
        {
            float stroke = Math.Max(1.8f, 2.0f * scale);
            RectangleF box = new RectangleF(cx - r, cy - r, r * 2f, r * 2f);

            // Subtle circular track
            using (Pen track = new Pen(Color.FromArgb(46, color), stroke))
            {
                g.DrawEllipse(track, box);
            }

            // Smooth 60 FPS continuous rotation with gentle Material-style breathing sweep & comet-tail fade
            float baseAngle = (float)((elapsedSec * 390.0) % 360.0);
            float sweep = 135f + 55f * (float)Math.Sin(elapsedSec * 3.4);
            int segments = 18;
            float segSweep = sweep / segments;

            for (int i = 0; i < segments; i++)
            {
                float t = (float)(i + 1) / segments;
                int alpha = (int)(25 + 230 * (t * t));
                if (alpha > 255) alpha = 255;

                using (Pen p = new Pen(Color.FromArgb(alpha, color), stroke))
                {
                    p.StartCap = (i == 0) ? LineCap.Round : LineCap.Flat;
                    p.EndCap = (i == segments - 1) ? LineCap.Round : LineCap.Flat;
                    float segStart = baseAngle + i * segSweep;
                    g.DrawArc(p, box, segStart, segSweep + 1.5f);
                }
            }
        }

        private static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            if (d > bounds.Width) d = bounds.Width;
            if (d > bounds.Height) d = bounds.Height;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void DrawCheckIcon(Graphics g, float cx, float cy, float r, Color color)
        {
            using (Pen p = new Pen(color, 2f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                g.DrawLines(p, new PointF[]
                {
                    new PointF(cx - r * 0.85f, cy),
                    new PointF(cx - r * 0.15f, cy + r * 0.65f),
                    new PointF(cx + r * 0.9f, cy - r * 0.65f)
                });
            }
        }

        private static void DrawCrossIcon(Graphics g, float cx, float cy, float r, Color color)
        {
            using (Pen p = new Pen(color, 1.6f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawLine(p, cx - r, cy - r, cx + r, cy + r);
                g.DrawLine(p, cx + r, cy - r, cx - r, cy + r);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _autoHideTimer.Dispose();
                _animTimer.Dispose();
                _fgWatchTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

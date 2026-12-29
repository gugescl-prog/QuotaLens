using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace QuotaLens
{
    static class Desktop
    {
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hwnd, out Rectangle bounds);
        [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out Rectangle bounds);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint command);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,
                                                                  int x, int y, int width, int height, uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        public delegate void WindowEvent(IntPtr hook, uint eventId, IntPtr hwnd,
                                         int objectId, int childId, uint threadId, uint time);
        [DllImport("user32.dll")]
        static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WindowEvent callback,
                                             int processId, uint threadId, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);

        public static IntPtr WatchForeground(WindowEvent callback)
        {
            const uint foreground = 3; // EVENT_SYSTEM_FOREGROUND
            return SetWinEventHook(foreground, foreground, IntPtr.Zero, callback, 0, 0, 0);
        }

        public static bool IsCloaked(IntPtr window)
        {
            int value;
            return DwmGetWindowAttribute(window, 14, out value, sizeof(int)) == 0 && value != 0;
        }

        public static void StackAbove(IntPtr bar, IntPtr host)
        {
            const int exStyle = -20, topmost = 8;
            const uint previous = 3, noMove = 2, noSize = 1, noActivate = 16, noOwnerOrder = 512;
            IntPtr above = GetWindow(host, previous);
            if (above == bar) return;
            // Inserting behind a topmost window can promote a normal window to topmost.
            if (above != IntPtr.Zero && (GetWindowLong(above, exStyle) & topmost) != 0)
                above = IntPtr.Zero;
            SetWindowPos(bar, above, 0, 0, 0, 0, noMove | noSize | noActivate | noOwnerOrder);
        }

        public static void MoveHost(IntPtr host, Point position)
        {
            const uint noSize = 1, noOrder = 4, noActivate = 16, asyncPosition = 0x4000;
            SetWindowPos(host, IntPtr.Zero, position.X, position.Y, 0, 0,
                         noSize | noOrder | noActivate | asyncPosition);
        }

        public static IntPtr FindChatGpt()
        {
            IntPtr candidate = IntPtr.Zero;
            foreach (var process in Process.GetProcessesByName("ChatGPT"))
            {
                using (process)
                {
                    try
                    {
                        var window = process.MainWindowHandle;
                        if (window != IntPtr.Zero && !IsIconic(window) && !IsCloaked(window) && IsChatGpt(window))
                            candidate = window;
                    }
                    catch (InvalidOperationException) { }
                }
            }
            return candidate;
        }

        public static IntPtr WatchLocation(IntPtr hwnd, WindowEvent callback)
        {
            const uint locationChange = 0x800B; // EVENT_OBJECT_LOCATIONCHANGE
            const uint outOfContext = 0; // Deliver callbacks on this UI thread.
            int pid;
            uint thread = GetWindowThreadProcessId(hwnd, out pid);
            if (thread == 0 || pid == 0) return IntPtr.Zero;
            return SetWinEventHook(locationChange, locationChange, IntPtr.Zero, callback,
                                   pid, thread, outOfContext);
        }

        [DllImport("user32.dll", CharSet=CharSet.Unicode)]
        static extern int GetClassName(IntPtr hwnd, StringBuilder buffer, int size);

        public static bool IsChatGpt(IntPtr hwnd)
        {
            int pid;
            var name = new StringBuilder(64);
            if (GetClassName(hwnd, name, name.Capacity) == 0 || name.ToString() != "Chrome_WidgetWin_1")
                return false;
            GetWindowThreadProcessId(hwnd, out pid);
            try
            {
                using (var process = Process.GetProcessById(pid))
                    return string.Equals(process.ProcessName, "ChatGPT", StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }

        [STAThread]
        static void Main(string[] args)
        {
            if (Lifetime.StopRequested(args)) return;
            bool first;
            using (var mutex = new Mutex(true, @"Local\QuotaLens.TitleBar", out first))
            {
                if (!first) return;
                SetProcessDpiAwarenessContext(new IntPtr(-4));
                Application.EnableVisualStyles();
                using (var lifetime = new Lifetime())
                using (var bar = new TitleBar()) Application.Run();
            }
        }
    }

    abstract class Surface : Form
    {
        protected static readonly Color Ink = Color.FromArgb(239,244,250);
        protected static readonly Color Muted = Color.FromArgb(169,183,199);
        protected static readonly Color Mint = Color.FromArgb(95,222,195);
        protected static readonly Color Blue = Color.FromArgb(153,185,255);
        protected static readonly Color Gold = Color.FromArgb(255,196,105);
        protected static readonly Color Line = Color.FromArgb(61,73,86);
        protected float zoom = 1;
        protected int units;
        readonly int height;
        readonly int radius;

        protected Surface(int height, int radius)
        {
            this.height = height;
            this.radius = radius;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(25,32,40);
        }

        public void Place(int center, int y, int width, float scale)
        {
            bool resized = units != width || zoom != scale;
            zoom = scale;
            units = width;
            int pixels = (int)Math.Round(width * scale);
            var bounds = new Rectangle(center - pixels / 2, y, pixels, (int)Math.Round(height * scale));
            if (Bounds != bounds) Bounds = bounds;
            if (!resized) return;
            using (var shape = Rounded(0,0,Width,Height,radius * scale))
            {
                var old = Region;
                Region = new Region(shape);
                if (old != null) old.Dispose();
            }
            Invalidate();
        }

        protected static GraphicsPath Rounded(float x, float y, float w, float h, float r)
        {
            var path = new GraphicsPath();
            float d = Math.Min(2*r, Math.Min(w,h));
            path.AddArc(x,y,d,d,180,90);
            path.AddArc(x+w-d,y,d,d,270,90);
            path.AddArc(x+w-d,y+h-d,d,d,0,90);
            path.AddArc(x,y+h-d,d,d,90,90);
            path.CloseFigure();
            return path;
        }

        protected static void Write(Graphics g, string value, float x, float y, float width, float h,
                                    float size, Color color, bool bold = false, StringAlignment align = StringAlignment.Near)
        {
            using (var font = new Font("Microsoft YaHei UI",size,bold ? FontStyle.Bold : FontStyle.Regular,GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat(StringFormatFlags.NoWrap))
            {
                format.Alignment = align;
                format.LineAlignment = StringAlignment.Center;
                g.DrawString(value,font,brush,new RectangleF(x,y,width,h),format);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.ScaleTransform(zoom,zoom);
            using (var path = Rounded(.6f,.6f,units-1.2f,height-1.2f,radius-.6f))
            using (var pen = new Pen(Line,.9f)) g.DrawPath(pen,path);
            DrawContent(g);
        }

        protected abstract void DrawContent(Graphics g);

        protected static bool Live(Cap cap) { return cap != null && cap.until > DateTime.Now; }
        protected static string Percent(Cap cap)
        {
            if (cap == null) return "暂无记录";
            return Live(cap) ? cap.left+"%" : "待更新";
        }
        protected static Color Accent(Cap cap, Color color)
        {
            if (!Live(cap)) return Muted;
            return cap.left <= 10 ? Color.Salmon : cap.left <= 20 ? Gold : color;
        }
    }

    sealed class TitleBar : Surface
    {
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        readonly Reader reader = new Reader();
        readonly Details details;
        Snapshot snapshot = new Snapshot();
        readonly Desktop.WindowEvent locationChanged, foregroundChanged;
        IntPtr host, lastWindow, locationHook, foregroundHook;
        DateTime nextScan, nextPaint, nextSearch;
        bool busy, failed, hover, pressed, dragging;
        Point pressPoint, dragOffset;

        public TitleBar() : base(28,14)
        {
            Text = "QuotaLens · 标题栏";
            Cursor = Cursors.Hand;
            details = new Details(this);
            locationChanged = OnLocationChanged;
            foregroundChanged = delegate { Follow(); };
            foregroundHook = Desktop.WatchForeground(foregroundChanged);
            tick.Interval = 150;
            tick.Tick += delegate { Follow(); };
            tick.Start();
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                return cp;
            }
        }

        public Cap Short { get { return snapshot.fiveHourRecord == null ? null : snapshot.fiveHourRecord.shortCap; } }
        public Cap Week { get { return snapshot.weeklyRecord == null ? null : snapshot.weeklyRecord.week; } }
        public bool Busy { get { return busy; } }
        bool Stale(Record record)
        {
            return record != null && DateTime.Now - record.time > TimeSpan.FromMinutes(10);
        }
        public string Stamp
        {
            get
            {
                if (failed) return "读取失败 · 请重试";
                if (snapshot.latest == null) return busy ? "正在读取本机记录" : "暂无本机额度记录";
                string prefix = snapshot.partial ? "部分记录" : "本机快照";
                if (Stale(snapshot.fiveHourRecord) || Stale(snapshot.weeklyRecord)) prefix = "旧快照";
                return prefix+" · "+snapshot.latest.time.ToString("MM/dd HH:mm:ss 'UTC'zzz");
            }
        }

        public void Scan()
        {
            if (busy) return;
            busy = true;
            nextScan = DateTime.UtcNow.AddSeconds(15);
            details.Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                Snapshot result = null;
                try { result = reader.Scan(Reader.Root); }
                catch (System.IO.IOException) { }
                catch (UnauthorizedAccessException) { }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        busy = false;
                        failed = result == null;
                        if (!failed) snapshot = result;
                        Invalidate();
                        details.Invalidate();
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        void TrackWindow(IntPtr window)
        {
            if (host == window) return;
            pressed = false;
            if (details.Visible) details.Hide();
            if (locationHook != IntPtr.Zero) Desktop.UnhookWinEvent(locationHook);
            host = window;
            locationHook = host == IntPtr.Zero ? IntPtr.Zero : Desktop.WatchLocation(host, locationChanged);
            // The timer also covers missed events and hosts opened in the background.
            tick.Interval = host != IntPtr.Zero && locationHook == IntPtr.Zero ? 15 : 150;
        }

        void OnLocationChanged(IntPtr hook, uint eventId, IntPtr hwnd, int objectId,
                               int childId, uint threadId, uint time)
        {
            // Ignore child controls and any pending notifications from a previous window.
            if (hook != locationHook || hwnd != host || objectId != 0 || childId != 0 || !Visible) return;
            PositionSurfaces();
        }

        void Follow()
        {
            IntPtr active = Desktop.GetForegroundWindow();
            if (active != lastWindow)
            {
                lastWindow = active;
                if (Desktop.IsChatGpt(active)) TrackWindow(active);
            }
            if (host != IntPtr.Zero && !Desktop.IsWindow(host)) TrackWindow(IntPtr.Zero);
            if (host == IntPtr.Zero && DateTime.UtcNow >= nextSearch)
            {
                nextSearch = DateTime.UtcNow.AddSeconds(2);
                TrackWindow(Desktop.FindChatGpt());
            }
            if (!PositionSurfaces())
            {
                if (details.Visible) details.Hide();
                if (Visible) Hide();
                return;
            }
            if (!Visible)
            {
                Show();
                Scan();
            }
            Desktop.StackAbove(Handle, host);
            if (DateTime.UtcNow >= nextScan) Scan();
            if (DateTime.UtcNow < nextPaint) return;
            nextPaint = DateTime.UtcNow.AddSeconds(1);
            Invalidate();
            if (details.Visible) details.Invalidate();
        }

        bool PositionSurfaces()
        {
            Rectangle client;
            Point origin = Point.Empty;
            if (host == IntPtr.Zero || !Desktop.IsWindowVisible(host) || Desktop.IsIconic(host) || Desktop.IsCloaked(host)
                || !Desktop.GetClientRect(host,out client) || !Desktop.ClientToScreen(host,ref origin))
                return false;
            float scale = Desktop.GetDpiForWindow(host)/96f;
            if (scale <= 0 || client.Width < 578*scale || client.Height < 225*scale) return false;

            // Read current coordinates even if several moves were queued together.
            int w = (int)(client.Width/scale);
            int width = w >= 930 ? 456 : w >= 830 ? 360 : w >= 690 ? 220 : 110;
            int center = origin.X + Math.Max(client.Width/2,(int)((324+width/2)*scale));
            Place(center,origin.Y+(int)Math.Round(4*scale),width,scale);
            if (details.Visible) PositionDetails();
            return true;
        }

        void PositionDetails()
        {
            var work = Screen.FromControl(this).WorkingArea;
            int half = (int)Math.Ceiling(270*zoom);
            int center = Math.Max(work.Left+half,Math.Min(Left+Width/2,work.Right-half));
            int y = Math.Min(Bottom+(int)(8*zoom),work.Bottom-(int)(196*zoom));
            details.Place(center,y,540,zoom);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            pressPoint = PointToScreen(e.Location);
            pressed = true;
            dragging = false;
            Capture = true;
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) pressed = false;
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!pressed || (e.Button & MouseButtons.Left) == 0) return;
            Point current = Cursor.Position;
            if (!dragging)
            {
                Size threshold = SystemInformation.DragSize;
                if (Math.Abs(current.X - pressPoint.X) < threshold.Width &&
                    Math.Abs(current.Y - pressPoint.Y) < threshold.Height) return;
                if (!Desktop.IsWindow(host)) return;
                dragging = true;
                if (details.Visible) details.Hide();
                Desktop.SetForegroundWindow(host);
                // Preserve the grab point even if restoring changes the bar's width.
                double fraction = (pressPoint.X - Left) / (double)Width;
                int grabY = pressPoint.Y - Top;
                if (Desktop.IsZoomed(host))
                {
                    Desktop.ShowWindow(host, 9); // SW_RESTORE
                    PositionSurfaces();
                }
                Rectangle window;
                if (!Desktop.GetWindowRect(host, out window)) { Capture = false; return; }
                dragOffset = new Point(Left - window.Left + (int)Math.Round(fraction * Width),
                                       Top - window.Top + grabY);
            }
            Desktop.MoveHost(host, new Point(current.X - dragOffset.X, current.Y - dragOffset.Y));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!pressed || e.Button != MouseButtons.Left) return;
            pressed = false;
            Capture = false;
            if (dragging) return;
            if (!ClientRectangle.Contains(e.Location)) return;
            if (details.Visible) details.Hide();
            else
            {
                Desktop.SetForegroundWindow(host);
                PositionDetails();
                details.Show();
                details.Activate();
                Scan();
            }
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); }

        void Group(Graphics g, int x, string name, Cap cap, Color color, bool stale)
        {
            color = Accent(cap,color);
            using (var track = new Pen(Line,2)) g.DrawEllipse(track,x,8,12,12);
            if (Live(cap) && cap.left > 0)
            {
                using (var pen = new Pen(color,2))
                    g.DrawArc(pen,x,8,12,12,-90,3.6f*cap.left);
            }
            int label = name == "每周" ? 31 : 44;
            Write(g,name,x+18,0,label,27,12,Ink);
            int start = x+18+label;
            Write(g,Percent(cap),start,0,49,27,Live(cap) ? 13 : 10,color,true);
            if (units < 300 || !Live(cap)) return;
            bool shortCycle = cap.window_minutes == 300;
            string time = cap.until.ToString(shortCycle || cap.until.Date == DateTime.Today ? "HH:mm" : "MM/dd HH:mm");
            if (units >= 400)
            {
                if (shortCycle && cap.until.Date > DateTime.Today) time = "明日 "+time;
                else time += stale || failed ? " 旧快照" : " 重置";
            }
            int gap = cap.left == 100 ? 48 : 42;
            Write(g,time,start+gap,0,120,27,units < 400 ? 11 : 11.5f,stale || failed ? Gold : Muted);
        }

        protected override void DrawContent(Graphics g)
        {
            if (hover || details.Visible)
                using (var fill = new SolidBrush(Color.FromArgb(16,Color.White)))
                    g.FillRectangle(fill,0,0,units,28);
            if (units == 110)
            {
                Write(g,Percent(Short),4,0,50,28,11,Accent(Short,Mint),true,StringAlignment.Center);
                Write(g,Percent(Week),56,0,50,28,11,Accent(Week,Blue),true,StringAlignment.Center);
                return;
            }
            int divider = units == 456 ? 202 : units == 360 ? 162 : 113;
            Group(g,12,"5 小时",Short,Mint,Stale(snapshot.fiveHourRecord));
            using (var pen = new Pen(Line,1)) g.DrawLine(pen,divider,7,divider,21);
            Group(g,divider+13,"每周",Week,Blue,Stale(snapshot.weeklyRecord));
            if (units > 300)
            {
                int dy = details.Visible ? -2 : 2;
                using (var pen = new Pen(Muted,1.4f))
                    g.DrawLines(pen,new[]{new Point(units-22,14-dy),new Point(units-18,14+dy),new Point(units-14,14-dy)});
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (foregroundHook != IntPtr.Zero) Desktop.UnhookWinEvent(foregroundHook);
                foregroundHook = IntPtr.Zero;
                TrackWindow(IntPtr.Zero);
                tick.Dispose();
                details.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    sealed class Details : Surface
    {
        readonly TitleBar bar;
        readonly Rectangle refresh = new Rectangle(430,16,90,30);
        DateTime refreshedUntil;
        bool hover;

        public Details(TitleBar bar) : base(190,16)
        {
            this.bar = bar;
            Text = "QuotaLens · 剩余额度";
            ShowIcon = false;
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            };
            Deactivate += delegate { Hide(); bar.Invalidate(); };
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) Hide();
            };
        }

        bool OnRefresh(MouseEventArgs e) { return refresh.Contains((int)(e.X/zoom),(int)(e.Y/zoom)); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (hover == OnRefresh(e)) return;
            hover = !hover;
            Cursor = hover ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Cursor = Cursors.Default; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && OnRefresh(e))
            {
                refreshedUntil = DateTime.UtcNow.AddSeconds(1.5);
                bar.Scan();
            }
        }

        static void Column(Graphics g, int x, string name, Cap cap, Color color)
        {
            color = Accent(cap,color);
            Write(g,name,x,68,100,30,14,Ink,true);
            Write(g,Percent(cap),x+90,60,144,42,Live(cap) ? 27 : 16,color,true,StringAlignment.Far);
            using (var path = Rounded(x,107,234,7,3.5f))
            using (var brush = new SolidBrush(Line)) g.FillPath(brush,path);
            if (!Live(cap)) return;
            if (cap.left > 0)
                using (var path = Rounded(x,107,234*cap.left/100f,7,3.5f))
                using (var brush = new SolidBrush(color)) g.FillPath(brush,path);
            var remaining = cap.until-DateTime.Now;
            string days = remaining.Days > 0 ? remaining.Days+" 天 " : "";
            Write(g,days+remaining.ToString(@"hh\:mm\:ss")+" 后重置",x,124,234,22,13,Ink);
            Write(g,cap.until.ToString("MM/dd HH:mm")+" 重置",x,148,234,21,12,Muted);
        }

        protected override void DrawContent(Graphics g)
        {
            using (var pen = new Pen(Mint,3.2f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLine(pen,24,30,24,37);
                g.DrawLine(pen,30,23,30,37);
                g.DrawLine(pen,36,33,36,37);
            }
            Write(g,"剩余额度",46,14,90,32,17,Ink,true);
            Write(g,bar.Stamp,141,15,285,32,11.5f,Muted);
            using (var path = Rounded(refresh.X,refresh.Y,refresh.Width,refresh.Height,15))
            using (var pen = new Pen(hover ? Mint : Line,1)) g.DrawPath(pen,path);
            string label = bar.Busy ? "刷新中…" : DateTime.UtcNow < refreshedUntil ? "已刷新" : "刷新用量";
            Write(g,label,430,16,90,29,12,hover ? Mint : Ink,false,StringAlignment.Center);
            using (var pen = new Pen(Line,.7f)) g.DrawLine(pen,22,58,518,58);
            Column(g,22,"5 小时",bar.Short,Mint);
            Column(g,284,"每周",bar.Week,Blue);
        }
    }
}

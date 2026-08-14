using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CodexQuotaWidget
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool created;
            using (Mutex mutex = new Mutex(true, "Local\\CodexQuotaWidget.Singleton", out created))
            {
                if (!created) return;
                Native.TryEnablePerMonitorDpi();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new QuotaWidgetForm());
            }
        }
    }

    internal sealed class QuotaSnapshot
    {
        public double UsedPercent;
        public int WindowMinutes;
        public long ResetsAt;
        public string PlanType;
        public string ReachedType;
        public DateTime EventTimeUtc;
        public string SourceFile;
        public bool HasCredits;
        public bool Unlimited;
        public string Balance;

        public double RemainingPercent
        {
            get { return Math.Max(0, Math.Min(100, 100.0 - UsedPercent)); }
        }
    }

    internal sealed class QuotaReader : IDisposable
    {
        private readonly string sessionsRoot;
        private readonly FileSystemWatcher watcher;
        private readonly object changeLock = new object();
        private string currentFile;
        private DateTime currentWriteUtc = DateTime.MinValue;
        private DateTime lastDiscoveryUtc = DateTime.MinValue;
        private bool changePending = true;

        private static readonly Regex PrimaryRegex = new Regex(
            "\\\"primary\\\"\\s*:\\s*\\{[^{}]*?\\\"used_percent\\\"\\s*:\\s*(?<used>[0-9.]+)[^{}]*?\\\"window_minutes\\\"\\s*:\\s*(?<window>[0-9]+)[^{}]*?\\\"resets_at\\\"\\s*:\\s*(?<reset>[0-9]+)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex PlanRegex = new Regex("\\\"plan_type\\\"\\s*:\\s*\\\"(?<value>[^\\\"]*)\\\"", RegexOptions.Compiled);
        private static readonly Regex ReachedRegex = new Regex("\\\"rate_limit_reached_type\\\"\\s*:\\s*(?:null|\\\"(?<value>[^\\\"]*)\\\")", RegexOptions.Compiled);
        private static readonly Regex TimestampRegex = new Regex("^\\{\\\"timestamp\\\":\\\"(?<value>[^\\\"]+)\\\"", RegexOptions.Compiled);
        private static readonly Regex CreditsRegex = new Regex(
            "\\\"credits\\\"\\s*:\\s*\\{[^{}]*?\\\"has_credits\\\"\\s*:\\s*(?<has>true|false)[^{}]*?\\\"unlimited\\\"\\s*:\\s*(?<unlimited>true|false)[^{}]*?\\\"balance\\\"\\s*:\\s*\\\"(?<balance>[^\\\"]*)\\\"",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public QuotaReader()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            sessionsRoot = Path.Combine(home, ".codex", "sessions");
            if (Directory.Exists(sessionsRoot))
            {
                watcher = new FileSystemWatcher(sessionsRoot, "*.jsonl");
                watcher.IncludeSubdirectories = true;
                watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite |
                    NotifyFilters.Size | NotifyFilters.CreationTime;
                watcher.Changed += OnSessionChanged;
                watcher.Created += OnSessionChanged;
                watcher.Renamed += OnSessionRenamed;
                watcher.Deleted += OnSessionChanged;
                watcher.EnableRaisingEvents = true;
            }
        }

        private void OnSessionChanged(object sender, FileSystemEventArgs e)
        {
            lock (changeLock) changePending = true;
        }

        private void OnSessionRenamed(object sender, RenamedEventArgs e)
        {
            lock (changeLock) changePending = true;
        }

        public QuotaSnapshot TryReadLatest(bool force)
        {
            try
            {
                DateTime now = DateTime.UtcNow;
                bool changed;
                lock (changeLock)
                {
                    changed = changePending;
                    changePending = false;
                }
                if (currentFile == null || force || changed || (now - lastDiscoveryUtc).TotalSeconds >= 2)
                {
                    DiscoverLatestFile();
                    lastDiscoveryUtc = now;
                }

                if (String.IsNullOrEmpty(currentFile) || !File.Exists(currentFile)) return null;
                DateTime writeUtc = File.GetLastWriteTimeUtc(currentFile);
                if (!force && !changed && writeUtc == currentWriteUtc) return null;
                currentWriteUtc = writeUtc;
                return FindMostRecentQuotaSnapshot(64);
            }
            catch
            {
                return null;
            }
        }

        public void Dispose()
        {
            if (watcher != null) watcher.Dispose();
        }

        private void DiscoverLatestFile()
        {
            if (!Directory.Exists(sessionsRoot)) return;
            string latest = null;
            DateTime latestTime = DateTime.MinValue;
            foreach (string file in Directory.EnumerateFiles(sessionsRoot, "*.jsonl", SearchOption.AllDirectories))
            {
                DateTime time;
                try { time = File.GetLastWriteTimeUtc(file); }
                catch { continue; }
                if (time > latestTime)
                {
                    latestTime = time;
                    latest = file;
                }
            }
            if (!String.Equals(latest, currentFile, StringComparison.OrdinalIgnoreCase))
            {
                currentFile = latest;
                currentWriteUtc = DateTime.MinValue;
            }
        }

        private QuotaSnapshot FindMostRecentQuotaSnapshot(int maxFiles)
        {
            if (!Directory.Exists(sessionsRoot)) return null;
            IEnumerable<string> candidates = Directory.EnumerateFiles(sessionsRoot, "*.jsonl", SearchOption.AllDirectories)
                .OrderByDescending(delegate(string file)
                {
                    try { return File.GetLastWriteTimeUtc(file); }
                    catch { return DateTime.MinValue; }
                })
                .Take(maxFiles);

            QuotaSnapshot best = null;
            foreach (string file in candidates)
            {
                QuotaSnapshot value = ParseTail(file);
                if (value != null && (best == null || value.EventTimeUtc > best.EventTimeUtc)) best = value;
            }
            return best;
        }

        private static QuotaSnapshot ParseTail(string file)
        {
            QuotaSnapshot fast = ParseTail(file, 2 * 1024 * 1024);
            if (fast != null) return fast;
            return ParseTail(file, 12 * 1024 * 1024);
        }

        private static QuotaSnapshot ParseTail(string file, int maxTailBytes)
        {
            byte[] bytes;
            using (FileStream stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long start = Math.Max(0, stream.Length - maxTailBytes);
                stream.Seek(start, SeekOrigin.Begin);
                bytes = new byte[stream.Length - start];
                int read = 0;
                while (read < bytes.Length)
                {
                    int amount = stream.Read(bytes, read, bytes.Length - read);
                    if (amount <= 0) break;
                    read += amount;
                }
                if (read != bytes.Length) Array.Resize(ref bytes, read);
            }

            string text = Encoding.UTF8.GetString(bytes);
            string[] lines = text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string line = lines[i];
                if (line.IndexOf("\"type\":\"token_count\"", StringComparison.Ordinal) < 0 ||
                    line.IndexOf("\"rate_limits\"", StringComparison.Ordinal) < 0) continue;

                Match primary = PrimaryRegex.Match(line);
                if (!primary.Success) continue;

                double used;
                int window;
                long reset;
                if (!Double.TryParse(primary.Groups["used"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out used)) continue;
                if (!Int32.TryParse(primary.Groups["window"].Value, out window)) continue;
                if (!Int64.TryParse(primary.Groups["reset"].Value, out reset)) continue;

                QuotaSnapshot result = new QuotaSnapshot();
                result.UsedPercent = used;
                result.WindowMinutes = window;
                result.ResetsAt = reset;
                result.SourceFile = file;

                Match plan = PlanRegex.Match(line);
                result.PlanType = plan.Success ? plan.Groups["value"].Value : "unknown";
                Match reached = ReachedRegex.Match(line);
                result.ReachedType = reached.Success ? reached.Groups["value"].Value : "";

                Match credits = CreditsRegex.Match(line);
                if (credits.Success)
                {
                    result.HasCredits = String.Equals(credits.Groups["has"].Value, "true", StringComparison.OrdinalIgnoreCase);
                    result.Unlimited = String.Equals(credits.Groups["unlimited"].Value, "true", StringComparison.OrdinalIgnoreCase);
                    result.Balance = credits.Groups["balance"].Value;
                }

                Match timestamp = TimestampRegex.Match(line);
                DateTime eventTime;
                if (timestamp.Success && DateTime.TryParse(timestamp.Groups["value"].Value, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out eventTime))
                    result.EventTimeUtc = eventTime.ToUniversalTime();
                else
                    result.EventTimeUtc = File.GetLastWriteTimeUtc(file);

                return result;
            }
            return null;
        }
    }

    internal sealed class QuotaWidgetForm : Form
    {
        private readonly System.Windows.Forms.Timer followTimer;
        private readonly System.Threading.Timer slideTimer;
        private readonly System.Windows.Forms.Timer dataTimer;
        private readonly System.Windows.Forms.Timer animationTimer;
        private readonly QuotaReader reader = new QuotaReader();
        private readonly Native.WinEventDelegate windowEventDelegate;
        private IntPtr locationChangeHook = IntPtr.Zero;
        private IntPtr moveSizeHook = IntPtr.Zero;
        private IntPtr foregroundHook = IntPtr.Zero;
        private int followUpdateQueued;
        private int slideFrameQueued;
        private bool slideAnimating;
        private bool highResolutionTimerActive;
        private bool widgetIsShown;
        private long slideStartedAt;
        private int slideTargetX;
        private int slideTargetY;
        private IntPtr codexWindow = IntPtr.Zero;
        private Rectangle lastCodexRect = Rectangle.Empty;
        private QuotaSnapshot snapshot;
        private double displayedRemaining = 0;
        private double targetRemaining = 0;
        private double animationStartRemaining = 0;
        private DateTime animationStartedAt = DateTime.UtcNow;
        private bool forceRefresh = true;
        private bool quitting;
        private int dpi = 96;

        private static readonly Color BackgroundColor = Color.FromArgb(255, 32, 32, 32);
        private static readonly Color TextColor = Color.FromArgb(255, 247, 247, 248);
        private static readonly Color MutedColor = Color.FromArgb(255, 176, 178, 183);
        private static readonly Color TrackColor = Color.FromArgb(255, 84, 86, 91);

        public QuotaWidgetForm()
        {
            Text = "Codex 额度";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = BackgroundColor;
            DoubleBuffered = true;
            Width = 296;
            Height = 124;
            MinimumSize = MaximumSize = Size;
            Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            Opacity = 1.0;
            windowEventDelegate = OnWindowEvent;

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.RenderMode = ToolStripRenderMode.System;
            menu.Items.Add("立即刷新", null, delegate { forceRefresh = true; ReadData(); });
            ToolStripMenuItem startupItem = new ToolStripMenuItem("登录后自动守候");
            startupItem.Checked = IsAutoStartEnabled();
            startupItem.Click += delegate
            {
                SetAutoStart(!startupItem.Checked);
                startupItem.Checked = IsAutoStartEnabled();
            };
            menu.Items.Add(startupItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出小窗", null, delegate { quitting = true; Close(); });
            ContextMenuStrip = menu;

            followTimer = new System.Windows.Forms.Timer();
            followTimer.Interval = 250;
            followTimer.Tick += delegate { FollowCodexWindow(); };

            slideTimer = new System.Threading.Timer(
                delegate { QueueSlideFrame(); }, null, Timeout.Infinite, Timeout.Infinite);

            dataTimer = new System.Windows.Forms.Timer();
            dataTimer.Interval = 1000;
            dataTimer.Tick += delegate { ReadData(); };

            animationTimer = new System.Windows.Forms.Timer();
            animationTimer.Interval = 16;
            animationTimer.Tick += delegate
            {
                const double durationMilliseconds = 800.0;
                double progress = (DateTime.UtcNow - animationStartedAt).TotalMilliseconds / durationMilliseconds;
                if (progress >= 1.0)
                {
                    if (displayedRemaining != targetRemaining)
                    {
                        displayedRemaining = targetRemaining;
                        Invalidate();
                    }
                }
                else
                {
                    progress = Math.Max(0, progress);
                    double easedProgress = 1.0 - Math.Pow(1.0 - progress, 3.0);
                    double nextValue = animationStartRemaining +
                        ((targetRemaining - animationStartRemaining) * easedProgress);
                    if (Math.Abs(nextValue - displayedRemaining) > 0.001)
                    {
                        displayedRemaining = nextValue;
                        Invalidate();
                    }
                }
            };

            Shown += delegate
            {
                HideWidgetWindow();
                InstallWindowTrackingHooks();
                followTimer.Start();
                dataTimer.Start();
                animationTimer.Start();
                ReadData();
            };
            FormClosed += delegate
            {
                CancelShowAnimation();
                slideTimer.Dispose();
                RemoveWindowTrackingHooks();
                reader.Dispose();
            };
        }

        private void InstallWindowTrackingHooks()
        {
            locationChangeHook = Native.SetWinEventHook(
                Native.EVENT_OBJECT_LOCATIONCHANGE, Native.EVENT_OBJECT_LOCATIONCHANGE,
                IntPtr.Zero, windowEventDelegate, 0, 0,
                Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
            moveSizeHook = Native.SetWinEventHook(
                Native.EVENT_SYSTEM_MOVESIZESTART, Native.EVENT_SYSTEM_MOVESIZEEND,
                IntPtr.Zero, windowEventDelegate, 0, 0,
                Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
            foregroundHook = Native.SetWinEventHook(
                Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, windowEventDelegate, 0, 0,
                Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
            followTimer.Interval = locationChangeHook == IntPtr.Zero ? 16 : 250;
        }

        private void RemoveWindowTrackingHooks()
        {
            if (locationChangeHook != IntPtr.Zero)
            {
                Native.UnhookWinEvent(locationChangeHook);
                locationChangeHook = IntPtr.Zero;
            }
            if (moveSizeHook != IntPtr.Zero)
            {
                Native.UnhookWinEvent(moveSizeHook);
                moveSizeHook = IntPtr.Zero;
            }
            if (foregroundHook != IntPtr.Zero)
            {
                Native.UnhookWinEvent(foregroundHook);
                foregroundHook = IntPtr.Zero;
            }
        }

        private void OnWindowEvent(IntPtr hook, uint eventType, IntPtr window,
            int objectId, int childId, uint eventThread, uint eventTime)
        {
            if (eventType == Native.EVENT_SYSTEM_FOREGROUND)
            {
                QueueFollowUpdate();
                return;
            }
            if (window == IntPtr.Zero || window != codexWindow) return;
            if (eventType == Native.EVENT_OBJECT_LOCATIONCHANGE && objectId != Native.OBJID_WINDOW) return;
            QueueFollowUpdate();
        }

        private void QueueFollowUpdate()
        {
            if (IsDisposed || !IsHandleCreated || Interlocked.Exchange(ref followUpdateQueued, 1) != 0) return;
            try
            {
                BeginInvoke(new MethodInvoker(delegate
                {
                    Interlocked.Exchange(ref followUpdateQueued, 0);
                    FollowCodexWindow();
                }));
            }
            catch
            {
                Interlocked.Exchange(ref followUpdateQueued, 0);
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!quitting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideWidgetWindow();
                return;
            }
            base.OnFormClosing(e);
        }

        private void HideWidgetWindow()
        {
            CancelShowAnimation();
            widgetIsShown = false;
            Native.ShowWindow(Handle, Native.SW_HIDE);
            Hide();
        }

        private void StartShowAnimation(int targetX, int targetY)
        {
            slideTargetX = targetX;
            slideTargetY = targetY;
            widgetIsShown = true;
            slideAnimating = true;
            slideStartedAt = Stopwatch.GetTimestamp();
            Opacity = 0.0;
            highResolutionTimerActive = Native.BeginHighResolutionTimer();
            int offset = (int)Math.Round(36 * dpi / 96.0);
            Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST, targetX + offset, targetY, Width, Height,
                Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
            slideTimer.Change(0, 8);
        }

        private void QueueSlideFrame()
        {
            if (IsDisposed || !IsHandleCreated || Interlocked.Exchange(ref slideFrameQueued, 1) != 0) return;
            try
            {
                BeginInvoke(new MethodInvoker(delegate
                {
                    Interlocked.Exchange(ref slideFrameQueued, 0);
                    AdvanceShowAnimation();
                }));
            }
            catch
            {
                Interlocked.Exchange(ref slideFrameQueued, 0);
            }
        }

        private void AdvanceShowAnimation()
        {
            if (!slideAnimating) return;
            if (codexWindow == IntPtr.Zero || !Native.IsWindow(codexWindow) ||
                !Native.IsForegroundRelated(codexWindow, Handle))
            {
                HideWidgetWindow();
                return;
            }

            const double durationMilliseconds = 220.0;
            double elapsedMilliseconds = (Stopwatch.GetTimestamp() - slideStartedAt) *
                1000.0 / Stopwatch.Frequency;
            double progress = Math.Max(0.0, Math.Min(1.0, elapsedMilliseconds / durationMilliseconds));
            double easedProgress = 1.0 - Math.Pow(1.0 - progress, 3.0);
            int offset = (int)Math.Round((36 * dpi / 96.0) * (1.0 - easedProgress));
            Opacity = Math.Min(1.0, 0.12 + (0.88 * easedProgress));
            Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST,
                slideTargetX + offset, slideTargetY, Width, Height,
                Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);

            if (progress >= 1.0)
            {
                slideAnimating = false;
                slideTimer.Change(Timeout.Infinite, Timeout.Infinite);
                EndHighResolutionTimer();
                Opacity = 1.0;
                Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST,
                    slideTargetX, slideTargetY, Width, Height,
                    Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            }
        }

        private void CancelShowAnimation()
        {
            if (slideTimer != null) slideTimer.Change(Timeout.Infinite, Timeout.Infinite);
            slideAnimating = false;
            EndHighResolutionTimer();
            if (!IsDisposed) Opacity = 1.0;
        }

        private void EndHighResolutionTimer()
        {
            if (!highResolutionTimerActive) return;
            Native.EndHighResolutionTimer();
            highResolutionTimerActive = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = dpi / 96f;
            float w = ClientSize.Width;
            float h = ClientSize.Height;

            using (GraphicsPath outer = AttachedRoundedRect(new RectangleF(0, 0, w, h), 26f * scale))
            using (SolidBrush bg = new SolidBrush(BackgroundColor))
            {
                g.FillPath(bg, outer);
            }

            RectangleF ring = new RectangleF(17f * scale, 18f * scale, 82f * scale, 82f * scale);
            Color accent = GetAccentColor(targetRemaining);
            using (Pen track = new Pen(TrackColor, 10f * scale))
            using (Pen progress = new Pen(accent, 10f * scale))
            {
                track.StartCap = track.EndCap = LineCap.Round;
                progress.StartCap = progress.EndCap = LineCap.Round;
                g.DrawArc(track, ring, -90, 360);
                float sweep = (float)(Math.Max(0, Math.Min(100, displayedRemaining)) * 3.6);
                if (sweep > 0.2f) g.DrawArc(progress, ring, -90, sweep);
            }

            string percentText = snapshot == null ? "--" : Math.Round(displayedRemaining).ToString("0", CultureInfo.InvariantCulture) + "%";
            using (Font percentFont = new Font("Segoe UI Semibold", 20f * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush text = new SolidBrush(TextColor))
            {
                StringFormat center = new StringFormat();
                center.Alignment = StringAlignment.Center;
                center.LineAlignment = StringAlignment.Center;
                g.DrawString(percentText, percentFont, text, ring, center);
                center.Dispose();
            }

            float x = 119f * scale;
            using (Font titleFont = new Font("Microsoft YaHei UI", 16f * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font bodyFont = new Font("Microsoft YaHei UI", 12f * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font smallFont = new Font("Microsoft YaHei UI", 11f * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush text = new SolidBrush(TextColor))
            using (SolidBrush muted = new SolidBrush(MutedColor))
            using (SolidBrush accentBrush = new SolidBrush(accent))
            {
                g.DrawString("剩余额度", titleFont, text, x, 20f * scale);
                g.FillEllipse(accentBrush, w - 25f * scale, 24f * scale, 7f * scale, 7f * scale);

                if (snapshot == null)
                {
                    g.DrawString("正在获取额度…", bodyFont, muted, x, 52f * scale);
                }
                else
                {
                    string plan = FriendlyPlan(snapshot.PlanType);
                    string window = FriendlyWindow(snapshot.WindowMinutes);
                    g.DrawString(window + "窗口  ·  " + plan, bodyFont, muted, x, 52f * scale);
                    g.DrawString(ResetText(snapshot.ResetsAt), smallFont, text, x, 79f * scale);
                }
            }
        }

        private void ReadData()
        {
            QuotaSnapshot value = reader.TryReadLatest(forceRefresh);
            forceRefresh = false;
            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (value != null && nowUnix >= value.ResetsAt)
            {
                value.UsedPercent = 0;
                value.ReachedType = "";
            }
            else if (value == null && snapshot != null && nowUnix >= snapshot.ResetsAt)
            {
                snapshot.UsedPercent = 0;
                snapshot.ReachedType = "";
                value = snapshot;
            }
            if (value != null)
            {
                snapshot = value;
                double nextTarget = value.RemainingPercent;
                if (Math.Abs(nextTarget - targetRemaining) > 0.001)
                {
                    animationStartRemaining = displayedRemaining;
                    targetRemaining = nextTarget;
                    animationStartedAt = DateTime.UtcNow;
                }
            }
            Invalidate();
        }

        private void FollowCodexWindow()
        {
            if (codexWindow == IntPtr.Zero || !Native.IsWindow(codexWindow))
            {
                codexWindow = Native.FindCodexMainWindow();
                if (codexWindow != IntPtr.Zero)
                {
                    Native.SetOwner(Handle, codexWindow);
                    forceRefresh = true;
                }
            }

            if (codexWindow == IntPtr.Zero || !Native.IsWindowVisible(codexWindow) || Native.IsIconic(codexWindow))
            {
                HideWidgetWindow();
                return;
            }

            bool shouldBeVisible = Native.IsForegroundRelated(codexWindow, Handle);

            Rectangle rect;
            if (!Native.TryGetExtendedFrameBounds(codexWindow, out rect) || rect.Width < 300 || rect.Height < 240)
            {
                HideWidgetWindow();
                return;
            }

            int newDpi = Native.GetWindowDpi(codexWindow);
            if (newDpi <= 0) newDpi = 96;
            if (newDpi != dpi)
            {
                dpi = newDpi;
                int newWidth = (int)Math.Round(296 * dpi / 96.0);
                int newHeight = (int)Math.Round(124 * dpi / 96.0);
                MinimumSize = MaximumSize = new Size(newWidth, newHeight);
                Size = new Size(newWidth, newHeight);
                ApplyRoundedRegion();
            }

            Rectangle workArea = Screen.FromHandle(codexWindow).WorkingArea;
            int x = rect.Left - Width;
            int y = rect.Bottom - Height;
            if (x < workArea.Left)
            {
                int rightSide = rect.Right;
                if (rightSide + Width <= workArea.Right) x = rightSide;
                else
                {
                    HideWidgetWindow();
                    return;
                }
            }
            y = Math.Max(workArea.Top, Math.Min(y, workArea.Bottom - Height));
            Rectangle desired = new Rectangle(x, y, Width, Height);
            if (!shouldBeVisible)
            {
                CancelShowAnimation();
                if (desired != Bounds || rect != lastCodexRect)
                {
                    Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST, x, y, Width, Height,
                        Native.SWP_NOACTIVATE);
                    lastCodexRect = rect;
                }
                HideWidgetWindow();
                return;
            }
            if (slideAnimating)
            {
                slideTargetX = x;
                slideTargetY = y;
                lastCodexRect = rect;
                return;
            }
            if (!widgetIsShown)
            {
                lastCodexRect = rect;
                StartShowAnimation(x, y);
                return;
            }
            if (desired != Bounds || rect != lastCodexRect)
            {
                Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST, x, y, Width, Height,
                    Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                lastCodexRect = rect;
            }
            if (!Native.IsWindowVisible(Handle))
            {
                Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST, x, y, Width, Height,
                    Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
            }
        }

        private void ApplyRoundedRegion()
        {
            using (GraphicsPath path = AttachedRoundedRect(
                new RectangleF(0, 0, Width + 1, Height + 1),
                (float)Math.Round(26 * dpi / 96.0)))
            {
                Region = new Region(path);
            }
            Native.TrySetRoundedCorners(Handle);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyRoundedRegion();
        }

        private static GraphicsPath AttachedRoundedRect(RectangleF rect, float radius)
        {
            float d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddLine(rect.Left + radius, rect.Top, rect.Right, rect.Top);
            path.AddLine(rect.Right, rect.Top, rect.Right, rect.Bottom);
            path.AddLine(rect.Right, rect.Bottom, rect.Left + radius, rect.Bottom);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Color GetAccentColor(double remaining)
        {
            if (remaining <= 20) return Color.FromArgb(255, 255, 94, 107);
            if (remaining <= 45) return Color.FromArgb(255, 255, 184, 77);
            return Color.FromArgb(255, 79, 242, 128);
        }

        private static string FriendlyPlan(string plan)
        {
            if (String.IsNullOrEmpty(plan)) return "未知套餐";
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(plan.ToLowerInvariant());
        }

        private static string FriendlyWindow(int minutes)
        {
            if (minutes > 0 && minutes % 1440 == 0) return (minutes / 1440) + " 天";
            if (minutes > 0 && minutes % 60 == 0) return (minutes / 60) + " 小时";
            return minutes + " 分钟";
        }

        private static string ResetText(long unixSeconds)
        {
            DateTime reset = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).LocalDateTime;
            TimeSpan left = reset - DateTime.Now;
            if (left.TotalSeconds <= 0) return "额度窗口正在刷新";
            if (left.TotalDays >= 1) return ((int)left.TotalDays) + "天 " + left.Hours + "小时后重置";
            if (left.TotalHours >= 1) return ((int)left.TotalHours) + "小时 " + left.Minutes + "分钟后重置";
            return Math.Max(1, left.Minutes) + "分钟后重置";
        }

        private static string StatusText(QuotaSnapshot value)
        {
            if (!String.IsNullOrEmpty(value.ReachedType)) return "已触发限制 · " + value.ReachedType;
            TimeSpan age = DateTime.UtcNow - value.EventTimeUtc;
            if (age.TotalMinutes < 2) return "刚刚同步 · 周期自动重置";
            if (age.TotalHours < 1) return ((int)age.TotalMinutes) + "分钟前同步 · 周期自动重置";
            return value.EventTimeUtc.ToLocalTime().ToString("HH:mm") + " 同步 · 周期自动重置";
        }

        private static string Truncate(string value, int max)
        {
            if (value == null || value.Length <= max) return value;
            return value.Substring(0, max - 1) + "…";
        }

        private static string ExecutablePath
        {
            get { return Application.ExecutablePath; }
        }

        private static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", false))
                {
                    string value = key == null ? null : key.GetValue("CodexQuotaWidget") as string;
                    return !String.IsNullOrEmpty(value);
                }
            }
            catch { return false; }
        }

        private static void SetAutoStart(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
                {
                    if (enabled) key.SetValue("CodexQuotaWidget", "\\\"" + ExecutablePath + "\\\" --watch", RegistryValueKind.String);
                    else key.DeleteValue("CodexQuotaWidget", false);
                }
            }
            catch { }
        }
    }

    internal static class Native
    {
        internal const uint SWP_NOZORDER = 0x0004;
        internal const uint SWP_NOACTIVATE = 0x0010;
        internal const uint SWP_SHOWWINDOW = 0x0040;
        internal const int SW_HIDE = 0;
        internal const int SW_SHOWNOACTIVATE = 4;
        internal const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        internal const uint EVENT_SYSTEM_MOVESIZESTART = 0x000A;
        internal const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
        internal const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        internal const int OBJID_WINDOW = 0;
        internal const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        internal const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
        internal static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const int GWLP_HWNDPARENT = -8;
        private const int DWMWA_NCRENDERING_POLICY = 2;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

        internal delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        internal delegate void WinEventDelegate(IntPtr hook, uint eventType, IntPtr window,
            int objectId, int childId, uint eventThread, uint eventTime);

        [StructLayout(LayoutKind.Sequential)]
        internal struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        internal static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
        [DllImport("user32.dll")]
        internal static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        internal static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        internal static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        [DllImport("user32.dll")]
        internal static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")]
        internal static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")]
        internal static extern bool ShowWindow(IntPtr hWnd, int command);
        [DllImport("user32.dll")]
        internal static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module,
            WinEventDelegate callback, uint processId, uint threadId, uint flags);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int index, IntPtr newLong);
        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern IntPtr SetWindowLong32(IntPtr hWnd, int index, IntPtr newLong);
        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("gdi32.dll")]
        internal static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteObject(IntPtr obj);
        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out RECT value, int size);
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);
        [DllImport("winmm.dll")]
        private static extern uint timeBeginPeriod(uint period);
        [DllImport("winmm.dll")]
        private static extern uint timeEndPeriod(uint period);

        internal static void SetOwner(IntPtr child, IntPtr owner)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(child, GWLP_HWNDPARENT, owner);
            else SetWindowLong32(child, GWLP_HWNDPARENT, owner);
        }

        internal static IntPtr FindCodexMainWindow()
        {
            IntPtr best = IntPtr.Zero;
            long bestArea = 0;
            EnumWindows(delegate(IntPtr window, IntPtr ignored)
            {
                if (!IsWindowVisible(window) || IsIconic(window)) return true;
                uint pid;
                GetWindowThreadProcessId(window, out pid);
                try
                {
                    Process process = Process.GetProcessById((int)pid);
                    if (!String.Equals(process.ProcessName, "ChatGPT", StringComparison.OrdinalIgnoreCase)) return true;
                    RECT r;
                    if (!GetWindowRect(window, out r)) return true;
                    long area = Math.Max(0, r.Right - r.Left) * (long)Math.Max(0, r.Bottom - r.Top);
                    if (area > bestArea)
                    {
                        bestArea = area;
                        best = window;
                    }
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return best;
        }

        internal static bool IsForegroundRelated(IntPtr codex, IntPtr widget)
        {
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero) return false;
            if (foreground == widget) return true;
            uint foregroundPid;
            uint codexPid;
            uint widgetPid;
            GetWindowThreadProcessId(foreground, out foregroundPid);
            GetWindowThreadProcessId(codex, out codexPid);
            GetWindowThreadProcessId(widget, out widgetPid);
            return foregroundPid != 0 && (foregroundPid == codexPid || foregroundPid == widgetPid);
        }

        internal static bool TryGetExtendedFrameBounds(IntPtr window, out Rectangle rectangle)
        {
            RECT r;
            try
            {
                if (DwmGetWindowAttribute(window, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf(typeof(RECT))) != 0)
                {
                    if (!GetWindowRect(window, out r)) { rectangle = Rectangle.Empty; return false; }
                }
            }
            catch
            {
                if (!GetWindowRect(window, out r)) { rectangle = Rectangle.Empty; return false; }
            }
            rectangle = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            return true;
        }

        internal static int GetWindowDpi(IntPtr window)
        {
            try { return (int)GetDpiForWindow(window); }
            catch { return 96; }
        }

        internal static void TryEnablePerMonitorDpi()
        {
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch { }
        }

        internal static void TrySetRoundedCorners(IntPtr window)
        {
            try
            {
                int nonClientRenderingDisabled = 1;
                DwmSetWindowAttribute(window, DWMWA_NCRENDERING_POLICY, ref nonClientRenderingDisabled, sizeof(int));
                int preference = 1;
                DwmSetWindowAttribute(window, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
            }
            catch { }
        }

        internal static bool BeginHighResolutionTimer()
        {
            try { return timeBeginPeriod(1) == 0; }
            catch { return false; }
        }

        internal static void EndHighResolutionTimer()
        {
            try { timeEndPeriod(1); }
            catch { }
        }

    }
}

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RogueSquadronDirectLauncher
{
    // Small click-through overlay for IGT, aim-target state, and dump status.
    internal sealed class GameHudOverlay : Form
    {
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        private Process gameProcess;
        private IntPtr gameWindow;
        private bool gameMetricsVisible;
        private float gameTimeSeconds;
        private bool aimAssistVisible;
        private string aimAssistText;
        private string statusText;
        private DateTime statusExpiresUtc;
        public string IgtCorner = "Bottom Left";
        public Color IgtBackground = Color.FromArgb(220, 138, 51, 36);

        public GameHudOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Magenta;
            TransparencyKey = Color.Magenta;
            Size = new Size(1, 1);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            timer.Interval = 50;
            timer.Tick += TimerTick;
        }

        public void Attach(Process process)
        {
            if (IsDisposed || Disposing) return;
            gameProcess = process;
            gameWindow = IntPtr.Zero;
            gameMetricsVisible = false;
            aimAssistVisible = false;
            aimAssistText = null;
            statusText = null;
        }

        public void Detach()
        {
            if (IsDisposed || Disposing) return;
            gameMetricsVisible = false;
            aimAssistVisible = false;
            aimAssistText = null;
            statusText = null;
            timer.Stop();
            gameWindow = IntPtr.Zero;
            gameProcess = null;
            if (Visible) Hide();
        }

        public void SetGameMetrics(float seconds)
        {
            if (IsDisposed || Disposing) return;
            gameTimeSeconds = seconds;
            gameMetricsVisible = true;
            if (!timer.Enabled) timer.Start();
            Invalidate();
        }

        public void ClearGameMetrics()
        {
            if (IsDisposed || Disposing) return;
            gameMetricsVisible = false;
            if (!HasActiveStatus() && !aimAssistVisible)
            {
                timer.Stop();
                if (Visible) Hide();
            }
            Invalidate();
        }

        public void SetAimAssistStatus(string text)
        {
            if (IsDisposed || Disposing || String.IsNullOrEmpty(text)) return;
            if (aimAssistVisible && String.Equals(aimAssistText, text, StringComparison.Ordinal)) return;
            aimAssistText = text;
            aimAssistVisible = true;
            if (!timer.Enabled) timer.Start();
            Invalidate();
        }

        public void ClearAimAssistStatus()
        {
            if (IsDisposed || Disposing) return;
            aimAssistVisible = false;
            aimAssistText = null;
            if (!gameMetricsVisible && !HasActiveStatus())
            {
                timer.Stop();
                if (Visible) Hide();
            }
            Invalidate();
        }

        public void ShowStatus(string text, int visibleForMilliseconds)
        {
            if (IsDisposed || Disposing) return;
            if (String.IsNullOrEmpty(text)) return;
            statusText = text;
            statusExpiresUtc = visibleForMilliseconds > 0
                ? DateTime.UtcNow.AddMilliseconds(visibleForMilliseconds)
                : DateTime.MaxValue;
            if (!timer.Enabled) timer.Start();
            Invalidate();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ExStyle |= 0x00000020 | 0x00080000 | 0x00000080 | 0x08000000;
                return parameters;
            }
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0084) // WM_NCHITTEST: pass mouse input through to the game.
            {
                message.Result = new IntPtr(-1); // HTTRANSPARENT
                return;
            }
            base.WndProc(ref message);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.Magenta);
            e.Graphics.SmoothingMode = SmoothingMode.None;
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using (var hudBackground = new SolidBrush(IgtBackground))
            using (var statusBackground = new SolidBrush(Color.FromArgb(198, 8, 14, 20)))
            using (var aimBackground = new SolidBrush(Color.FromArgb(220, 54, 43, 31)))
            using (var textBrush = new SolidBrush(Color.FromArgb(255, 242, 238, 224)))
            using (var font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point))
            {
                if (HasActiveStatus())
                {
                    SizeF size = e.Graphics.MeasureString(statusText, font);
                    RectangleF plate = new RectangleF(8F, 8F, size.Width + 16F, 26F);
                    e.Graphics.FillRectangle(statusBackground, plate);
                    e.Graphics.DrawString(statusText, font, textBrush, 16F, 12F);
                }

                float bottomEdge = Height - 8F;
                if (gameMetricsVisible)
                {
                    string text = "IGT: " + FormatGameTime(gameTimeSeconds);
                    SizeF size = e.Graphics.MeasureString(text, font);
                    const float horizontalPadding = 7.2F;
                    const float verticalPadding = 3.6F;
                    float width = size.Width + horizontalPadding * 2F;
                    float height = size.Height + verticalPadding * 2F;
                    float x = IgtCorner.EndsWith("Right", StringComparison.Ordinal) ? Width - width - 8F : 8F;
                    float y = IgtCorner.StartsWith("Top", StringComparison.Ordinal) ? 8F : bottomEdge - height;
                    var plate = new RectangleF(x, y, width, height);
                    e.Graphics.FillRectangle(hudBackground, plate);
                    e.Graphics.DrawString(text, font, textBrush, plate.Left + horizontalPadding, plate.Top + verticalPadding);
                    bottomEdge = plate.Top - 5F;
                }

                if (aimAssistVisible)
                {
                    SizeF size = e.Graphics.MeasureString(aimAssistText, font);
                    const float horizontalPadding = 7.2F;
                    const float verticalPadding = 3.6F;
                    float width = size.Width + horizontalPadding * 2F;
                    float height = size.Height + verticalPadding * 2F;
                    var plate = new RectangleF(8F, bottomEdge - height, width, height);
                    e.Graphics.FillRectangle(aimBackground, plate);
                    e.Graphics.DrawString(aimAssistText, font, textBrush, plate.Left + horizontalPadding, plate.Top + verticalPadding);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }

        private void TimerTick(object sender, EventArgs e)
        {
            try
            {
                bool showStatus = HasActiveStatus();
                if ((!gameMetricsVisible && !aimAssistVisible && !showStatus) || gameProcess == null || gameProcess.HasExited)
                {
                    if (Visible) Hide();
                    if (!gameMetricsVisible && !aimAssistVisible && !showStatus) timer.Stop();
                    return;
                }

                IntPtr window = FindGameWindow();
                if (window == IntPtr.Zero || IsIconic(window))
                {
                    if (Visible) Hide();
                    return;
                }
                gameWindow = window;

                uint foregroundProcess;
                GetWindowThreadProcessId(GetForegroundWindow(), out foregroundProcess);
                if (foregroundProcess != (uint)gameProcess.Id)
                {
                    if (Visible) Hide();
                    return;
                }

                NativeRect client;
                NativePoint origin = new NativePoint();
                if (!GetClientRect(gameWindow, out client) || !ClientToScreen(gameWindow, ref origin)) return;
                int width = client.Right - client.Left;
                int height = client.Bottom - client.Top;
                if (width < 64 || height < 64) return;

                SetBounds(origin.X, origin.Y, width, height);
                if (!Visible) Show();
                Invalidate();
            }
            catch
            {
                if (Visible) Hide();
            }
        }

        private bool HasActiveStatus()
        {
            if (String.IsNullOrEmpty(statusText)) return false;
            if (statusExpiresUtc != DateTime.MaxValue && DateTime.UtcNow >= statusExpiresUtc)
            {
                statusText = null;
                Invalidate();
                return false;
            }
            return true;
        }

        private IntPtr FindGameWindow()
        {
            if (gameWindow != IntPtr.Zero && IsWindow(gameWindow)) return gameWindow;
            try
            {
                gameProcess.Refresh();
                if (gameProcess.MainWindowHandle != IntPtr.Zero) return gameProcess.MainWindowHandle;
            }
            catch { return IntPtr.Zero; }

            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr window, IntPtr state)
            {
                if (!IsWindowVisible(window)) return true;
                uint processId;
                GetWindowThreadProcessId(window, out processId);
                if (processId == (uint)gameProcess.Id)
                {
                    found = window;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private static string FormatGameTime(float seconds)
        {
            bool negative = seconds < 0F;
            long totalMilliseconds = (long)Math.Round(Math.Abs((double)seconds) * 1000.0, MidpointRounding.AwayFromZero);
            long minutes = totalMilliseconds / 60000;
            int wholeSeconds = (int)((totalMilliseconds / 1000) % 60);
            int milliseconds = (int)(totalMilliseconds % 1000);
            return (negative ? "-" : String.Empty) + minutes.ToString("00") + ":" +
                wholeSeconds.ToString("00") + "." + milliseconds.ToString("000");
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint { public int X, Y; }

        private delegate bool EnumWindowsCallback(IntPtr window, IntPtr state);

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr state);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out NativeRect rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref NativePoint point);
    }
}

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace RogueLauncher
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm());
        }
    }

    internal sealed class LauncherForm : Form
    {
        private const uint ReadWriteAccess = 0x0038;
        private const int WmNcLButtonDown = 0x00A1;
        private const int HtCaption = 2;

        private readonly System.Windows.Forms.Timer scanTimer = new System.Windows.Forms.Timer();
        private readonly System.Windows.Forms.Timer igtTimer = new System.Windows.Forms.Timer();
        private readonly GameHudOverlay hud = new GameHudOverlay();
        private readonly Label processStatus = new Label();
        private readonly Label statusIndicator = new Label();
        private readonly Button resetButton = new Button();
        private readonly Button hotkeyButton = new Button();
        private readonly ComboBox corner = new ComboBox();
        private readonly ComboBox color = new ComboBox();
        private readonly string settingsPath = Path.Combine(Application.StartupPath, "display.ini");
        private Process game;
        private IntPtr memory;
        private readonly byte[] timerBytes = new byte[4];
        private DateTime nextScan;
        private uint resetKey;
        private uint resetModifiers;
        private bool capturingHotkey;
        private bool resetKeyWasDown;
        private bool loadingSettings;
        private bool igtReadSuccessfully;

        internal LauncherForm()
        {
            Text = "RogueLauncher";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(480, 340);
            BackColor = Color.FromArgb(8, 12, 21);
            ForeColor = Color.FromArgb(230, 222, 197);
            Font = new Font("Segoe UI", 9F);
            KeyPreview = true;
            DoubleBuffered = true;
            var defaultBinding = DefaultResetBinding();
            resetKey = defaultBinding.Key;
            resetModifiers = defaultBinding.Modifiers;

            BuildInterface();
            LoadDisplaySettings();
            UpdateHotkeyButton();

            scanTimer.Interval = 50;
            scanTimer.Tick += ScanForGame;
            scanTimer.Start();
            igtTimer.Interval = 10;
            igtTimer.Tick += PollIgt;
            KeyDown += CaptureHotkey;
            FormClosed += delegate
            {
                scanTimer.Dispose();
                igtTimer.Dispose();
                CloseGameHandle();
                hud.Dispose();
            };
        }

        private void BuildInterface()
        {
            var header = new Panel
            {
                Location = Point.Empty,
                Size = new Size(ClientSize.Width, 46),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.FromArgb(14, 21, 34)
            };
            Controls.Add(header);
            header.Controls.Add(new Panel
            {
                Location = Point.Empty,
                Size = new Size(ClientSize.Width, 3),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.FromArgb(222, 177, 82)
            });
            header.Controls.Add(new Label
            {
                Text = "ROGUE LAUNCHER",
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                ForeColor = Color.FromArgb(229, 194, 119),
                AutoSize = true,
                Location = new Point(16, 15)
            });

            var close = new Button
            {
                Text = "×",
                Location = new Point(ClientSize.Width - 39, 8),
                Size = new Size(28, 28),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(17, 27, 39),
                ForeColor = Color.Gainsboro,
                Font = new Font("Segoe UI", 12F),
                TabStop = false
            };
            close.FlatAppearance.BorderSize = 0;
            close.FlatAppearance.MouseOverBackColor = Color.FromArgb(130, 59, 49);
            close.Click += delegate { Close(); };
            header.Controls.Add(close);
            MakeDraggable(header);

            var processCard = new Panel
            {
                Location = new Point(16, 58),
                Size = new Size(448, 56),
                BackColor = Color.FromArgb(18, 29, 42)
            };
            Controls.Add(processCard);
            processCard.Controls.Add(new Panel
            {
                Location = Point.Empty,
                Size = new Size(3, processCard.Height),
                BackColor = Color.FromArgb(83, 137, 151)
            });
            processCard.Controls.Add(new Label
            {
                Text = "PROCESS MONITOR",
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                ForeColor = Color.FromArgb(138, 165, 176),
                AutoSize = true,
                Location = new Point(14, 7)
            });
            statusIndicator.Text = "●";
            statusIndicator.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            statusIndicator.ForeColor = Color.FromArgb(222, 177, 82);
            statusIndicator.AutoSize = true;
            statusIndicator.Location = new Point(13, 27);
            processCard.Controls.Add(statusIndicator);
            processStatus.Text = "Listening for Rogue Squadron...";
            processStatus.Location = new Point(32, 29);
            processStatus.Size = new Size(400, 20);
            processStatus.ForeColor = Color.FromArgb(216, 223, 225);
            processStatus.AutoEllipsis = true;
            processCard.Controls.Add(processStatus);

            Controls.Add(new Label
            {
                Text = "Displays in-game time and can reset the current level.",
                Location = new Point(16, 123),
                Size = new Size(448, 22),
                ForeColor = Color.FromArgb(166, 184, 191)
            });

            AddSectionLabel("LEVEL RESET", new Point(16, 155));
            StyleActionButton(resetButton, "RESET LEVEL", new Point(16, 179), new Size(142, 36));
            resetButton.Enabled = false;
            resetButton.Click += ResetLevel;
            Controls.Add(resetButton);

            AddSectionLabel("HOTKEY", new Point(174, 155));
            StyleOptionButton(hotkeyButton, new Point(174, 179), new Size(192, 36));
            hotkeyButton.Click += BeginHotkeyCapture;
            Controls.Add(hotkeyButton);

            var hotkeyHint = new Label
            {
                Text = "Press a key combination to change it. Escape cancels.",
                Location = new Point(174, 218),
                Size = new Size(286, 19),
                Font = new Font("Segoe UI", 8F),
                ForeColor = Color.FromArgb(129, 151, 162)
            };
            Controls.Add(hotkeyHint);

            Controls.Add(new Panel
            {
                Location = new Point(16, 246),
                Size = new Size(448, 1),
                BackColor = Color.FromArgb(46, 65, 78)
            });
            AddSectionLabel("IGT OVERLAY", new Point(16, 258));

            var cornerLabel = new Label
            {
                Text = "POSITION",
                AutoSize = true,
                Location = new Point(16, 286),
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                ForeColor = Color.FromArgb(138, 165, 176)
            };
            Controls.Add(cornerLabel);
            corner.DropDownStyle = ComboBoxStyle.DropDownList;
            corner.Items.AddRange(new object[] { "Bottom Left", "Bottom Right", "Top Left", "Top Right" });
            corner.Location = new Point(89, 281);
            corner.Width = 138;
            corner.SelectedIndexChanged += delegate
            {
                if (corner.SelectedItem == null) return;
                hud.Corner = corner.SelectedItem.ToString();
                SaveDisplaySettings();
            };
            Controls.Add(corner);

            var colorLabel = new Label
            {
                Text = "BACKGROUND",
                AutoSize = true,
                Location = new Point(245, 286),
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                ForeColor = Color.FromArgb(138, 165, 176)
            };
            Controls.Add(colorLabel);
            color.DropDownStyle = ComboBoxStyle.DropDownList;
            color.Items.AddRange(new object[] { "Burnt Umber", "Navy", "Black", "Rebel Gold" });
            color.Location = new Point(334, 281);
            color.Width = 130;
            color.SelectedIndexChanged += delegate
            {
                hud.Background = ColorFor(color.SelectedIndex);
                SaveDisplaySettings();
            };
            Controls.Add(color);

            Paint += PaintFrame;
        }

        private void AddSectionLabel(string text, Point location)
        {
            Controls.Add(new Label
            {
                Text = text,
                AutoSize = true,
                Location = location,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                ForeColor = Color.FromArgb(138, 165, 176)
            });
        }

        private void StyleActionButton(Button button, string text, Point location, Size size)
        {
            button.Text = text;
            button.Location = location;
            button.Size = size;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderColor = Color.FromArgb(223, 183, 107);
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(210, 170, 99);
            button.BackColor = Color.FromArgb(190, 151, 83);
            button.ForeColor = Color.FromArgb(13, 20, 28);
            button.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            button.TabStop = false;
        }

        private void StyleOptionButton(Button button, Point location, Size size)
        {
            button.Location = location;
            button.Size = size;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderColor = Color.FromArgb(94, 120, 132);
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(39, 57, 70);
            button.BackColor = Color.FromArgb(25, 39, 53);
            button.ForeColor = Color.FromArgb(229, 194, 119);
            button.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            button.TabStop = false;
        }

        private void MakeDraggable(Control control)
        {
            if (control is Button) return;
            control.MouseDown += DragWindow;
            foreach (Control child in control.Controls) MakeDraggable(child);
        }

        private void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle, WmNcLButtonDown, new IntPtr(HtCaption), IntPtr.Zero);
        }

        private void PaintFrame(object sender, PaintEventArgs e)
        {
            using (var border = new Pen(Color.FromArgb(91, 116, 128)))
                e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        private static Color ColorFor(int index)
        {
            if (index == 1) return Color.FromArgb(220, 18, 35, 58);
            if (index == 2) return Color.FromArgb(220, 0, 0, 0);
            if (index == 3) return Color.FromArgb(220, 160, 126, 45);
            return Color.FromArgb(220, 138, 51, 36);
        }

        private void LoadDisplaySettings()
        {
            loadingSettings = true;
            string savedCorner = "Bottom Left";
            int savedColor = 0;
            try
            {
                foreach (string line in File.ReadAllLines(settingsPath))
                {
                    int separator = line.IndexOf('=');
                    if (separator <= 0) continue;
                    string name = line.Substring(0, separator).Trim();
                    string value = line.Substring(separator + 1).Trim();
                    int number;
                    if (name.Equals("Corner", StringComparison.OrdinalIgnoreCase)) savedCorner = value;
                    else if (name.Equals("Color", StringComparison.OrdinalIgnoreCase) && Int32.TryParse(value, out number)) savedColor = number;
                    else if (name.Equals("ResetKey", StringComparison.OrdinalIgnoreCase)) UInt32.TryParse(value, out resetKey);
                    else if (name.Equals("ResetModifiers", StringComparison.OrdinalIgnoreCase)) UInt32.TryParse(value, out resetModifiers);
                }
            }
            catch { }

            if (resetKey == 0 || resetKey > 255 || resetModifiers > 7)
            {
                var binding = DefaultResetBinding();
                resetKey = binding.Key;
                resetModifiers = binding.Modifiers;
            }
            corner.SelectedItem = corner.Items.Contains(savedCorner) ? savedCorner : "Bottom Left";
            color.SelectedIndex = Math.Max(0, Math.Min(3, savedColor));
            hud.Corner = corner.SelectedItem.ToString();
            hud.Background = ColorFor(color.SelectedIndex);
            loadingSettings = false;
        }

        private void SaveDisplaySettings()
        {
            if (loadingSettings) return;
            try
            {
                File.WriteAllLines(settingsPath, new[]
                {
                    "Corner=" + hud.Corner,
                    "Color=" + color.SelectedIndex,
                    "ResetKey=" + resetKey,
                    "ResetModifiers=" + resetModifiers
                });
            }
            catch { }
        }

        private void BeginHotkeyCapture(object sender, EventArgs e)
        {
            capturingHotkey = true;
            hotkeyButton.Text = "PRESS A KEY  ·  ESC CANCELS";
            processStatus.Text = "Press the new level reset key combination.";
            statusIndicator.ForeColor = Color.FromArgb(229, 194, 119);
            Focus();
        }

        private void CaptureHotkey(object sender, KeyEventArgs e)
        {
            if (!capturingHotkey) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.Escape)
            {
                capturingHotkey = false;
                UpdateHotkeyButton();
                SetProcessStatus(game == null ? "Listening for Rogue Squadron..." : "Rogue Squadron detected and attached.", game != null);
                return;
            }
            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.Menu || e.KeyCode == Keys.ShiftKey ||
                e.KeyCode == Keys.LWin || e.KeyCode == Keys.RWin) return;

            resetKey = (uint)e.KeyCode;
            resetModifiers = ModifiersFromKeyEvent(e);
            capturingHotkey = false;
            resetKeyWasDown = false;
            UpdateHotkeyButton();
            SaveDisplaySettings();
            SetProcessStatus("Level reset hotkey saved. It works while the game is focused.", game != null);
        }

        private void UpdateHotkeyButton()
        {
            hotkeyButton.Text = capturingHotkey ? "PRESS A KEY  ·  ESC CANCELS" : FormatBinding(resetKey, resetModifiers);
        }

        private void ScanForGame(object sender, EventArgs e)
        {
            PollResetHotkey();
            if (game != null)
            {
                try { if (!game.HasExited) return; }
                catch { }
                DetachGame();
            }
            if (DateTime.UtcNow < nextScan) return;
            nextScan = DateTime.UtcNow.AddMilliseconds(500);

            string attachFailure = null;
            foreach (Process candidate in Process.GetProcessesByName("Rogue Squadron"))
            {
                try
                {
                    candidate.Refresh();
                    if (candidate.HasExited) { candidate.Dispose(); continue; }
                    // The process-name match is sufficient; avoid a MainModule query here.
                    game = candidate;
                    game.EnableRaisingEvents = true;
                    game.Exited += GameExited;
                    memory = OpenProcess(ReadWriteAccess, false, game.Id);
                    hud.Attach(game);
                    igtReadSuccessfully = false;
                    resetButton.Enabled = memory != IntPtr.Zero;
                    igtTimer.Start();
                    SetProcessStatus(memory == IntPtr.Zero
                        ? "Rogue Squadron detected; process memory access is unavailable."
                        : "Rogue Squadron detected and attached.", memory != IntPtr.Zero);
                    return;
                }
                catch (Exception ex)
                {
                    if (game == candidate) { game = null; CloseGameHandle(); hud.Detach(); resetButton.Enabled = false; }
                    candidate.Dispose();
                    attachFailure = "Rogue Squadron was found, but attachment failed: " + ex.Message;
                }
            }
            SetProcessStatus(attachFailure ?? "Listening for Rogue Squadron...", false);
        }

        private void PollResetHotkey()
        {
            if (capturingHotkey || game == null || memory == IntPtr.Zero)
            {
                resetKeyWasDown = false;
                return;
            }
            bool down = IsHotkeyDown(resetKey, resetModifiers) && IsGameForeground();
            if (down && !resetKeyWasDown) ResetLevel(this, EventArgs.Empty);
            resetKeyWasDown = down;
        }

        private void DetachGame()
        {
            igtTimer.Stop();
            CloseGameHandle();
            hud.Detach();
            igtReadSuccessfully = false;
            if (game != null) { game.Dispose(); game = null; }
            resetButton.Enabled = false;
            resetKeyWasDown = false;
            SetProcessStatus("Waiting for Rogue Squadron...", false);
        }

        private void GameExited(object sender, EventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke((MethodInvoker)delegate { DetachGame(); }); }
            catch { }
        }

        private void PollIgt(object sender, EventArgs e)
        {
            if (game == null || memory == IntPtr.Zero) return;
            UIntPtr bytesRead;
            if (!ReadProcessMemory(memory, new IntPtr(0x00704CDC), timerBytes, new UIntPtr(4), out bytesRead) || bytesRead.ToUInt64() != 4)
            {
                if (!igtReadSuccessfully) SetProcessStatus("Game attached; waiting for IGT timer data.", true);
                return;
            }
            float seconds = BitConverter.ToSingle(timerBytes, 0);
            if (Single.IsNaN(seconds) || Single.IsInfinity(seconds) || Math.Abs((double)seconds) > 86400)
            {
                if (!igtReadSuccessfully) SetProcessStatus("Game attached; waiting for a valid IGT value.", true);
                return;
            }
            if (!igtReadSuccessfully)
            {
                igtReadSuccessfully = true;
                SetProcessStatus("Rogue Squadron attached · IGT data live.", true);
            }
            hud.SetTime(seconds);
        }

        private void ResetLevel(object sender, EventArgs e)
        {
            try
            {
                if (game == null || game.HasExited || memory == IntPtr.Zero) return;
                game.Refresh();
                ProcessModule module = game.MainModule;
                if (module == null || module.BaseAddress.ToInt64() != 0x400000 || module.ModuleMemorySize < 0x305000 ||
                    FileVersionInfo.GetVersionInfo(module.FileName).FileVersion != "1.01.00")
                {
                    SetProcessStatus("Reset supports the 32-bit 1.01.00 game build.", true);
                    return;
                }

                Write(memory, module.BaseAddress, 0x304940, new byte[] { 3 });
                Write(memory, module.BaseAddress, 0x304944, new byte[] { 2 });
                Write(memory, module.BaseAddress, 0x304D28, BitConverter.GetBytes(6));
                SetProcessStatus("Level reset requested; restoring three lives.", true);
                Process target = game;
                System.Threading.Tasks.Task.Run(async delegate
                {
                    for (int i = 0; i < 40; i++)
                    {
                        await System.Threading.Tasks.Task.Delay(250);
                        try
                        {
                            if (target.HasExited) return;
                            target.Refresh();
                            ProcessModule currentModule = target.MainModule;
                            if (FileVersionInfo.GetVersionInfo(currentModule.FileName).FileVersion != "1.01.00") return;
                            IntPtr handle = OpenProcess(ReadWriteAccess, false, target.Id);
                            if (handle == IntPtr.Zero) continue;
                            try { Write(handle, currentModule.BaseAddress, 0x304940, new byte[] { 3 }); }
                            finally { CloseHandle(handle); }
                        }
                        catch { return; }
                    }
                });
            }
            catch (Exception ex) { SetProcessStatus("Reset failed: " + ex.Message, game != null); }
        }

        private void SetProcessStatus(string message, bool attached)
        {
            processStatus.Text = message;
            statusIndicator.ForeColor = attached ? Color.FromArgb(112, 184, 130) : Color.FromArgb(222, 177, 82);
        }

        private bool IsGameForeground()
        {
            if (game == null) return false;
            uint foregroundProcess;
            GetWindowThreadProcessId(GetForegroundWindow(), out foregroundProcess);
            return foregroundProcess == (uint)game.Id;
        }

        private static bool IsHotkeyDown(uint key, uint modifiers)
        {
            if ((GetAsyncKeyState((int)key) & 0x8000) == 0) return false;
            bool alt = (GetAsyncKeyState(0x12) & 0x8000) != 0;
            bool control = (GetAsyncKeyState(0x11) & 0x8000) != 0;
            bool shift = (GetAsyncKeyState(0x10) & 0x8000) != 0;
            return alt == ((modifiers & 1) != 0) && control == ((modifiers & 2) != 0) && shift == ((modifiers & 4) != 0);
        }

        private static uint ModifiersFromKeyEvent(KeyEventArgs e)
        {
            uint result = 0;
            if ((e.Modifiers & Keys.Alt) != 0) result |= 1;
            if ((e.Modifiers & Keys.Control) != 0) result |= 2;
            if ((e.Modifiers & Keys.Shift) != 0) result |= 4;
            return result;
        }

        private static HotkeyBinding DefaultResetBinding()
        {
            short mapping = VkKeyScan('§');
            if (mapping == -1) return new HotkeyBinding { Key = 0x33, Modifiers = 4 };
            byte layoutModifiers = (byte)((mapping >> 8) & 0xFF);
            uint modifiers = 0;
            if ((layoutModifiers & 1) != 0) modifiers |= 4;
            if ((layoutModifiers & 2) != 0) modifiers |= 2;
            if ((layoutModifiers & 4) != 0) modifiers |= 1;
            return new HotkeyBinding { Key = (uint)(mapping & 0xFF), Modifiers = modifiers };
        }

        private static string FormatBinding(uint key, uint modifiers)
        {
            if (key == 0x33 && modifiers == 4) return "§  (Shift+3)";
            var text = new StringBuilder();
            if ((modifiers & 2) != 0) text.Append("Ctrl+");
            if ((modifiers & 1) != 0) text.Append("Alt+");
            if ((modifiers & 4) != 0) text.Append("Shift+");
            string keyName;
            if (key >= 0x30 && key <= 0x39) keyName = ((char)key).ToString();
            else if (key >= 0x41 && key <= 0x5A) keyName = ((char)key).ToString();
            else if (key >= 0x70 && key <= 0x87) keyName = "F" + (key - 0x6F);
            else if (key == 0x20) keyName = "Space";
            else keyName = ((Keys)key).ToString();
            return text.Append(keyName).ToString();
        }

        private static void Write(IntPtr handle, IntPtr imageBase, int offset, byte[] bytes)
        {
            UIntPtr written;
            if (!WriteProcessMemory(handle, IntPtr.Add(imageBase, offset), bytes, new UIntPtr((uint)bytes.Length), out written) ||
                written.ToUInt64() != (ulong)bytes.Length)
                throw new IOException("Could not write level reset data.");
        }

        private void CloseGameHandle()
        {
            if (memory != IntPtr.Zero) { CloseHandle(memory); memory = IntPtr.Zero; }
        }

        private struct HotkeyBinding
        {
            public uint Key;
            public uint Modifiers;
        }

        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern short VkKeyScan(char character);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int processId);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr bytesRead);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool WriteProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr written);
    }
}

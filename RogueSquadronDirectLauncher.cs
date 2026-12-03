using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RogueSquadronDirectLauncher
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new DirectLauncherForm());
        }
    }

    internal sealed class DirectLauncherForm : Form
    {
        private const int ProcessVmRead = 0x0010;
        private const int ProcessVmWrite = 0x0020;
        private const int ProcessVmOperation = 0x0008;
        // Player slot 0's target handle: 0x707AE0 + 0x208, relative to 0x400000.
        private const int PlayerAimTargetStateRva = 0x00307CE8;
        private const int WmNcLButtonDown = 0x00A1;
        private const int HtCaption = 2;

        private readonly Button launchButton = new Button();
        private readonly Button restartHotkeyButton = new Button();
        private readonly ComboBox cornerChoice = new ComboBox();
        private readonly ComboBox colorChoice = new ComboBox();
        private readonly Button dumpHotkeyButton = new Button();
        private readonly Button aimTargetHotkeyButton = new Button();
        private readonly Label executableLabel = new Label();
        private readonly Label statusLabel = new Label();
        private readonly System.Windows.Forms.Timer keyTimer = new System.Windows.Forms.Timer();
        private readonly System.Windows.Forms.Timer dumpProgressTimer = new System.Windows.Forms.Timer();
        private readonly GameHudOverlay hud = new GameHudOverlay();
        private readonly byte[] gameTimeBuffer = new byte[4];
        private readonly byte[] aimTargetBuffer = new byte[2];
        private readonly string gameDirectory;
        private readonly string gameExecutable;
        private readonly string dumpDirectory;
        private readonly string hotkeySettingsPath;

        private Process runningGame;
        private IntPtr gameTimeReadHandle;
        private IntPtr gameImageBase;
        private bool gameTimeHasStarted;
        private bool aimTargetBuildChecked;
        private bool aimTargetBuildSupported;
        private HotkeyBinding restartBinding;
        private HotkeyBinding dumpBinding;
        private HotkeyBinding aimTargetBinding;
        private string hotkeyCaptureAction;
        private bool restartHotkeyWasDown;
        private bool aimTargetOverlayEnabled;
        private bool dumpInProgress;
        private DateTime nextProcessScanUtc;
        private string activeDumpPath;
        private string lastDumpStatus;

        public DirectLauncherForm()
        {
            Text = "RogueLauncher";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(620, 480);
            Size = new Size(660, 480);
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleMode = AutoScaleMode.Font;
            KeyPreview = true;
            BackColor = Color.FromArgb(8, 12, 21);
            ForeColor = Color.FromArgb(230, 222, 197);

            gameDirectory = Application.StartupPath;
            gameExecutable = Path.Combine(gameDirectory, "Rogue Squadron.EXE");
            string portableDirectory = Application.StartupPath;
            hotkeySettingsPath = Path.Combine(portableDirectory, "hotkeys.ini");
            dumpDirectory = Path.Combine(portableDirectory, "Dumps");

            restartBinding = CreateDefaultRestartBinding();
            dumpBinding = new HotkeyBinding { Key = 0x79, Modifiers = 0 };
            aimTargetBinding = CreateDefaultAimTargetBinding();
            LoadHotkeySettings();

            BuildInterface();
            RefreshExecutableStatus();
            keyTimer.Interval = 10;
            keyTimer.Tick += PollKeysAndGameTime;
            dumpProgressTimer.Interval = 650;
            dumpProgressTimer.Tick += UpdateDumpProgress;
        }

        private void BuildInterface()
        {
            var header = new Panel
            {
                Location = Point.Empty,
                Size = new Size(ClientSize.Width, 70),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.FromArgb(14, 21, 34)
            };
            Controls.Add(header);

            var goldRule = new Panel { Location = new Point(0, 0), Size = new Size(ClientSize.Width, 3), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.FromArgb(222, 177, 82) };
            header.Controls.Add(goldRule);
            var title = new Label
            {
                Text = "ROGUE SQUADRON",
                Font = new Font("Segoe UI Semibold", 17F, FontStyle.Bold),
                ForeColor = Color.FromArgb(229, 194, 119),
                AutoSize = true,
                Location = new Point(23, 12)
            };
            header.Controls.Add(title);
            var subtitle = new Label
            {
                Text = "DIRECT FLIGHT SYSTEMS",
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                ForeColor = Color.FromArgb(114, 151, 162),
                AutoSize = true,
                Location = new Point(25, 43)
            };
            header.Controls.Add(subtitle);

            var minimizeButton = MakeWindowButton("–");
            minimizeButton.Location = new Point(ClientSize.Width - 76, 15);
            minimizeButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            minimizeButton.Click += delegate { WindowState = FormWindowState.Minimized; };
            header.Controls.Add(minimizeButton);
            var closeButton = MakeWindowButton("×");
            closeButton.Location = new Point(ClientSize.Width - 42, 15);
            closeButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            closeButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(130, 59, 49);
            closeButton.Click += delegate { Close(); };
            header.Controls.Add(closeButton);

            var filePanel = new Panel
            {
                Location = new Point(22, 84),
                Size = new Size(ClientSize.Width - 44, 60),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.FromArgb(18, 29, 42)
            };
            Controls.Add(filePanel);
            filePanel.Controls.Add(new Panel { Location = new Point(0, 0), Size = new Size(3, filePanel.Height), BackColor = Color.FromArgb(83, 137, 151) });
            var fileCaption = new Label
            {
                Text = "PROCESS MONITOR",
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                ForeColor = Color.FromArgb(138, 165, 176),
                AutoSize = true,
                Location = new Point(15, 7)
            };
            filePanel.Controls.Add(fileCaption);

            executableLabel.Location = new Point(15, 29);
            executableLabel.Size = new Size(filePanel.Width - 30, 24);
            executableLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            executableLabel.ForeColor = Color.FromArgb(216, 223, 225);
            executableLabel.AutoEllipsis = true;
            filePanel.Controls.Add(executableLabel);

            launchButton.Text = "AUTO-ATTACH ENABLED";
            launchButton.Location = new Point(22, 164);
            launchButton.Size = new Size(288, 50);
            launchButton.FlatStyle = FlatStyle.Flat;
            launchButton.FlatAppearance.BorderColor = Color.FromArgb(223, 183, 107);
            launchButton.FlatAppearance.BorderSize = 1;
            launchButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(210, 170, 99);
            launchButton.BackColor = Color.FromArgb(190, 151, 83);
            launchButton.ForeColor = Color.FromArgb(13, 20, 28);
            launchButton.Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold);
            launchButton.Enabled = false;
            Controls.Add(launchButton);

            statusLabel.Location = new Point(330, 165);
            statusLabel.Size = new Size(ClientSize.Width - 352, 48);
            statusLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            statusLabel.ForeColor = Color.FromArgb(166, 184, 191);
            statusLabel.Text = "Ready";
            Controls.Add(statusLabel);

            var controlsCaption = new Label
            {
                Text = "CONFIGURABLE HOTKEYS",
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                ForeColor = Color.FromArgb(138, 165, 176),
                AutoSize = true,
                Location = new Point(22, 238)
            };
            Controls.Add(controlsCaption);
            restartHotkeyButton.Click += delegate { BeginHotkeyCapture("restart"); };
            Controls.Add(MakeHotkeyRow("LEVEL RESTART", restartHotkeyButton, new Point(22, 257)));
            UpdateHotkeyButtons();

            var hint = new Label
            {
                Text = "Select a key box, then press a key or modifier + key. Escape cancels.",
                Font = new Font("Segoe UI", 8F, FontStyle.Regular),
                ForeColor = Color.FromArgb(129, 151, 162),
                AutoSize = true,
                Location = new Point(22, 310)
            };
            Controls.Add(hint);

            var cornerLabel = new Label { Text = "IGT CORNER", AutoSize = true, Location = new Point(22, 355), ForeColor = Color.FromArgb(138,165,176) };
            Controls.Add(cornerLabel);
            cornerChoice.DropDownStyle = ComboBoxStyle.DropDownList;
            cornerChoice.Items.AddRange(new object[] { "Bottom Left", "Bottom Right", "Top Left", "Top Right" });
            cornerChoice.Location = new Point(130, 350); cornerChoice.Width = 150;
            cornerChoice.SelectedItem = hud.IgtCorner;
            cornerChoice.SelectedIndexChanged += delegate { hud.IgtCorner = cornerChoice.SelectedItem.ToString(); SaveDisplaySettings(); };
            Controls.Add(cornerChoice);
            var colorLabel = new Label { Text = "IGT BACKGROUND", AutoSize = true, Location = new Point(310, 355), ForeColor = Color.FromArgb(138,165,176) };
            Controls.Add(colorLabel);
            colorChoice.DropDownStyle = ComboBoxStyle.DropDownList;
            colorChoice.Items.AddRange(new object[] { "Burnt Umber", "Navy", "Black", "Rebel Gold" });
            colorChoice.Location = new Point(425, 350); colorChoice.Width = 190;
            colorChoice.SelectedIndex = 0;
            colorChoice.SelectedIndexChanged += delegate { hud.IgtBackground = Color.FromArgb(220, colorChoice.SelectedIndex == 1 ? 18 : colorChoice.SelectedIndex == 2 ? 0 : colorChoice.SelectedIndex == 3 ? 160 : 138, colorChoice.SelectedIndex == 1 ? 35 : colorChoice.SelectedIndex == 2 ? 0 : colorChoice.SelectedIndex == 3 ? 126 : 51, colorChoice.SelectedIndex == 1 ? 58 : colorChoice.SelectedIndex == 2 ? 0 : colorChoice.SelectedIndex == 3 ? 45 : 36); SaveDisplaySettings(); };
            Controls.Add(colorChoice);


            // Only the title bar moves the borderless window; controls and dropdowns remain interactive.
            MakeDraggable(header);
            Paint += PaintFrame;
        }

        private Panel MakeHotkeyRow(string caption, Button bindingButton, Point location)
        {
            var row = new Panel
            {
                Location = location,
                Size = new Size(ClientSize.Width - 44, 42),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.FromArgb(18, 29, 42)
            };
            row.Controls.Add(new Panel { Location = new Point(0, 0), Size = new Size(3, row.Height), BackColor = Color.FromArgb(83, 137, 151) });
            row.Controls.Add(new Label
            {
                Text = caption,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                ForeColor = Color.FromArgb(187, 200, 202),
                AutoSize = true,
                Location = new Point(14, 14)
            });
            bindingButton.Location = new Point(row.Width - 182, 6);
            bindingButton.Size = new Size(170, 30);
            bindingButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bindingButton.FlatStyle = FlatStyle.Flat;
            bindingButton.FlatAppearance.BorderColor = Color.FromArgb(94, 120, 132);
            bindingButton.FlatAppearance.BorderSize = 1;
            bindingButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(39, 57, 70);
            bindingButton.BackColor = Color.FromArgb(25, 39, 53);
            bindingButton.ForeColor = Color.FromArgb(229, 194, 119);
            bindingButton.Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold);
            bindingButton.TabStop = false;
            row.Controls.Add(bindingButton);
            return row;
        }

        private Button MakeWindowButton(string text)
        {
            var button = new Button
            {
                Text = text,
                Size = new Size(30, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(17, 27, 39),
                ForeColor = Color.FromArgb(213, 220, 223),
                Font = new Font("Segoe UI", 12F, FontStyle.Regular),
                TabStop = false
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(42, 57, 69);
            return button;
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
            using (var border = new Pen(Color.FromArgb(91, 116, 128), 1F))
            using (var separator = new Pen(Color.FromArgb(46, 65, 78), 1F))
            {
                e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
                e.Graphics.DrawLine(separator, 22, 226, ClientSize.Width - 22, 226);
                e.Graphics.DrawLine(separator, 22, 345, ClientSize.Width - 22, 345);
            }
        }

        private void RefreshExecutableStatus()
        {
            executableLabel.Text = "Automatically attaches when Rogue Squadron is running.";
            launchButton.Enabled = false;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            keyTimer.Start();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            hotkeyCaptureAction = null;
            keyTimer.Stop();
            base.OnHandleDestroyed(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            keyTimer.Dispose();
            dumpProgressTimer.Dispose();
            DetachGameTimeTracker();
            hud.Dispose();
            base.OnFormClosed(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (String.IsNullOrEmpty(hotkeyCaptureAction))
            {
                base.OnKeyDown(e);
                return;
            }

            e.Handled = true;
            e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.Escape)
            {
                hotkeyCaptureAction = null;
                UpdateHotkeyButtons();
                SetStatus("Hotkey change cancelled.");
                return;
            }
            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.Menu || e.KeyCode == Keys.ShiftKey ||
                e.KeyCode == Keys.LWin || e.KeyCode == Keys.RWin) return;

            var candidate = new HotkeyBinding
            {
                Key = (uint)e.KeyCode,
                Modifiers = ModifiersFromKeyEvent(e)
            };
            HotkeyBinding otherOne;
            HotkeyBinding otherTwo;
            if (hotkeyCaptureAction == "restart")
            {
                otherOne = dumpBinding;
                otherTwo = aimTargetBinding;
            }
            else if (hotkeyCaptureAction == "dump")
            {
                otherOne = restartBinding;
                otherTwo = aimTargetBinding;
            }
            else
            {
                otherOne = restartBinding;
                otherTwo = dumpBinding;
            }
            if (SameBinding(candidate, otherOne) || SameBinding(candidate, otherTwo))
            {
                SetStatus("That combination is already assigned. Choose another or press Escape.");
                return;
            }

            bool changingRestart = hotkeyCaptureAction == "restart";
            if (changingRestart) restartBinding = candidate;
            else if (hotkeyCaptureAction == "dump") dumpBinding = candidate;
            else aimTargetBinding = candidate;
            hotkeyCaptureAction = null;
            bool saved = SaveHotkeySettings();
            UpdateHotkeyButtons();
            SetStatus(saved
                ? "Hotkey saved. It activates only while Rogue Squadron is the foreground app."
                : "Hotkey is active for this session, but its settings file could not be saved.");
        }

        private void BeginHotkeyCapture(string action)
        {
            hotkeyCaptureAction = action;
            UpdateHotkeyButtons();
            SetStatus("Press the new key combination, or Escape to cancel.");
        }

        private void UpdateHotkeyButtons()
        {
            if (restartHotkeyButton == null || dumpHotkeyButton == null || aimTargetHotkeyButton == null) return;
            restartHotkeyButton.Text = hotkeyCaptureAction == "restart"
                ? "PRESS A KEY  ·  ESC CANCELS"
                : FormatBinding(restartBinding);
            dumpHotkeyButton.Text = hotkeyCaptureAction == "dump"
                ? "PRESS A KEY  ·  ESC CANCELS"
                : FormatBinding(dumpBinding);
            aimTargetHotkeyButton.Text = hotkeyCaptureAction == "aim"
                ? "PRESS A KEY  ·  ESC CANCELS"
                : FormatBinding(aimTargetBinding);
        }

        private void LoadHotkeySettings()
        {
            if (!File.Exists(hotkeySettingsPath)) return;
            try
            {
                foreach (string line in File.ReadAllLines(hotkeySettingsPath))
                {
                    int separator = line.IndexOf('=');
                    if (separator <= 0) continue;
                    string name = line.Substring(0, separator).Trim();
                    uint value;
                    if (!UInt32.TryParse(line.Substring(separator + 1).Trim(), out value)) continue;
                    if (name.Equals("RestartKey", StringComparison.OrdinalIgnoreCase)) restartBinding.Key = value;
                    else if (name.Equals("RestartModifiers", StringComparison.OrdinalIgnoreCase)) restartBinding.Modifiers = value;
                    else if (name.Equals("DumpKey", StringComparison.OrdinalIgnoreCase)) dumpBinding.Key = value;
                    else if (name.Equals("DumpModifiers", StringComparison.OrdinalIgnoreCase)) dumpBinding.Modifiers = value;
                    else if (name.Equals("AimTargetKey", StringComparison.OrdinalIgnoreCase)) aimTargetBinding.Key = value;
                    else if (name.Equals("AimTargetModifiers", StringComparison.OrdinalIgnoreCase)) aimTargetBinding.Modifiers = value;
                }
                if (restartBinding.Key == 0 || restartBinding.Key > 255) restartBinding = CreateDefaultRestartBinding();
                if (dumpBinding.Key == 0 || dumpBinding.Key > 255) dumpBinding = new HotkeyBinding { Key = 0x79, Modifiers = 0 };
                if (aimTargetBinding.Key == 0 || aimTargetBinding.Key > 255) aimTargetBinding = CreateDefaultAimTargetBinding();
                if (restartBinding.Modifiers > 7) restartBinding = CreateDefaultRestartBinding();
                if (dumpBinding.Modifiers > 7) dumpBinding = new HotkeyBinding { Key = 0x79, Modifiers = 0 };
                if (aimTargetBinding.Modifiers > 7) aimTargetBinding = CreateDefaultAimTargetBinding();
                if (SameBinding(restartBinding, dumpBinding))
                    dumpBinding = new HotkeyBinding { Key = 0x79, Modifiers = restartBinding.Key == 0x79 ? 0x0002U : 0U };
                if (SameBinding(aimTargetBinding, restartBinding) || SameBinding(aimTargetBinding, dumpBinding))
                    aimTargetBinding = new HotkeyBinding { Key = 0x78, Modifiers = 0x0002U };
                if (SameBinding(aimTargetBinding, restartBinding) || SameBinding(aimTargetBinding, dumpBinding))
                    aimTargetBinding = new HotkeyBinding { Key = 0x77, Modifiers = 0x0002U };
            }
            catch
            {
                restartBinding = CreateDefaultRestartBinding();
                dumpBinding = new HotkeyBinding { Key = 0x79, Modifiers = 0 };
                aimTargetBinding = CreateDefaultAimTargetBinding();
            }
        }

        private void SaveDisplaySettings()
        {
            try
            {
                string path = Path.Combine(Path.GetDirectoryName(hotkeySettingsPath), "display.ini");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllLines(path, new[] { "Corner=" + hud.IgtCorner, "Color=" + colorChoice.SelectedIndex });
            }
            catch { }
        }

        private bool SaveHotkeySettings()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(hotkeySettingsPath));
                File.WriteAllLines(hotkeySettingsPath, new[]
                {
                    "RestartKey=" + restartBinding.Key,
                    "RestartModifiers=" + restartBinding.Modifiers,
                    "DumpKey=" + dumpBinding.Key,
                    "DumpModifiers=" + dumpBinding.Modifiers,
                    "AimTargetKey=" + aimTargetBinding.Key,
                    "AimTargetModifiers=" + aimTargetBinding.Modifiers
                }, Encoding.UTF8);
                return true;
            }
            catch { return false; }
        }

        private static HotkeyBinding CreateDefaultRestartBinding()
        {
            short mapping = VkKeyScan('§');
            if (mapping == -1) return new HotkeyBinding { Key = 0x33, Modifiers = 0x0004 };
            byte layoutModifiers = (byte)((mapping >> 8) & 0xFF);
            uint modifiers = 0;
            if ((layoutModifiers & 1) != 0) modifiers |= 0x0004; // MOD_SHIFT
            if ((layoutModifiers & 2) != 0) modifiers |= 0x0002; // MOD_CONTROL
            if ((layoutModifiers & 4) != 0) modifiers |= 0x0001; // MOD_ALT
            return new HotkeyBinding { Key = (uint)(mapping & 0xFF), Modifiers = modifiers };
        }

        private static HotkeyBinding CreateDefaultAimTargetBinding()
        {
            return new HotkeyBinding { Key = 0x78, Modifiers = 0 };
        }

        private static uint ModifiersFromKeyEvent(KeyEventArgs e)
        {
            uint modifiers = 0;
            if ((e.Modifiers & Keys.Alt) != 0) modifiers |= 0x0001;
            if ((e.Modifiers & Keys.Control) != 0) modifiers |= 0x0002;
            if ((e.Modifiers & Keys.Shift) != 0) modifiers |= 0x0004;
            return modifiers;
        }

        private static bool SameBinding(HotkeyBinding first, HotkeyBinding second)
        {
            return first.Key == second.Key && first.Modifiers == second.Modifiers;
        }

        private static string FormatBinding(HotkeyBinding binding)
        {
            if (binding.Key == 0x33 && binding.Modifiers == 0x0004) return "§  (Shift+3)";
            var text = new StringBuilder();
            if ((binding.Modifiers & 0x0002) != 0) text.Append("Ctrl+");
            if ((binding.Modifiers & 0x0001) != 0) text.Append("Alt+");
            if ((binding.Modifiers & 0x0004) != 0) text.Append("Shift+");
            uint key = binding.Key;
            string keyName;
            if (key >= 0x30 && key <= 0x39) keyName = ((char)key).ToString();
            else if (key >= 0x41 && key <= 0x5A) keyName = ((char)key).ToString();
            else if (key >= 0x70 && key <= 0x87) keyName = "F" + (key - 0x6F);
            else if (key == 0x20) keyName = "Space";
            else keyName = ((Keys)key).ToString();
            return text.Append(keyName).ToString();
        }

        private struct HotkeyBinding
        {
            public uint Key;
            public uint Modifiers;
        }

        private void LaunchGame(object sender, EventArgs e)
        {
            if (runningGame != null)
            {
                try
                {
                    if (!runningGame.HasExited)
                    {
                        SetStatus("Rogue Squadron is already running.");
                        return;
                    }
                }
                catch { }
            }

            RefreshExecutableStatus();
            if (!File.Exists(gameExecutable)) return;
            try
            {
                var start = new ProcessStartInfo
                {
                    FileName = gameExecutable,
                    WorkingDirectory = gameDirectory,
                    UseShellExecute = true
                };
                runningGame = Process.Start(start);
                if (runningGame == null) throw new IOException("Windows could not start Rogue Squadron.EXE.");
                runningGame.EnableRaisingEvents = true;
                runningGame.Exited += GameExited;
                hud.Attach(runningGame);
                gameTimeHasStarted = false;
                gameImageBase = IntPtr.Zero;
                aimTargetBuildChecked = false;
                aimTargetBuildSupported = false;
                aimTargetOverlayEnabled = false;
                hud.ClearAimAssistStatus();
                hud.ClearGameMetrics();
                gameTimeReadHandle = OpenProcess(ProcessVmRead, false, runningGame.Id);
                launchButton.Enabled = false;
                launchButton.Text = "Game is running";
                SetStatus("Game started. " + FormatBinding(aimTargetBinding) + " toggles the aim-target overlay; saved hotkeys control restart and memory capture.");
            }
            catch (Exception ex)
            {
                launchButton.Enabled = true;
                launchButton.Text = "Launch Game";
                SetStatus("Could not start the game: " + ex.Message);
            }
        }

        private void PollKeysAndGameTime(object sender, EventArgs e)
        {
            if (runningGame == null && DateTime.UtcNow >= nextProcessScanUtc)
            {
                nextProcessScanUtc = DateTime.UtcNow.AddMilliseconds(500);
                AttachToDetectedGame();
            }
            PollGameTime();
            bool restartDown = IsConfiguredHotkeyDown(restartBinding);
            if (restartDown && !restartHotkeyWasDown && IsGameForeground()) RestartActiveMission();
            restartHotkeyWasDown = restartDown;
        }

        private void AttachToDetectedGame()
        {
            foreach (Process candidate in Process.GetProcessesByName("Rogue Squadron"))
            {
                try
                {
                    candidate.Refresh();
                    if (candidate.HasExited || !String.Equals(Path.GetFileName(candidate.MainModule.FileName), "Rogue Squadron.EXE", StringComparison.OrdinalIgnoreCase))
                    {
                        candidate.Dispose();
                        continue;
                    }
                    runningGame = candidate;
                    runningGame.EnableRaisingEvents = true;
                    runningGame.Exited += GameExited;
                    gameTimeHasStarted = false;
                    hud.Attach(runningGame);
                    gameTimeReadHandle = OpenProcess(ProcessVmRead, false, runningGame.Id);
                    launchButton.Text = "GAME ATTACHED";
                    launchButton.Enabled = false;
                    SetStatus("Rogue Squadron detected. IGT active; " + FormatBinding(restartBinding) + " restarts the level.");
                    return;
                }
                catch { candidate.Dispose(); }
            }
        }

        private void ToggleAimTargetOverlay()
        {
            aimTargetOverlayEnabled = !aimTargetOverlayEnabled;
            if (aimTargetOverlayEnabled)
            {
                hud.SetAimAssistStatus("AUTO-AIM: WAITING FOR LEVEL");
                SetStatus("Aim-target readout on. It shows the game's current target candidate ID.");
            }
            else
            {
                hud.ClearAimAssistStatus();
                SetStatus("Aim-target readout off.");
            }
        }

        private static bool IsConfiguredHotkeyDown(HotkeyBinding binding)
        {
            if ((GetAsyncKeyState((int)binding.Key) & 0x8000) == 0) return false;
            bool alt = (GetAsyncKeyState(0x12) & 0x8000) != 0;
            bool control = (GetAsyncKeyState(0x11) & 0x8000) != 0;
            bool shift = (GetAsyncKeyState(0x10) & 0x8000) != 0;
            return alt == ((binding.Modifiers & 0x0001) != 0) &&
                control == ((binding.Modifiers & 0x0002) != 0) &&
                shift == ((binding.Modifiers & 0x0004) != 0);
        }

        private void PollGameTime()
        {
            Process process = runningGame;
            if (process == null) return;
            if (gameTimeReadHandle == IntPtr.Zero)
            {
                try
                {
                    if (process.HasExited) return;
                    gameTimeReadHandle = OpenProcess(ProcessVmRead, false, process.Id);
                }
                catch { return; }
                if (gameTimeReadHandle == IntPtr.Zero) return;
            }

            try
            {
                UIntPtr bytesRead;
                if (!ReadProcessMemory(gameTimeReadHandle, new IntPtr(0x00704CDC), gameTimeBuffer,
                    new UIntPtr(4), out bytesRead) || bytesRead.ToUInt64() != 4) return;
                float seconds = BitConverter.ToSingle(gameTimeBuffer, 0);
                if (Single.IsNaN(seconds) || Single.IsInfinity(seconds) || Math.Abs((double)seconds) > 86400.0) return;
                if (!gameTimeHasStarted && Math.Abs(seconds) < 0.001F) return;
                gameTimeHasStarted = true;
                hud.SetGameMetrics(seconds);
            }
            catch { }
        }

        private void PollAimTarget()
        {
            Process process = runningGame;
            if (process == null || gameTimeReadHandle == IntPtr.Zero) return;
            try
            {
                if (!gameTimeHasStarted)
                {
                    hud.SetAimAssistStatus("AUTO-AIM: WAITING FOR LEVEL");
                    return;
                }

                if (!aimTargetBuildChecked)
                {
                    process.Refresh();
                    ProcessModule module = process.MainModule;
                    aimTargetBuildSupported = module != null && IsSupportedRestartBuild(module) &&
                        module.ModuleMemorySize >= PlayerAimTargetStateRva + aimTargetBuffer.Length;
                    aimTargetBuildChecked = true;
                    if (aimTargetBuildSupported) gameImageBase = module.BaseAddress;
                }

                if (!aimTargetBuildSupported)
                {
                    hud.SetAimAssistStatus("AUTO-AIM: UNSUPPORTED BUILD");
                    return;
                }

                if (gameImageBase == IntPtr.Zero)
                {
                    hud.SetAimAssistStatus("AUTO-AIM: STATE UNAVAILABLE");
                    return;
                }

                UIntPtr bytesRead;
                IntPtr targetAddress = IntPtr.Add(gameImageBase, PlayerAimTargetStateRva);
                if (!ReadProcessMemory(gameTimeReadHandle, targetAddress, aimTargetBuffer,
                    new UIntPtr((uint)aimTargetBuffer.Length), out bytesRead) || bytesRead.ToUInt64() != (ulong)aimTargetBuffer.Length)
                {
                    hud.SetAimAssistStatus("AUTO-AIM: STATE UNAVAILABLE");
                    return;
                }

                ushort targetId = BitConverter.ToUInt16(aimTargetBuffer, 0);
                hud.SetAimAssistStatus(targetId == 0xFFFF
                    ? "AUTO-AIM: NO TARGET"
                    : "AUTO-AIM CANDIDATE: #0x" + targetId.ToString("X4"));
            }
            catch
            {
                hud.SetAimAssistStatus("AUTO-AIM: STATE UNAVAILABLE");
            }
        }

        private void DetachGameTimeTracker()
        {
            if (gameTimeReadHandle != IntPtr.Zero)
            {
                CloseHandle(gameTimeReadHandle);
                gameTimeReadHandle = IntPtr.Zero;
            }
            gameTimeHasStarted = false;
            gameImageBase = IntPtr.Zero;
            aimTargetBuildChecked = false;
            aimTargetBuildSupported = false;
            aimTargetOverlayEnabled = false;
            hud.ClearAimAssistStatus();
            hud.ClearGameMetrics();
        }

        private bool IsGameForeground()
        {
            Process process = runningGame;
            if (process == null) return false;
            try
            {
                if (process.HasExited) return false;
                uint foregroundProcess;
                GetWindowThreadProcessId(GetForegroundWindow(), out foregroundProcess);
                return foregroundProcess == (uint)process.Id;
            }
            catch { return false; }
        }

        private void RestartActiveMission()
        {
            Process process = runningGame;
            if (process == null || process.HasExited) return;
            try
            {
                process.Refresh();
                ProcessModule module = process.MainModule;
                if (!IsSupportedRestartBuild(module))
                {
                    SetStatus(FormatBinding(restartBinding) + " restart is available for the supported 1.01.00 executable only.");
                    return;
                }
                IntPtr handle = OpenProcess(ProcessVmRead | ProcessVmWrite | ProcessVmOperation, false, process.Id);
                if (handle == IntPtr.Zero) throw new IOException("Windows could not access the game process.");
                try
                {
                    WriteMissionStateBytes(handle, module.BaseAddress, 0x304940, new byte[] { 3 });
                    WriteMissionStateBytes(handle, module.BaseAddress, 0x304944, new byte[] { 2 });
                    WriteMissionStateBytes(handle, module.BaseAddress, 0x304D28, BitConverter.GetBytes(6));
                    SetStatus("Restart signal sent; restoring lives to 3 during the reload.");
                    RefillLivesDuringReload(process);
                }
                finally { CloseHandle(handle); }
            }
            catch (Exception ex) { SetStatus("Could not restart this mission: " + ex.Message); }
        }

        private void RefillLivesDuringReload(Process process)
        {
            Task.Run(async delegate
            {
                int writes = 0;
                for (int i = 0; i < 40; i++)
                {
                    await Task.Delay(250);
                    try
                    {
                        if (process == null || process.HasExited) return;
                        process.Refresh();
                        ProcessModule module = process.MainModule;
                        if (!IsSupportedRestartBuild(module)) return;
                        IntPtr handle = OpenProcess(ProcessVmRead | ProcessVmWrite | ProcessVmOperation, false, process.Id);
                        if (handle == IntPtr.Zero) continue;
                        try
                        {
                            WriteMissionStateBytes(handle, module.BaseAddress, 0x304940, new byte[] { 3 });
                            writes++;
                        }
                        finally { CloseHandle(handle); }
                    }
                    catch { }
                }
                SetStatus(writes > 0 ? "Mission restarted with lives restored to 3." : "Restart was sent, but lives could not be refilled.");
            });
        }

        private static bool IsSupportedRestartBuild(ProcessModule module)
        {
            if (module == null || module.ModuleMemorySize < 0x305000 || module.BaseAddress.ToInt64() != 0x400000) return false;
            try { return FileVersionInfo.GetVersionInfo(module.FileName).FileVersion == "1.01.00"; }
            catch { return false; }
        }

        // These are the game's mission state and life-count data values. This
        // path never writes executable instructions or changes page protection.
        private static void WriteMissionStateBytes(IntPtr process, IntPtr imageBase, int offset, byte[] bytes)
        {
            IntPtr address = new IntPtr(imageBase.ToInt64() + offset);
            UIntPtr written;
            if (!WriteProcessMemory(process, address, bytes, new UIntPtr((uint)bytes.Length), out written) || written.ToUInt64() != (ulong)bytes.Length)
                throw new IOException("The mission-state restart signal could not be written to the game's data memory.");
        }

        private async void BeginMemoryDump()
        {
            if (dumpInProgress)
            {
                SetStatus("A memory dump is already in progress.");
                return;
            }
            Process process = runningGame;
            if (process == null || !IsGameForeground()) return;
            try
            {
                process.Refresh();
                if (process.HasExited) return;
                Directory.CreateDirectory(dumpDirectory);
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmssfff");
                string dumpPath = Path.Combine(dumpDirectory, "RogueSquadron-" + stamp + "-PID" + process.Id + ".dmp");
                ProcessModule module = process.MainModule;
                string metadata = "Rogue Squadron full process memory capture\r\n" +
                    "Captured local time: " + DateTime.Now.ToString("O") + "\r\n" +
                    "Process ID: " + process.Id + "\r\n" +
                    "Executable: " + (module == null ? gameExecutable : module.FileName) + "\r\n" +
                    "Executable version: " + (module == null ? "Unknown" : module.FileVersionInfo.FileVersion) + "\r\n" +
                    "Capture type: Windows minidump with full user-mode process memory, thread information, handles, and memory map.\r\n";
                File.WriteAllText(dumpPath + ".txt", metadata, Encoding.UTF8);

                activeDumpPath = dumpPath;
                dumpInProgress = true;
                lastDumpStatus = null;
                hud.ShowStatus("LEVEL MEMORY DUMP  ·  INITIALIZED", 0);
                SetStatus("Memory dump initialized. " + FormatBinding(dumpBinding) + " is ignored until it completes.");
                dumpProgressTimer.Start();

                long length = await Task.Run(delegate { return ProcessMemoryDump.Write(process, dumpPath); });
                dumpInProgress = false;
                dumpProgressTimer.Stop();
                hud.ShowStatus("LEVEL MEMORY DUMP  ·  COMPLETE  ·  " + FormatMegabytes(length) + " MB", 9000);
                SetStatus("Memory dump complete: " + dumpPath);
            }
            catch (Exception ex)
            {
                dumpInProgress = false;
                dumpProgressTimer.Stop();
                if (!String.IsNullOrEmpty(activeDumpPath))
                {
                    try { if (File.Exists(activeDumpPath)) File.Delete(activeDumpPath); } catch { }
                    try { if (File.Exists(activeDumpPath + ".txt")) File.Delete(activeDumpPath + ".txt"); } catch { }
                }
                hud.ShowStatus("LEVEL MEMORY DUMP  ·  FAILED", 9000);
                SetStatus("Could not capture memory: " + ex.Message);
            }
            finally
            {
                activeDumpPath = null;
                lastDumpStatus = null;
            }
        }

        private void UpdateDumpProgress(object sender, EventArgs e)
        {
            if (!dumpInProgress || String.IsNullOrEmpty(activeDumpPath)) return;
            long length = 0;
            try { if (File.Exists(activeDumpPath)) length = new FileInfo(activeDumpPath).Length; } catch { }
            string status = length == 0
                ? "LEVEL MEMORY DUMP  ·  INITIALIZING"
                : "LEVEL MEMORY DUMP  ·  IN PROGRESS  ·  " + FormatMegabytes(length) + " MB written";
            if (String.Equals(status, lastDumpStatus, StringComparison.Ordinal)) return;
            lastDumpStatus = status;
            hud.ShowStatus(status, 0);
            SetStatus(status.Replace("  ·  ", " "));
        }

        private static string FormatMegabytes(long bytes)
        {
            return (bytes / (1024.0 * 1024.0)).ToString("0.0");
        }

        private void GameExited(object sender, EventArgs e)
        {
            Process exited = sender as Process;
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (runningGame != exited) return;
                    DetachGameTimeTracker();
                    hud.Detach();
                    runningGame = null;
                    launchButton.Text = "Launch Game";
                    RefreshExecutableStatus();
                    statusLabel.Text = "Waiting for Rogue Squadron...";
                });
            }
            catch { }
        }

        private void SetStatus(string value)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((MethodInvoker)delegate { statusLabel.Text = value; }); }
                catch { }
            }
            else statusLabel.Text = value;
        }

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern short VkKeyScan(char character);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int virtualKey);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr bytesRead);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr written);

    }
}




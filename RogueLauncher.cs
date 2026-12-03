using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RogueLauncher
{
    internal static class Program
    {
        [STAThread] private static void Main() { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new LauncherForm()); }
    }

    internal sealed class LauncherForm : Form
    {
        private const uint ReadWriteAccess = 0x0038;
        private readonly System.Windows.Forms.Timer scanTimer = new System.Windows.Forms.Timer();
        private readonly System.Windows.Forms.Timer igtTimer = new System.Windows.Forms.Timer();
        private readonly GameHudOverlay hud = new GameHudOverlay();
        private readonly Label processStatus = new Label();
        private readonly Button resetButton = new Button();
        private readonly ComboBox corner = new ComboBox();
        private readonly ComboBox color = new ComboBox();
        private readonly string settingsPath = Path.Combine(Application.StartupPath, "display.ini");
        private Process game;
        private IntPtr memory;
        private readonly byte[] timerBytes = new byte[4];
        private DateTime nextScan;

        internal LauncherForm()
        {
            Text = "RogueLauncher"; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(470, 270); BackColor = Color.FromArgb(8, 12, 21); ForeColor = Color.FromArgb(230, 222, 197); Font = new Font("Segoe UI", 9F);
            BuildInterface(); LoadDisplaySettings();
            scanTimer.Interval = 100; scanTimer.Tick += ScanForGame; scanTimer.Start();
            igtTimer.Interval = 10; igtTimer.Tick += PollIgt;
            FormClosed += delegate { scanTimer.Dispose(); igtTimer.Dispose(); CloseGameHandle(); hud.Dispose(); };
        }

        private void BuildInterface()
        {
            var header = new Panel { Location = Point.Empty, Size = new Size(ClientSize.Width, 42), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.FromArgb(14, 21, 34) };
            Controls.Add(header);
            header.Controls.Add(new Panel { Location = Point.Empty, Size = new Size(ClientSize.Width, 3), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.FromArgb(222, 177, 82) });
            header.Controls.Add(new Label { Text = "ROGUE LAUNCHER", Font = new Font("Segoe UI", 11F, FontStyle.Bold), ForeColor = Color.FromArgb(229, 194, 119), AutoSize = true, Location = new Point(14, 13) });
            var close = new Button { Text = "×", Location = new Point(ClientSize.Width-38, 7), Size = new Size(28, 28), Anchor = AnchorStyles.Top | AnchorStyles.Right, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(17,27,39), ForeColor = Color.Gainsboro };
            close.Click += delegate { Close(); }; header.Controls.Add(close);
            header.MouseDown += DragWindow;
            processStatus.Text="Listening for Rogue Squadron..."; processStatus.Location=new Point(16,54); processStatus.Size=new Size(438,22); processStatus.ForeColor=Color.Gainsboro; Controls.Add(processStatus);
            Controls.Add(new Label { Text="Shows in-game time over the game and can restart a level with three lives.", Location=new Point(16,79), Size=new Size(438,32), ForeColor=Color.FromArgb(166,184,191) });
            resetButton.Text="RESET LEVEL"; resetButton.Location=new Point(16,117); resetButton.Size=new Size(130,34); resetButton.Enabled=false; resetButton.FlatStyle=FlatStyle.Flat; resetButton.FlatAppearance.BorderColor=Color.FromArgb(223,183,107); resetButton.BackColor=Color.FromArgb(190,151,83); resetButton.ForeColor=Color.FromArgb(13,20,28); resetButton.Click+=ResetLevel; Controls.Add(resetButton);
            corner.DropDownStyle=ComboBoxStyle.DropDownList; corner.Items.AddRange(new object[]{"Bottom Left","Bottom Right","Top Left","Top Right"}); corner.Location=new Point(16,179); corner.Width=190; corner.SelectedIndexChanged+=delegate{hud.Corner=corner.SelectedItem.ToString();SaveDisplaySettings();}; Controls.Add(corner);
            color.DropDownStyle=ComboBoxStyle.DropDownList; color.Items.AddRange(new object[]{"Burnt Umber","Navy","Black","Rebel Gold"}); color.Location=new Point(220,179); color.Width=190; color.SelectedIndexChanged+=delegate{hud.Background=ColorFor(color.SelectedIndex);SaveDisplaySettings();}; Controls.Add(color);
            Paint+=delegate(object s,PaintEventArgs e){using(var p=new Pen(Color.FromArgb(91,116,128)))e.Graphics.DrawRectangle(p,0,0,ClientSize.Width-1,ClientSize.Height-1);};
        }

        private static Color ColorFor(int i) { if(i==1)return Color.FromArgb(220,18,35,58); if(i==2)return Color.FromArgb(220,0,0,0); if(i==3)return Color.FromArgb(220,160,126,45); return Color.FromArgb(220,138,51,36); }
        private void LoadDisplaySettings() { string c="Bottom Left"; int k=0; try{foreach(string l in File.ReadAllLines(settingsPath)){int x=l.IndexOf('=');if(x<1)continue;string n=l.Substring(0,x);string v=l.Substring(x+1);if(n=="Corner")c=v;else if(n=="Color")Int32.TryParse(v,out k);}}catch{} corner.SelectedItem=corner.Items.Contains(c)?c:"Bottom Left";color.SelectedIndex=Math.Max(0,Math.Min(3,k));hud.Corner=corner.SelectedItem.ToString();hud.Background=ColorFor(color.SelectedIndex); }
        private void SaveDisplaySettings(){try{File.WriteAllLines(settingsPath,new[]{"Corner="+hud.Corner,"Color="+color.SelectedIndex});}catch{}}
        private void ScanForGame(object sender,EventArgs e)
        {
            if(game!=null){try{if(!game.HasExited)return;}catch{} DetachGame();}
            if(DateTime.UtcNow<nextScan)return; nextScan=DateTime.UtcNow.AddMilliseconds(500);
            string attachFailure=null;
            foreach(Process p in Process.GetProcessesByName("Rogue Squadron"))
            {
                try
                {
                    p.Refresh();
                    if(p.HasExited){p.Dispose();continue;}

                    // GetProcessesByName already matches the executable name.
                    // Avoid MainModule here: Windows can deny module queries even
                    // when the process itself is readable and writable.
                    game=p;
                    game.EnableRaisingEvents=true;
                    game.Exited+=GameExited;
                    memory=OpenProcess(ReadWriteAccess,false,game.Id);
                    hud.Attach(game);
                    resetButton.Enabled=memory!=IntPtr.Zero;
                    processStatus.Text=memory==IntPtr.Zero
                        ?"Rogue Squadron detected; process memory access is unavailable."
                        :"Rogue Squadron detected and attached.";
                    igtTimer.Start();
                    return;
                }
                catch(Exception ex)
                {
                    if(game==p){game=null;CloseGameHandle();hud.Detach();resetButton.Enabled=false;}
                    p.Dispose();
                    attachFailure="Rogue Squadron was found, but attachment failed: "+ex.Message;
                }
            }
            processStatus.Text=attachFailure??"Listening for Rogue Squadron...";
        }
        private void DetachGame(){igtTimer.Stop();CloseGameHandle();hud.Detach();if(game!=null){game.Dispose();game=null;}resetButton.Enabled=false;processStatus.Text="Waiting for Rogue Squadron...";}
        private void GameExited(object s,EventArgs e){if(IsDisposed||!IsHandleCreated)return;try{BeginInvoke((MethodInvoker)delegate{DetachGame();});}catch{}}
        private void PollIgt(object s,EventArgs e){if(game==null||memory==IntPtr.Zero)return;UIntPtr got;if(!ReadProcessMemory(memory,new IntPtr(0x00704CDC),timerBytes,new UIntPtr(4),out got)||got.ToUInt64()!=4)return;float secs=BitConverter.ToSingle(timerBytes,0);if(Single.IsNaN(secs)||Single.IsInfinity(secs)||Math.Abs((double)secs)>86400)return;hud.SetTime(secs);}
        private void ResetLevel(object s,EventArgs e){try{if(game==null||game.HasExited||memory==IntPtr.Zero)return;game.Refresh();ProcessModule m=game.MainModule;if(m==null||m.BaseAddress.ToInt64()!=0x400000||m.ModuleMemorySize<0x305000||FileVersionInfo.GetVersionInfo(m.FileName).FileVersion!="1.01.00"){processStatus.Text="Reset supports the 32-bit 1.01.00 game build.";return;}Write(memory,m.BaseAddress,0x304940,new byte[]{3});Write(memory,m.BaseAddress,0x304944,new byte[]{2});Write(memory,m.BaseAddress,0x304D28,BitConverter.GetBytes(6));processStatus.Text="Level reset requested; restoring three lives.";Process target=game;System.Threading.Tasks.Task.Run(async delegate{for(int i=0;i<40;i++){await System.Threading.Tasks.Task.Delay(250);try{if(target.HasExited)return;target.Refresh();ProcessModule mod=target.MainModule;if(FileVersionInfo.GetVersionInfo(mod.FileName).FileVersion!="1.01.00")return;IntPtr h=OpenProcess(ReadWriteAccess,false,target.Id);if(h==IntPtr.Zero)continue;try{Write(h,mod.BaseAddress,0x304940,new byte[]{3});}finally{CloseHandle(h);}}catch{return;}}});}catch(Exception ex){processStatus.Text="Reset failed: "+ex.Message;}}
        private static void Write(IntPtr h,IntPtr b,int off,byte[] v){UIntPtr n;if(!WriteProcessMemory(h,IntPtr.Add(b,off),v,new UIntPtr((uint)v.Length),out n)||n.ToUInt64()!=(ulong)v.Length)throw new IOException("Could not write level reset data.");}
        private void CloseGameHandle(){if(memory!=IntPtr.Zero){CloseHandle(memory);memory=IntPtr.Zero;}}
        private void DragWindow(object s,MouseEventArgs e){if(e.Button!=MouseButtons.Left)return;ReleaseCapture();SendMessage(Handle,0x00A1,new IntPtr(2),IntPtr.Zero);}
        [DllImport("user32.dll")]private static extern bool ReleaseCapture();[DllImport("user32.dll")]private static extern IntPtr SendMessage(IntPtr h,int m,IntPtr w,IntPtr l);
        [DllImport("kernel32.dll",SetLastError=true)]private static extern IntPtr OpenProcess(uint a,bool i,int p);[DllImport("kernel32.dll")]private static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll",SetLastError=true)]private static extern bool ReadProcessMemory(IntPtr h,IntPtr a,byte[] b,UIntPtr n,out UIntPtr r);[DllImport("kernel32.dll",SetLastError=true)]private static extern bool WriteProcessMemory(IntPtr h,IntPtr a,byte[] b,UIntPtr n,out UIntPtr w);
    }
}

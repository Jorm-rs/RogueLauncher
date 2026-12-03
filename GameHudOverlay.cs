using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RogueLauncher
{
    internal sealed class GameHudOverlay : Form
    {
        private readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
        private Process process;
        private IntPtr gameWindow;
        private bool visibleTime;
        private float seconds;
        internal string Corner="Bottom Left";
        internal Color Background=Color.FromArgb(220,138,51,36);
        internal GameHudOverlay(){FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;BackColor=Color.Magenta;TransparencyKey=Color.Magenta;Size=new Size(1,1);SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);timer.Interval=50;timer.Tick+=PositionOverlay;}
        internal void Attach(Process p){process=p;gameWindow=IntPtr.Zero;visibleTime=false;timer.Start();}
        internal void Detach(){visibleTime=false;timer.Stop();gameWindow=IntPtr.Zero;process=null;Hide();}
        internal void SetTime(float value){seconds=value;visibleTime=true;if(!timer.Enabled)timer.Start();Invalidate();}
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{get{CreateParams p=base.CreateParams;p.ExStyle|=0x20|0x80000|0x80|0x08000000;return p;}}
        protected override void WndProc(ref Message m){if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}base.WndProc(ref m);}
        protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(Color.Magenta);if(!visibleTime)return;using(var bg=new SolidBrush(Background))using(var fg=new SolidBrush(Color.FromArgb(255,242,238,224)))using(var font=new Font("Segoe UI",9F,FontStyle.Bold)){string text="IGT: "+Format(seconds);SizeF size=e.Graphics.MeasureString(text,font);float x=Corner.EndsWith("Right",StringComparison.Ordinal)?Width-size.Width-22:8;float y=Corner.StartsWith("Top",StringComparison.Ordinal)?8:Height-size.Height-16;e.Graphics.FillRectangle(bg,x,y,size.Width+14,size.Height+7);e.Graphics.DrawString(text,font,fg,x+7,y+3);}}
        private void PositionOverlay(object s,EventArgs e){try{if(process==null||process.HasExited||!visibleTime){if(Visible)Hide();return;}IntPtr w=FindWindow();if(w==IntPtr.Zero||IsIconic(w)){if(Visible)Hide();return;}uint pid;GetWindowThreadProcessId(GetForegroundWindow(),out pid);if(pid!=(uint)process.Id){if(Visible)Hide();return;}NativeRect r;NativePoint o=new NativePoint();if(!GetClientRect(w,out r)||!ClientToScreen(w,ref o))return;int width=r.Right-r.Left,height=r.Bottom-r.Top;if(width<64||height<64)return;gameWindow=w;SetBounds(o.X,o.Y,width,height);if(!Visible)Show();Invalidate();}catch{if(Visible)Hide();}}
        private IntPtr FindWindow(){if(gameWindow!=IntPtr.Zero&&IsWindow(gameWindow))return gameWindow;process.Refresh();return process.MainWindowHandle;}
        private static string Format(float s){long ms=(long)Math.Round(Math.Abs((double)s)*1000,MidpointRounding.AwayFromZero);return (s<0?"-":"")+(ms/60000).ToString("00")+":"+((ms/1000)%60).ToString("00")+"."+(ms%1000).ToString("000");}
        protected override void Dispose(bool d){if(d)timer.Dispose();base.Dispose(d);}
        [StructLayout(LayoutKind.Sequential)]private struct NativeRect{public int Left,Top,Right,Bottom;}
        [StructLayout(LayoutKind.Sequential)]private struct NativePoint{public int X,Y;}
        [DllImport("user32.dll")]private static extern bool IsWindow(IntPtr w);[DllImport("user32.dll")]private static extern bool IsIconic(IntPtr w);[DllImport("user32.dll")]private static extern IntPtr GetForegroundWindow();[DllImport("user32.dll")]private static extern uint GetWindowThreadProcessId(IntPtr w,out uint p);[DllImport("user32.dll")]private static extern bool GetClientRect(IntPtr w,out NativeRect r);[DllImport("user32.dll")]private static extern bool ClientToScreen(IntPtr w,ref NativePoint p);
    }
}

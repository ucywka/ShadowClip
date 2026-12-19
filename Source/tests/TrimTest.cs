using System;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;
namespace ShadowClip {
    internal sealed partial class TrimWindow {
        // Integration test on a synthetic 5 second silent clip only.
        [STAThread] static int Main(string[] args) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using(var f=new TrimWindow(Path.GetFullPath(args[0])))return f.RunTest(Path.GetFullPath(args[1]));
        }
        void CheckResize(){
            if(!MaximizeBox||FormBorderStyle!=FormBorderStyle.Sizable)throw new Exception("maximize disabled");
            Size original=ClientSize;
            Rectangle video=display.Bounds, timeline=bar.Bounds;
            double head=bar.Head;
            WindowState=FormWindowState.Maximized;
            if(WindowState!=FormWindowState.Maximized||display.Height<=video.Height||bar.Width<=timeline.Width||
               bar.Head!=head||bar.LeftTime!=1.25||bar.RightTime!=3.75)
                throw new Exception("maximizing editor failed");
            Console.WriteLine("Maximized. Video area {0}, timeline {1}px",display.Size,bar.Width);
            WindowState=FormWindowState.Normal;
            foreach(Size size in new[]{new Size(1400,850),new Size(922,624),original}){
                ClientSize=size;
                int dx=ClientSize.Width-original.Width,dy=ClientSize.Height-original.Height;
                if(display.Width!=video.Width+dx||display.Height!=video.Height+dy||bar.Width!=timeline.Width+dx)
                    throw new Exception("preview or timeline did not resize");
                if(display.Right>=tools.Left||display.Bottom>=play.Top||tools.Bottom>=watch.Top||
                   watch.Right>=tools.Left||bar.Right!=save.Right||save.Bottom>ClientSize.Height)
                    throw new Exception("editor layout overlap");
                if(bar.Head!=head||bar.LeftTime!=1.25||bar.RightTime!=3.75)
                    throw new Exception("resize changed selection");
            }
            if(display.Bounds!=video||bar.Bounds!=timeline)throw new Exception("restore failed");
            Console.WriteLine("Editor resized and restored with selection intact");
        }
        int RunTest(string target){
            int stage=0;
            Opacity=0; ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
            Location=new Point(-23000,-23000);
            Stopwatch sw=Stopwatch.StartNew();
            using(var timer=new System.Windows.Forms.Timer {Interval=100}){
                Shown+=delegate{LoadVideo(recent);timer.Start();};
                timer.Tick+=delegate{
                    if(sw.Elapsed.TotalSeconds>12){Console.WriteLine("Timeout "+stage+" "+status.Text);Close();return;}
                    if(stage==0 && ready){
                        if(Math.Abs(bar.Total-5)>.15)throw new Exception("Open failed");
                        bar.MoveTo(1,1.3);bar.MoveTo(2,2.7);
                        if(begin.Text!="00:00:01.300"||finish.Text!="00:00:02.700")throw new Exception("markers");
                        begin.Text="2,6";finish.Text="1";if(ApplyInputs())throw new Exception("validation");
                        begin.Text="0:01,25";finish.Text="00:00:03.750";if(!ApplyInputs())throw new Exception("parse");
                        if(length.Text!="00:00:02.500")throw new Exception("length");
                        CheckResize();
                        foreach(string invalid in new[]{"","0.24","8.01","1e0","1,2.3"})
                        {
                            speed.Text=invalid;
                            if(UpdateSpeed())throw new Exception("Accepted "+invalid);
                        }
                        speed.Text="0.5";
                        if(length.Text!="00:00:05.000")throw new Exception("Slow duration");
                        speed.Text="2,0";
                        if(length.Text!="00:00:01.250")throw new Exception("Fast duration");
                        Console.WriteLine("Loaded "+bar.Total+", range 1.25 .. 3.75");
                        movie.IsMuted=true;
                        Seek(bar.LeftTime); Play(true);sw.Restart();stage=1;
                    }else if(stage==1&&!playing) {
                        Console.WriteLine("2x preview elapsed "+sw.Elapsed.TotalSeconds);
                        if(movie.SpeedRatio!=2 || sw.Elapsed.TotalSeconds>2.2 || sw.Elapsed.TotalSeconds<.9)
                            throw new Exception("Preview speed");
                        if(Math.Abs(bar.Head-3.75)>.04)throw new Exception("play ended outside trim");
                        Console.WriteLine("Selection preview stopped at "+bar.Head);
                        ExportTo(target);stage=2;
                    }else if(stage==2 && job==null){
                        Console.WriteLine(status.Text);
                        if(File.Exists(target)&&status.Text.StartsWith("Клип сохранён"))stage=3;
                        Close();
                    }
                };
                ShowDialog();
                return stage==3?0:1;
            }
        }
    }
}

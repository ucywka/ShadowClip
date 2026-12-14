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
                        Console.WriteLine("Loaded "+bar.Total+", range 1.25 .. 3.75");
                        movie.IsMuted=true;
                        Seek(bar.LeftTime); Play(true);stage=1;
                    }else if(stage==1&&!playing) {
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

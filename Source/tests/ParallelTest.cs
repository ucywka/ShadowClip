using System;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;
namespace ShadowClip {
    internal sealed partial class TrimWindow {
        [STAThread] static int Main(string[] args) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if(Recorder.Target!=Preferences.DefaultFolder() || Preferences.Microphone!="")return 2;
            var folder=Path.Combine(Path.GetFullPath(args[1]),Guid.NewGuid().ToString("N"));
            Preferences.Save(folder,"");
            var r=new Recorder {Mode=3};
            using(var f=new TrimWindow(Path.GetFullPath(args[0]),r,delegate{if(r.Recording)r.Stop();else r.Start();}))
                return f.Overlap(folder);
        }
        int Overlap(string folder){
            int stage=0;
            Opacity=0; ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
            Location=new Point(-23000,-23000);
            Stopwatch sw=Stopwatch.StartNew();
            using(var timer=new System.Windows.Forms.Timer {Interval=100}){
                Shown+=delegate{LoadVideo(recent);timer.Start();};
                timer.Tick+=delegate{
                    if(sw.Elapsed.TotalSeconds>55||recorder.Error!="") {
                        Console.WriteLine("Timeout/error "+stage+" "+status.Text+" "+recorder.Error);
                        recorder.Stop();Close();return;
                    }
                    UpdateRecording(recorder.Duration.ToString());
                    if(stage==0 && ready){
                        bar.MoveTo(1,0.2);bar.MoveTo(2,bar.Total-0.25);
                        ExportTo(Path.Combine(folder,"export1.mp4"));
                        if(!IsExporting)throw new Exception("Export not started");
                        capture.PerformClick();
                        if(!recorder.Recording)throw new Exception("Start unavailable during export");
                        Console.WriteLine("Started from editor during export");stage=1;
                    }else if(stage==1 && recorder.Duration.TotalSeconds>2 && !IsExporting) {
                        if(!File.Exists(Path.Combine(folder,"export1.mp4")))throw new Exception(status.Text);
                        Console.WriteLine("Export one done, recording active, encoder "+recorder.EncoderLabel);
                        bar.MoveTo(2,2.7);ExportTo(Path.Combine(folder,"export2.mp4"));stage=2;
                    }else if(stage==2 && !IsExporting){
                        if(!File.Exists(Path.Combine(folder,"export2.mp4")))throw new Exception(status.Text);
                        capture.PerformClick();stage=3;
                    }else if(stage==3&&!recorder.Recording){
                        if(recorder.FileSize<800||!File.Exists(recorder.FilePath)||!recorder.FilePath.StartsWith(folder))throw new Exception("no recording");
                        Console.WriteLine("Both exports and capture complete, duration "+recorder.Duration+" drops "+recorder.Dropped);
                        Console.WriteLine(folder);stage=4;Close();
                    }
                };
                ShowDialog();
                return stage==4?0:1;
            }
        }
    }
}

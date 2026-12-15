#if !TEST_PORTABLE
#error FormatTest requires isolated settings. Build with /define:TEST_PORTABLE.
#endif
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace ShadowClip
{
    // Mode 3 exercises the actual recorder, encoder and preview without opening
    // a desktop capture session, game window or microphone.
    internal static class FormatTest
    {
        static int Main(string[] args)
        {
            try {
                string root=args.Length>0?Path.GetFullPath(args[0]):AppDomain.CurrentDomain.BaseDirectory;
                string folder=Path.Combine(root,"formats-"+Guid.NewGuid().ToString("N"));
                Preferences.Save(folder,"");
                Console.WriteLine(folder);
                string settings=Path.Combine(folder,"resolution.ini");
                File.WriteAllText(settings,"1080");
                bool crop;
                var legacy=VideoFormat.Load(settings,out crop);
                if(legacy.Width!=1920 || legacy.Height!=1080 || crop)
                    throw new Exception("Legacy 1080p selection changed");
                var recorder=new Recorder { Mode=3, PreviewEnabled=true };
                int classic=0;
                foreach(var format in VideoFormat.All) {
                    if(!format.IsClassic)continue;
                    Test(recorder,format,classic++%2==0);
                }
                if(classic==0)throw new Exception("No 4:3 formats found");
                Test(recorder,VideoFormat.Find(1280,720),false);
                return 0;
            } catch(Exception e) { Console.Error.WriteLine(e.Message);return 1; }
        }

        static void Test(Recorder r, VideoFormat format, bool fill)
        {
            string settings=Path.Combine(Recorder.Target,"resolution.ini");
            format.Save(settings,fill);
            bool crop;
            r.Format=VideoFormat.Load(settings,out crop);
            r.CropToFill=crop;
            if(r.OutputWidth!=format.Width || r.OutputHeight!=format.Height || r.CropToFill!=fill)
                throw new Exception("Format settings did not round-trip");
            bool preview=false;
            var clock=Stopwatch.StartNew();
            r.Start();
            try {
                r.Format=format.IsClassic?VideoFormat.Find(1280,720):VideoFormat.Find(960,720);
                r.CropToFill=!fill;
                if(r.OutputWidth!=format.Width || r.OutputHeight!=format.Height || r.CropToFill!=fill)
                    throw new Exception("Format changed while recording");
                while(r.Recording && r.Duration.TotalSeconds<1 && clock.Elapsed.TotalSeconds<45) {
                    using(Bitmap image=r.TakePreview()) {
                        if(image!=null) {
                            if(image.Width!=320 || image.Height!=(format.IsClassic?240:180))
                                throw new Exception("Incorrect preview size "+image.Size);
                            if(image.GetPixel(image.Width/2,image.Height/2).ToArgb()!=Color.Black.ToArgb())
                                throw new Exception("Expected a black frame");
                            preview=true;
                        }
                    }
                    Thread.Sleep(10);
                }
            } finally {
                r.Stop();
                while(r.Recording && clock.Elapsed.TotalSeconds<70)Thread.Sleep(20);
            }
            if(r.Error!="")throw new Exception(r.Error);
            if(!preview || r.Recording || r.Duration.TotalSeconds<1 || !File.Exists(r.FilePath))
                throw new Exception("Recording or preview failed for "+format.Width+"x"+format.Height);
            string size=format.Width+"x"+format.Height;
            string ratio=format.IsClassic?"4:3":"16:9";
            string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg.exe");
            string args="-nostdin -hide_banner -nostats -xerror -i \""+r.FilePath+"\" "+
                "-map 0:v:0 -map 0:a:0 -vf blackdetect=d=0.8:pic_th=1:pix_th=0.02 "+
                "-af volumedetect -progress pipe:2 -f null -";
            using(var ffmpeg=Process.Start(new ProcessStartInfo(exe,args) {
                UseShellExecute=false, CreateNoWindow=true, RedirectStandardError=true
            })) {
                string log=ffmpeg.StandardError.ReadToEnd();
                ffmpeg.WaitForExit();
                string video=Regex.Match(log,@"Video: h264[^\r\n]*").Value;
                int frames=(int)Math.Round(r.Duration.TotalSeconds*30);
                if(ffmpeg.ExitCode!=0 || !video.Contains(", "+size+" ") ||
                   (video.Contains(" DAR ") && !video.Contains(" DAR "+ratio+"]")) ||
                   !video.Contains(", 30 fps") || !log.Contains("Audio: aac") ||
                   !log.Contains("black_start:0 ") || !log.Contains("max_volume: -91.0 dB") ||
                   !Regex.IsMatch(log,@"(?m)^frame="+frames+@"\r?$") || !log.Contains("progress=end"))
                    throw new Exception("FFmpeg verification failed at "+size+Environment.NewLine+log);
                Console.WriteLine("{0} {1} {2} {3} frames, {4} late, preview OK",size,ratio,
                    r.EncoderLabel,frames,r.Dropped);
            }
        }
    }
}

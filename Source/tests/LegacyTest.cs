#if !CAPTURE_FIXTURE
#error The test requires CAPTURE_FIXTURE so only its own synthetic windows are captured.
#endif
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using ShadowClip;

class LegacyTest {
    static int Width=1280;
    const int Height=720;
    static int Colour(byte[] frame) {
        // The middle of the frame should contain one of the two RGB colours
        // presented by LegacyFixture, converted to limited-range BT.709 NV12.
        int centre=(Height/2)*Width+Width/2;
        int chroma=Width*Height+(Height/4)*Width+Width/2;
        int y=frame[centre],u=frame[chroma],v=frame[chroma+1];
        if(Math.Abs(y-94)<=12 && Math.Abs(u-184)<=12 && Math.Abs(v-95)<=12)return 1;
        if(Math.Abs(y-158)<=12 && Math.Abs(u-69)<=12 && Math.Abs(v-161)<=12)return 2;
        return 0;
    }
    static void Check(bool success,string message) {
        if(!success)throw new InvalidOperationException(message);
    }
    static void Round(VideoCapture capture,byte[] frame,string args,bool? crop=null) {
        string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ClipFixture.exe");
        var start=new ProcessStartInfo(exe,args){UseShellExecute=false,RedirectStandardError=true};
        using(var fixture=Process.Start(start)){
            var elapsed=Stopwatch.StartNew();
            int blue=0,orange=0,previous=0,transitions=0;
            while(!fixture.HasExited && elapsed.ElapsedMilliseconds<8000) {
                if(capture.Read(frame,6)){
                    Check(capture.GamePid==fixture.Id,"Unexpected target PID");
                    int colour=Colour(frame);
                    if(colour!=0){
                        if(crop.HasValue){
                            int edge=frame[Width*(Height/16)+Width/2];
                            int expected=crop.Value?frame[Width*(Height/2)+Width/2]:16;
                            Check(Math.Abs(edge-expected)<3,"Unexpected top edge for 4:3 crop="+crop);
                        }
                        if(colour==1)blue++;else orange++;
                        if(previous!=0 && previous!=colour)transitions++;
                        previous=colour;
                    }
                }
                Thread.Sleep(33);
            }
            Check(fixture.HasExited,"Fixture timeout");
            Check(fixture.ExitCode==0,"Direct3D startup or rendering failed. "+fixture.StandardError.ReadToEnd());
            Console.WriteLine("D3D{0} PID {1}: blue={2}, orange={3}, changes={4}",args,fixture.Id,blue,orange,transitions);
            Check(blue>=4 && orange>=4 && transitions>=1,"Missing or frozen Direct3D frames. "+capture.Status);
        }
        Check(!capture.Read(frame,6) && capture.GamePid==0,"Target still active after exit");
        for(int i=0;i<frame.Length;i++)
            Check(frame[i]==(i<Width*Height?16:128),"Expected black after exit");
    }
    static int Main(){
        try {
            Check(Process.GetProcessesByName("ClipFixture").Length==0,"Another fixture is running");
            byte[] frame=new byte[Width*Height*3/2];
            using(var capture=new VideoCapture()){
                capture.Warmup();
                foreach(string args in new[]{"9","10","9 borderless","10 borderless"})
                    Round(capture,frame,args);
            }
            Width=960;
            frame=new byte[Width*Height*3/2];
            foreach(bool crop in new[]{false,true}) {
                using(var capture=new VideoCapture(VideoFormat.Find(Width,Height),crop)){
                    capture.Warmup();
                    Round(capture,frame,crop?"10 borderless wide":"9 borderless wide",crop);
                    Console.WriteLine("4:3 {0}, feature level 0x{1:X}, WARP={2}",crop?"fill":"fit",capture.FeatureLevel,capture.SoftwareDevice);
                }
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
    }
}

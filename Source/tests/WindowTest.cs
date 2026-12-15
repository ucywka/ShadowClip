using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using ShadowClip;

// Exercise the real picker backend and the same WGC session owner throughout.
// Only our own synthetic windows are passed to VideoCapture. No audio or file recording.
class WindowTest
{
    const int Width=1280, Height=720;
    static void Check(bool ok,string reason) {if(!ok)throw new InvalidOperationException(reason);}

    sealed class Fixture : IDisposable
    {
        readonly EventWaitHandle stop;
        readonly Process process;
        public Fixture(string id) {
            string channel=@"Local\ShadowClipFixture-"+Guid.NewGuid().ToString("N");
            stop=new EventWaitHandle(false,EventResetMode.ManualReset,channel);
            string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"WindowFixture.exe");
            process=Process.Start(new ProcessStartInfo(exe,id+" "+channel){UseShellExecute=false});
        }
        public WindowTarget Select() {
            var clock=Stopwatch.StartNew();
            while(!process.HasExited && clock.ElapsedMilliseconds<4000) {
                var match=WindowTarget.ListWindows().Find(w=>w.Pid==process.Id);
                if(match!=null && match.IsCurrent())return match;
                Thread.Sleep(50);
            }
            throw new InvalidOperationException("Test window was not listed");
        }
        public void Close() {
            stop.Set();
            Check(process.WaitForExit(3000)&&process.ExitCode==0,"Test window did not close normally");
        }
        public void Dispose() {
            try {if(!process.HasExited)Close();}
            finally {process.Dispose();stop.Dispose();}
        }
    }

    static void Expect(VideoCapture capture,byte[] frame,WindowTarget selected,int expectedY,int restartedPid=0) {
        var clock=Stopwatch.StartNew();
        int samples=0;
        while(clock.ElapsedMilliseconds<3500 && samples<5) {
            if(capture.Read(frame,6,selected)) {
                Check(capture.GamePid==(restartedPid==0?selected.Pid:restartedPid),"Unexpected process after selection");
                Check(Math.Abs(frame[Width*(Height/2)+Width/2]-expectedY)<16,"Wrong window colour");
                samples++;
            }
            Thread.Sleep(33);
        }
        Check(samples==5,"Selected window produced no stable image");
    }

    static int Main() {
        string settings=Path.Combine(Path.GetTempPath(),"ShadowClip-"+Guid.NewGuid().ToString("N")+".ini");
        try {
            using(var capture=new VideoCapture())
            // Start the non-selected sibling later. Its age alone cannot rule
            // it out as a new instance when B closes.
            using(var second=new Fixture("B"))
            using(var first=new Fixture("A")) {
                var a=first.Select();
                var b=second.Select();
                Check(a.Pid!=b.Pid && a.Handle!=b.Handle && a.Exe==b.Exe,"Expected two windows of one executable");
                var frame=new byte[Width*Height*3/2];
                Expect(capture,frame,a,109);
                Expect(capture,frame,b,191);
                b.Save(settings);
                var restored=WindowTarget.Load(settings).Reconnect();
                Check(restored!=null && restored.Handle==b.Handle && restored.Pid==b.Pid,"Wrong selection after reload");
                Console.WriteLine("A -> B and selection reload OK");
                second.Close();
                Check(a.IsCurrent() && !b.IsCurrent(),"Unexpected fixture lifecycle");
                // Span multiple reconnect attempts with the sibling process still alive.
                var elapsed=Stopwatch.StartNew();
                do {
                    Check(!capture.Read(frame,6,b)&&capture.GamePid==0,"Unexpected source after closing B");
                    for(int i=0;i<frame.Length;i++)
                        Check(frame[i]==(i<Width*Height?16:128),"Non-black NV12 output after closing B");
                    Thread.Sleep(33);
                } while(elapsed.ElapsedMilliseconds<1500);
                Check(b.Reconnect()==null && WindowTarget.Load(settings).Reconnect()==null,"Sibling selected implicitly");
                Expect(capture,frame,a,109);
                Console.WriteLine("B closed -> exact black, PID 0 -> explicit A OK");
                using(var replacement=new Fixture("B")) {
                    var fresh=replacement.Select();
                    var match=WindowTarget.Load(settings).Reconnect();
                    Check(match!=null && match.Handle==fresh.Handle && match.Pid==fresh.Pid,"Missing matching restart");
                    Expect(capture,frame,b,191,fresh.Pid);
                    Check(capture.GamePid==fresh.Pid,"Wrong PID after restart");
                    Console.WriteLine("Matching B restart OK");
                }
            }
            return 0;
        } catch(Exception e) {Console.Error.WriteLine(e.Message);return 1;}
        finally {if(File.Exists(settings))File.Delete(settings);}
    }
}

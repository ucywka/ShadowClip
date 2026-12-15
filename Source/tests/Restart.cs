using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using ShadowClip;
class Restart {
    static void Check(bool test) { if(!test) throw new Exception("Unexpected capture"); }
    // Test only the session property here. Windows may not paint an offscreen
    // window, so keep the visible colour checks in the standard restart test.
    static void CheckBorder(VideoCapture capture,byte[] frame,int mode){
        bool active=mode!=3&&mode!=4;
        bool valid=false;
        for(int i=0;i<45;i++){
            valid=capture.Read(frame,mode);
            if(!active || (valid&&capture.BorderRequired.HasValue))break;
            Thread.Sleep(30);
        }
        Console.WriteLine("mode={0} valid={1} IsBorderRequired={2} {3}",mode,valid,capture.BorderRequired,capture.Status);
        Check(active? valid&&capture.BorderRequired==false : !valid&&!capture.BorderRequired.HasValue);
    }
    static void Main(string[] args){
       byte[] frame=new byte[1280*720*3/2];
       using(var capture=new VideoCapture()){
         capture.Warmup();
         bool checkBorder=Array.IndexOf(args,"--check-border")>=0;
         int first=0;
         for(int round=0;round<2;round++){
            string options=(round==0?"":"borderless ")+(checkBorder?"offscreen":"");
            using(var fixture=Process.Start(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ClipFixture.exe"),options)){
              if(checkBorder){
                 Check(fixture.WaitForInputIdle(1500));
                 CheckBorder(capture,frame,round==0?1:5);
                 CheckBorder(capture,frame,round==0?2:6);
                 Check(capture.GamePid==fixture.Id);
                 Check(fixture.WaitForExit(4500));
              } else {
                 int valid=0;
                 while(!fixture.HasExited) {
                    if(capture.Read(frame,6)) {
                        Check(capture.GamePid==fixture.Id);
                        int y=frame[360*1280+640];
                        Check(round==0?y>80 && y<145:y>165 && y<230); valid++;
                    }
                    Thread.Sleep(33);
                 }
                 Console.WriteLine("round {0} valid samples {1}",round,valid); Check(valid>10);
              }
              Check(fixture.Id!=first); first=fixture.Id;
            }
            Thread.Sleep(100);
            Check(!capture.Read(frame,6) && capture.GamePid==0);
            for (int i=0;i<frame.Length;i++) Check(frame[i]==(i<1280*720?16:128));
            Console.WriteLine("Target absent: exact black. No screen fallback.");
            if(checkBorder)CheckBorder(capture,frame,round==0?3:4);
         }
       }
    }
}

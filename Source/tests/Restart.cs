using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using ShadowClip;
class Restart {
    static void Check(bool test) { if(!test) throw new Exception("Unexpected capture"); }
    static void Main(){
       byte[] frame=new byte[1280*720*3/2];
       using(var capture=new VideoCapture()){
         capture.Warmup();
         int first=0;
         for(int round=0;round<2;round++){
            using(var fixture=Process.Start(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ClipFixture.exe"), round==0?"":"borderless")){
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
              Check(fixture.Id!=first); first=fixture.Id;
            }
            Thread.Sleep(100);
            Check(!capture.Read(frame,6) && capture.GamePid==0);
            for (int i=0;i<frame.Length;i++) Check(frame[i]==(i<1280*720?16:128));
            Console.WriteLine("Target absent: exact black. No screen fallback.");
         }
       }
    }
}

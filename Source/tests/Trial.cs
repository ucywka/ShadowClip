using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using ShadowClip;
class Trial {
 public static void Main(string[] args) {
    var r=new Recorder();
    r.Mode=args[0][0]-48;
    if(args.Length>3){
       int height=int.Parse(args[3]);
       r.Format=VideoFormat.Find(args.Length>4?int.Parse(args[4]):height*16/9,height);
    }
    r.PreviewEnabled=args.Length>2;
    var dt=int.Parse(args[1]);
    r.Start();
    var t=Stopwatch.StartNew();
    string status="";
    Console.WriteLine("trial pid "+Process.GetCurrentProcess().Id);
    foreach(var ch in args[0]) {
       var prev=r.Duration.TotalSeconds;
       r.Mode=ch-48;
       Console.WriteLine("mode "+r.Mode+" t="+prev.ToString("F3"));
       while(r.Recording && r.Duration.TotalSeconds<prev+dt && t.Elapsed.TotalSeconds<180) {
          if(status!=r.Status){status=r.Status;Console.WriteLine("  "+r.Duration+" "+status);}
          Thread.Sleep(7);
       }
       if(!r.Recording)break;
       Console.WriteLine("  elapsed "+t.Elapsed+" drops "+r.Dropped+" bytes "+r.FileSize);
    }
    r.Stop();
    while(r.Recording) Thread.Sleep(30);
    Console.WriteLine("duration "+r.Duration+" elapsed "+t.Elapsed+" drops "+r.Dropped+" bytes "+r.FileSize+" error "+r.Error);
    Console.WriteLine(r.FilePath);
    if(r.Error!="") Environment.ExitCode=1;
 }
}

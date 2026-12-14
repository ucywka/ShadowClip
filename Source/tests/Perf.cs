using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;
using System.Globalization;
class Perf {
 [DllImport("pdh.dll",CharSet=CharSet.Unicode)]static extern uint PdhOpenQuery(string s,IntPtr z,out IntPtr q);
 [DllImport("pdh.dll",CharSet=CharSet.Unicode)]static extern uint PdhAddEnglishCounter(IntPtr q,string path,IntPtr z,out IntPtr c);
 [DllImport("pdh.dll")]static extern uint PdhCollectQueryData(IntPtr q);
 [DllImport("pdh.dll",CharSet=CharSet.Unicode)]static extern uint PdhGetFormattedCounterArray(IntPtr c,uint fmt,ref uint size,out uint count,IntPtr buf);
 static double Sum(IntPtr c,string pattern,int[] ids){
    uint bytes=0,count;
    PdhGetFormattedCounterArray(c,0x200,ref bytes,out count,IntPtr.Zero);
    if(bytes==0)return -1;
    var b=Marshal.AllocHGlobal((int)bytes);
    try {
       if(PdhGetFormattedCounterArray(c,0x200,ref bytes,out count,b)!=0)return -2;
       double total=0;
       for(int i=0;i<count;i++){
          var name=Marshal.PtrToStringUni(Marshal.ReadIntPtr(b,24*i));
          if(name.Contains(pattern) && ids.Any(id=>name.StartsWith("pid_"+id+"_")))total+=BitConverter.Int64BitsToDouble(Marshal.ReadInt64(b,24*i+16));
       }
       return total;
    }finally{Marshal.FreeHGlobal(b);}
 }
 static void Main(string[] args) {
    Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
    var ps=args.Skip(1).SelectMany(name=>Process.GetProcessesByName(name)).ToArray();
    int[] ids=ps.Select(p=>p.Id).ToArray();
    if(ids.Length==0)return;
    IntPtr q,c,d;
    PdhOpenQuery(null,IntPtr.Zero,out q);
    PdhAddEnglishCounter(q,@"\GPU Engine(*)\Utilization Percentage",IntPtr.Zero,out c);
    PdhAddEnglishCounter(q,@"\GPU Process Memory(*)\Dedicated Usage",IntPtr.Zero,out d);
    PdhCollectQueryData(q);
    Console.WriteLine("pid "+String.Join(",",ids));
    Console.WriteLine("s CPU% RAM_MiB 3D% Enc% Copy% VRAM_MiB");
    var sw=Stopwatch.StartNew();
    double prev=ps.Sum(p=>p.TotalProcessorTime.TotalSeconds),dt=0;
    for(int i=0;i<int.Parse(args[0]);i++){
       Thread.Sleep(1000);
       PdhCollectQueryData(q);
       foreach(var p in ps)p.Refresh();
       double t=sw.Elapsed.TotalSeconds, cpu=ps.Sum(p=>p.TotalProcessorTime.TotalSeconds);
       Console.WriteLine("{0:F2} {1:F3} {2:F1} {3:F2} {4:F2} {5:F2} {6:F1}",t,100*(cpu-prev)/(t-dt)/Environment.ProcessorCount,ps.Sum(p=>p.WorkingSet64)/1048576.0,Sum(c,"engtype_3D",ids),Sum(c,"engtype_VideoEncode",ids),Sum(c,"engtype_Copy",ids),Sum(d,"",ids)/1048576);
       prev=cpu; dt=t;
    }
 }
}

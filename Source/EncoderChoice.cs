using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace ShadowClip
{
    // Test the actual driver path with synthetic frames. A codec appearing in
    // FFmpeg's encoder list says nothing about drivers or free hardware sessions.
    internal static class EncoderChoice
    {
        private static readonly string[] Order =
            { "h264_nvenc", "h264_qsv", "h264_amf", "libopenh264", "h264_mf" };
        private static readonly Dictionary<string,string> cache = new Dictionary<string,string>();
        private static int exports;
        internal static volatile bool Recording;
        internal static void BeginExport() { Interlocked.Increment(ref exports); }
        internal static void EndExport() { Interlocked.Decrement(ref exports); }
        internal static void Invalidate() { lock(cache) cache.Clear(); }
        internal static string Label(string id)
        {
            switch(id)
            {
                case "h264_nvenc": return "NVENC";
                case "h264_qsv": return "Intel QSV";
                case "h264_amf": return "AMD AMF";
                case "libopenh264": return "OpenH264";
                case "h264_mf": return "Windows MF";
                default: return "Авто";
            }
        }
        internal static string InputArgs(string id)
        {
            return id=="h264_nvenc" ? " -init_hw_device d3d11va=dx:0 -filter_hw_device dx " : " ";
        }
        private static string EncodeArgs(string id, bool export)
        {
            switch(id)
            {
                case "h264_nvenc":
                    return " -c:v h264_nvenc -preset p5 -tune hq -profile:v high -rc constqp -qp 19 " +
                        (export ? "-pix_fmt yuv420p " : "-bf 2 -multipass qres -spatial-aq 1 -rc-lookahead 0 -surfaces 12 -delay 4 ");
                case "h264_qsv":
                    return " -c:v h264_qsv -pix_fmt nv12 -preset medium -global_quality 20 -look_ahead 0 ";
                case "h264_amf":
                    return " -c:v h264_amf -pix_fmt nv12 -quality balanced -rc cqp -qp_i 18 -qp_p 20 -qp_b 22 ";
                case "libopenh264":
                    return " -c:v libopenh264 -profile:v high -pix_fmt yuv420p -rc_mode quality -b:v 12M -threads:v " +
                        (export ? "2 " : "3 ");
                case "h264_mf":
                    return " -c:v h264_mf -pix_fmt nv12 -hw_encoding 0 -b:v 12M ";
                default: throw new InvalidDataException("Неизвестный видеокодировщик.");
            }
        }
        internal static string VideoArgs(string id)
        {
            return " -vf setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709" +
                (id=="h264_nvenc" ? ",hwupload" : "") + EncodeArgs(id,false) + "-g 60 ";
        }
        internal static string ExportArgs(string id, string timing="setpts=PTS-STARTPTS")
        {
            return " -vf "+timing+",pad=ceil(iw/2)*2:ceil(ih/2)*2" + EncodeArgs(id,true);
        }
        internal static string Select(bool export) { return Select(export,1280,720); }
        internal static string Select(bool export,int width,int height)
        {
            return Choose(export,width,height,false,null);
        }
        internal static string SoftwareExport(string skip)
        {
            return Choose(true,1280,720,true,skip);
        }
        private static string Choose(bool export,int width,int height,bool software,string skip)
        {
            string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg.exe");
            if(!File.Exists(exe)) throw new FileNotFoundException("Поместите ffmpeg.exe рядом с ShadowClip.exe.");
            // Reserve the recording encoder while editing. If an export started
            // earlier, re-probe instead of relying on a cached free session.
            if(export && Recording)software=true;
            bool cacheable=!software && (export ? !Recording : Volatile.Read(ref exports)==0);
            string key=(export?"edit":"rec")+width+"x"+height;
            string cached;
            if(cacheable)lock(cache)if(cache.TryGetValue(key,out cached))return cached;
            foreach(string id in Order)
            {
                if(id==skip)continue;
                bool hardware=id!="libopenh264" && id!="h264_mf";
                if(hardware && (software || (export && Recording)))continue;
                if(!Probe(exe,id,export,width,height))continue;
                if(export && Recording && hardware)continue;
                if(cacheable && (export ? !Recording : Volatile.Read(ref exports)==0))
                    lock(cache)cache[key]=id;
                return id;
            }
            throw new InvalidDataException("Нет доступного кодировщика H.264. Проверьте драйверы и комплектный ffmpeg.exe.");
        }
        private static bool Probe(string exe,string id,bool export,int width,int height)
        {
            string args="-hide_banner -nostdin -loglevel error" + (export?" ":InputArgs(id)) +
                "-filter_threads 1 -f lavfi -i color=black:s="+width+"x"+height+
                ":r=30,format=nv12 -frames:v 3" + (export?ExportArgs(id):VideoArgs(id)) + "-f null -";
            using(var p=new Process())
            {
                p.StartInfo=new ProcessStartInfo(exe,args) {
                    UseShellExecute=false, CreateNoWindow=true, RedirectStandardError=true };
                p.ErrorDataReceived+=delegate { };
                try
                {
                    p.Start();
                    p.BeginErrorReadLine();
                    if(p.WaitForExit(5500))return p.ExitCode==0;
                }
                catch { }
                finally { try { if(!p.HasExited)p.Kill(); } catch { } }
                return false;
            }
        }
    }
}

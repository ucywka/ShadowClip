using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using P=System.IntPtr;

namespace ShadowClip
{
    internal sealed class WindowTarget
    {
#if CAPTURE_FIXTURE
        const string DefaultExe="ClipFixture.exe";
#else
        const string DefaultExe="gmod.exe";
#endif
        public static readonly WindowTarget Default=new WindowTarget {
            Exe=DefaultExe,Title="Garry’s Mod",IsDefault=true
        };
        public string Title {get; private set;}
        public string Exe {get; private set;}
        public P Handle {get; private set;}
        public int Pid {get; private set;}
        public bool IsDefault {get; private set;}
        public bool IsMinimized {get{return Handle!=P.Zero&&IsIconic(Handle);}}

        private int thread;
        private long created;
        private string imageHash,titleHash;
        private bool ambiguous;
        private WindowTarget() {}
        public override string ToString(){return String.IsNullOrEmpty(Exe)||Title==Exe?Title:Exe+"  ·  "+Title;}

        delegate bool EnumProc(P hwnd,P arg);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback,P arg);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(P hwnd,out int pid);
        [DllImport("user32.dll")] static extern bool IsIconic(P hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(P hwnd);
        [DllImport("user32.dll")] static extern P GetDesktopWindow();
        [DllImport("user32.dll")] static extern P GetShellWindow();
        [DllImport("user32.dll")] static extern P GetWindowLongPtrW(P hwnd,int index);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(P hwnd,StringBuilder text,int n);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(P hwnd,StringBuilder text,int n);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(P hwnd,int attribute,out int value,int size);
        [DllImport("kernel32.dll")] static extern int GetCurrentProcessId();
        [DllImport("kernel32.dll")] static extern P OpenProcess(int access,bool inherit,int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(P handle);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(P process,int flags,StringBuilder name,ref int length);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(P process,out long creation,out long exit,out long kernel,out long user);

        static string Hash(string value) {
            using(var sha=SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
        }
        static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        static bool IsCloaked(P window) {
            int flags;
            return DwmGetWindowAttribute(window,14,out flags,4)>=0 && flags!=0; // DWMWA_CLOAKED
        }
        // Only this cheap HWND check runs on the normal frame path. Query the
        // process creation time and image when enumerating or restoring a target.
        public bool IsCurrent() {
            int pid;
            return Handle!=P.Zero && GetWindowThreadProcessId(Handle,out pid)==thread &&
                pid==Pid && IsWindowVisible(Handle);
        }
        static bool Identify(int pid,out long start,out string image) {
            start=0;image="";
            P process=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if(process==P.Zero)return false;
            try {
                long exit,kernel,user;
                if(!GetProcessTimes(process,out start,out exit,out kernel,out user)||exit!=0)return false;
                var name=new StringBuilder(1024);
                int n=name.Capacity;
                if(!QueryFullProcessImageName(process,0,name,ref n)||n==0)return false;
                image=name.ToString();
                return true;
            } finally {CloseHandle(process);}
        }

        public static List<WindowTarget> ListWindows() {return Enumerate(null);}
        static List<WindowTarget> Enumerate(string executable) {
            var results=new List<WindowTarget>();
            int self=GetCurrentProcessId();
            P desktop=GetDesktopWindow(),shell=GetShellWindow();
            var text=new StringBuilder(1024);
            bool complete=EnumWindows(delegate(P hwnd,P arg) {
                try {
                    if(hwnd==desktop || hwnd==shell || !IsWindowVisible(hwnd) ||
                       (GetWindowLongPtrW(hwnd,-20).ToInt64()&0x80)!=0)return true;
                    int pid;
                    int tid=GetWindowThreadProcessId(hwnd,out pid);
                    if(tid==0 || pid==self)return true;
                    // A retry only needs titles from the selected application.
                    long start;string image;
                    if(!Identify(pid,out start,out image))return true;
                    string exe=Path.GetFileName(image);
                    if(String.IsNullOrEmpty(exe) || (executable!=null&&!Same(executable,exe)))return true;
                    if(IsCloaked(hwnd) || GetClassName(hwnd,text,text.Capacity)==0)return true;
                    switch(text.ToString()){
                        case "Progman":case "WorkerW":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":return true;
                    }
                    if(GetWindowText(hwnd,text,text.Capacity)==0)return true;
                    string title=text.ToString().Replace('\r',' ').Replace('\n',' ').Trim();
                    if(title.Length==0)return true;
                    var window=new WindowTarget {Title=title,Exe=exe,Pid=pid,Handle=hwnd,thread=tid,created=start,
                        imageHash=Hash(image.ToUpperInvariant()),titleHash=Hash(title)};
                    if(window.IsCurrent())results.Add(window);
                } catch(Exception) {
                    // Do not propagate an exception through the native callback.
                    // An uninspectable window cannot be a capture target.
                }
                return true;
            },P.Zero);
            if(!complete)results.Clear();
            // If two windows look identical, a later exit of one must not
            // silently make the surviving sibling a valid replacement.
            foreach(var a in results)foreach(var b in results)
                if(a!=b && a.imageHash==b.imageHash && (a.titleHash==b.titleHash || Same(a.Exe,DefaultExe)))
                    a.ambiguous=true;
            return results;
        }

        public WindowTarget Reconnect() {
            if(IsCurrent())return this;
            if(String.IsNullOrEmpty(Exe) || ambiguous)return null;
            var windows=Enumerate(Exe);
            WindowTarget match=null;
            foreach(var w in windows) {
                if(imageHash!=null && imageHash!=w.imageHash)continue;
                // A missing HWND is never replaced with another window in the
                // original process. A replacement must be a new instance.
                if(w.created<=created)continue;
                if(!Same(Exe,DefaultExe) && titleHash!=w.titleHash)continue;
                if(match!=null)return null;
                match=w;
            }
            if(match!=null && Pid!=0) {
                long start;string image;
                if(Identify(Pid,out start,out image)&&start==created)return null;
            }
            return match;
        }

        // Save fingerprints, not document titles or absolute executable paths.
        public void Save(string path) {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            if(IsDefault){File.WriteAllText(path,"default");return;}
            if(String.IsNullOrEmpty(Exe))throw new InvalidOperationException("Выберите окно.");
            File.WriteAllLines(path,new[]{"1",Exe,imageHash,titleHash,Pid.ToString(),created.ToString(),
                Handle.ToInt64().ToString(),thread.ToString(),ambiguous?"1":"0"});
        }
        public static WindowTarget Load(string path) {
            try {
                if(!File.Exists(path))return Default;
                string[] s=File.ReadAllLines(path);
                if(s.Length==1&&s[0]=="default")return Default;
                if(s.Length!=9 || s[0]!="1" || String.IsNullOrWhiteSpace(s[1]) || Path.GetFileName(s[1])!=s[1] ||
                    Convert.FromBase64String(s[2]).Length!=32 || Convert.FromBase64String(s[3]).Length!=32)
                    throw new FormatException();
                var saved=new WindowTarget {Exe=s[1],Title=s[1],imageHash=s[2],titleHash=s[3],
                    Pid=int.Parse(s[4]),created=long.Parse(s[5]),ambiguous=s[8]!="0"};
                P hwnd=new P(long.Parse(s[6]));
                int tid=int.Parse(s[7]);
                foreach(var w in Enumerate(saved.Exe))
                    if(w.Handle==hwnd && w.Pid==saved.Pid && w.thread==tid &&
                        w.created==saved.created && w.imageHash==saved.imageHash) {
                        w.ambiguous|=saved.ambiguous;
                        return w;
                    }
                return saved.Reconnect()??saved;
            } catch(Exception) {
                // Never fall back to another program if the selection is corrupt.
                return new WindowTarget {Title="Выберите окно",Exe=""};
            }
        }
    }
}

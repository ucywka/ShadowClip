using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyProduct("ShadowClip")]
[assembly: System.Reflection.AssemblyFileVersion("1.3.0.0")]

namespace ShadowClip
{
    internal sealed class Recorder
    {
        internal static string Target {get{return Preferences.Folder;}}
        private volatile string encoderLabel="Авто";
        public string EncoderLabel {get{return encoderLabel;}}
        public string LastCompleted {get; private set;}
        private volatile WindowTarget windowSource=WindowTarget.Default,connected;
        public WindowTarget WindowSource {
            get {return windowSource;}
            set {
                if(value==null)throw new ArgumentNullException("value");
                windowSource=value;connected=null;
                if(mode==2||mode==6)DropPreview();
            }
        }
        public WindowTarget ConnectedWindow {get{return connected;}}
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint n);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint n);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        private volatile int voiceKey=(int)PushToTalk.Default;
        internal Keys VoiceKey {
            get {return (Keys)voiceKey;}
            set {if(PushToTalk.IsValid(value))voiceKey=(int)value;}
        }
        private bool VoiceHeld {get{return GetAsyncKeyState(voiceKey)<0;}}
        private volatile int mode=1, missed;
        private VideoFormat format=VideoFormat.All[0];
        private bool cropToFill;
        internal VideoFormat Format {
            get {return format;}
            set {if(!running&&value!=null)format=value;}
        }
        internal bool CropToFill {get{return cropToFill;}set{if(!running)cropToFill=value;}}
        public int OutputHeight {get{return format.Height;}}
        public int OutputWidth {get{return format.Width;}}
        private volatile bool running, stop, preview;
        private volatile string status="", error="", path="";
        private long bytes, frames;
        private Bitmap thumb;
        public int Mode { get { return mode; } set { if(value>=1 && value<=6) mode=value; } }
        public bool PreviewEnabled { get { return preview; } set { preview=value; if(!value) DropPreview(); } }
        public Bitmap TakePreview() { return Interlocked.Exchange(ref thumb,null); }
        void DropPreview() { var b=TakePreview(); if(b!=null)b.Dispose(); }
        public bool Recording { get {return running;} }
        public bool Stopping { get {return stop && running;} }
        public bool MicActive { get { int m=mode; return running && !stop && (m==1 || m==4 || (m==2 && VoiceHeld)); } }
        public TimeSpan Duration { get { return TimeSpan.FromSeconds(Interlocked.Read(ref frames)/30.0); } }
        public long FileSize { get {return Interlocked.Read(ref bytes);} }
        public long FreeBytes { get {return Preferences.Space(Target);} }
        public int Dropped { get {return missed;} }
        public string Status { get {return status;} }
        public string Error { get {return error;} }
        public string FilePath { get {return path;} }
        public void Start()
        {
            if(running) return;
            error=""; status="Подготовка записи…"; stop=false; frames=bytes=0; missed=0; path="";
            encoderLabel="Авто";connected=null;running=true;EncoderChoice.Recording=true;
            var thread=new Thread(Record) {Name="ShadowClip", IsBackground=false};
            thread.SetApartmentState(ApartmentState.MTA);
            try {thread.Start();}catch {running=false;EncoderChoice.Recording=false;throw;}
        }
        public void Stop() {stop=true;}
        void Publish(byte[] pixels,VideoCapture video)
        {
            var b=new Bitmap(320,format.PreviewHeight,PixelFormat.Format32bppRgb);
            var data=b.LockBits(new Rectangle(0,0,b.Width,b.Height), ImageLockMode.WriteOnly,b.PixelFormat);
            try { video.Thumbnail(pixels,data.Scan0,data.Stride); }
            finally { b.UnlockBits(data); }
            var old=Interlocked.Exchange(ref thumb,b); if(old!=null)old.Dispose();
        }
        private void UpdateBytes() {try { bytes=new FileInfo(path).Length; } catch(IOException){} }
        private void Record()
        {
            bool fine=timeBeginPeriod(1)==0;
            try {
                Directory.CreateDirectory(Target);
                if(FreeBytes<134217728) throw new IOException("Для записи нужно не менее 128 МБ. Проверьте папку и свободное место.");
                path=Path.Combine(Target,"ShadowClip_"+DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss_fff")+".mp4");
                int h=OutputHeight,w=OutputWidth;
                var pixels=new byte[w*h*3/2];
                var pcm=new byte[6400];
                string codec=EncoderChoice.Select(false,w,h);
                encoderLabel=EncoderChoice.Label(codec);
                using(var encoder=new Muxer(path,w,h,codec)) {
                  using(var video=new VideoCapture(format,cropToFill))
                  using(var audio=new SoundCapture(Preferences.Microphone)) {
                    // Finish potentially expensive D3D setup before measuring the recording.
                    int warm=mode;
                    if(warm==3 || warm==4) video.Warmup();
                    else {
                        for(int i=0;i<20 && !stop;i++) {
                            bool ok=video.Read(pixels,warm,windowSource);
                            audio.Read(pcm,warm,video.GamePid,false);
                            if(ok || mode!=warm || video.GamePid==0 && (warm==2 || warm==6)) break;
                            Thread.Sleep(10);
                        }
                    }
                    var clock=Stopwatch.StartNew();
                    long n=0;
                    int prev=0;
                    WindowTarget previousWindow=null;
                    while(!stop || n==0) {
                        // One clock and one fixed packet pair for every 1/30 s.
                        // A late tick duplicates the last image instead of shortening the file.
                        long now=clock.ElapsedTicks;
                        long delay=n*Stopwatch.Frequency/30-now;
                        if(delay>0){ Thread.Sleep(Math.Max(1,(int)(delay*1000/Stopwatch.Frequency))); continue; }
                        long due=now*30/Stopwatch.Frequency;
                        if(due-n>150) throw new IOException("Задержка записи более 5 секунд. Проверьте нагрузку и диск.");
                        int m=mode;
                        bool windowMode=m==2||m==6;
                        WindowTarget target=windowSource;
                        bool late=due>n;
                        if(late) missed++;
                        if(!late || prev!=m || (windowMode && (previousWindow!=target ||
                           (video.CurrentWindow!=null && !video.CurrentWindow.IsCurrent())))) {
                            video.Read(pixels,m,target);
                            prev=m;previousWindow=target;
                        }
                        connected=video.CurrentWindow;
                        audio.Read(pcm,m,video.GamePid,m==2 && VoiceHeld);
                        // A change during a blocking acquisition must never leak the old mode.
                        if(mode!=m || (windowMode && windowSource!=target)) {
                            video.SetBlack(pixels);Array.Clear(pcm,0,pcm.Length);prev=0;connected=null;
                        }
                        status=String.IsNullOrEmpty(video.Status)?audio.Status:video.Status;
                        if(video.SoftwareDevice && String.IsNullOrEmpty(status) && m!=3 && m!=4)
                            status="Windows обрабатывает кадры на процессоре (WARP). При пропусках снизьте разрешение.";
                        encoder.Write(pixels,pcm);
                        if(preview && n%5==0 && mode==m && (!windowMode||windowSource==target)) Publish(pixels,video);
                        if(n%15==0) {
                            UpdateBytes();
                            if(FreeBytes<67108864) { error="Запись остановлена. Осталось менее 64 МБ."; stop=true; }
                        }
                        frames=++n;
                    }
                  }
                    encoder.Finish();
                }
                UpdateBytes();
                if(bytes<800) throw new IOException("Не удалось сохранить файл. Проверьте журнал.");
                LastCompleted=path;
            } catch(Exception ex) {
                error=ex.Message;
                Log(ex.ToString());
                UpdateBytes();
            } finally {
                if(fine) timeEndPeriod(1);
                DropPreview(); connected=null;status=""; EncoderChoice.Recording=false; running=false;
            }
        }
        internal static void Log(string text)
        {
            try {
                string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ShadowClip");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir,"recorder.log"),DateTime.Now+" "+text+Environment.NewLine);
            } catch{}
        }
    }

    // Only the video is sent through stdin. The second pipe is local, random,
    // short-lived and carries 48 kHz stereo. No network sockets or media cache.
    internal sealed class Muxer : IDisposable
    {
        readonly Process enc=new Process();
        readonly BlockingCollection<byte[]> queue=new BlockingCollection<byte[]>(64);
        readonly ConcurrentQueue<byte[]> pool=new ConcurrentQueue<byte[]>();
        // A short bounded queue isolates frame pacing from the first NVENC upload.
        readonly BlockingCollection<byte[]> images=new BlockingCollection<byte[]>(10);
        readonly ConcurrentQueue<byte[]> freeFrames=new ConcurrentQueue<byte[]>();
        Thread imageWriter;
        NamedPipeServerStream sound;
        Thread writer;
        volatile bool failed;
        readonly StringBuilder messages=new StringBuilder();
        Stream input;
        System.Threading.Timer guard;
        int pulse;
        public Muxer(string path,int width,int height,string codec)
        {
            string key="ShadowClip-"+Guid.NewGuid().ToString("N");
            try {
                sound=new NamedPipeServerStream(key,PipeDirection.Out,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,4096,65536);
                string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg.exe");
                if(!File.Exists(exe)) throw new FileNotFoundException("Поместите ffmpeg.exe рядом с ShadowClip.exe.");
                string args=@"-hide_banner -loglevel error -nostdin -n"+EncoderChoice.InputArgs(codec)+"-filter_threads 1 -threads 1 -thread_queue_size 12 -probesize 32 -analyzeduration 0 -f rawvideo -pixel_format nv12 -video_size "+width+"x"+height+" -framerate 30 -i pipe:0 "+
                    @"-probesize 32 -analyzeduration 0 -f s16le -ar 48000 -ac 2 -i \\.\pipe\"+key+
                    " -map 0:v:0 -map 1:a:0"+EncoderChoice.VideoArgs(codec)+
                    " -c:a aac -b:a 192k -ar 48000 -ac 2 -movflags +hybrid_fragmented+frag_keyframe+negative_cts_offsets -frag_duration 1000000 -flush_packets 1 -f mp4 \""+path+"\"";
                enc.StartInfo=new ProcessStartInfo(exe,args) {UseShellExecute=false, CreateNoWindow=true, RedirectStandardInput=true,RedirectStandardError=true};
                enc.ErrorDataReceived+=delegate(object s,DataReceivedEventArgs e){if(e.Data!=null) lock(messages){if(messages.Length<4096) messages.AppendLine(e.Data);}};
                enc.Start();
                enc.BeginErrorReadLine();
                input=enc.StandardInput.BaseStream;
                writer=new Thread(Pump) { IsBackground=true,Name="ShadowClip PCM" };
                writer.Start();
                imageWriter=new Thread(SendVideo) { IsBackground=true,Name="ShadowClip NV12" };
                imageWriter.Start();
                pulse=Environment.TickCount;
                guard=new System.Threading.Timer(delegate{if(unchecked(Environment.TickCount-Volatile.Read(ref pulse))>15000) Abort();},null,2000,2000);
            } catch {Dispose();throw;}
        }
        void Pump()
        {
            try {
                sound.WaitForConnection();
                foreach(var chunk in queue.GetConsumingEnumerable()){
                    sound.Write(chunk,0,chunk.Length); pool.Enqueue(chunk);
                }
            } catch {failed=true;} finally {try {sound.Dispose();} catch {}}
        }
        void SendVideo()
        {
            try {
                foreach(var image in images.GetConsumingEnumerable()) {
                    input.Write(image,0,image.Length);
                    freeFrames.Enqueue(image);
                }
            } catch {failed=true;} finally {try {input.Close();} catch {}}
        }
        public void Write(byte[] video,byte[] pcm)
        {
            byte[] copy; if(!pool.TryDequeue(out copy)) copy=new byte[6400];
            Buffer.BlockCopy(pcm,0,copy,0,6400);
            if(failed || !queue.TryAdd(copy,1500)) throw Problem();
            byte[] image;
            if(!freeFrames.TryDequeue(out image))image=new byte[video.Length];
            Buffer.BlockCopy(video,0,image,0,video.Length);
            if(!images.TryAdd(image,1500)) throw Problem();
            Volatile.Write(ref pulse,Environment.TickCount);
        }
        Exception Problem()
        {
            try {enc.WaitForExit(250);}catch{}
            lock(messages) Recorder.Log(messages.ToString());
            EncoderChoice.Invalidate();
            return new IOException("Сбой кодирования. Повторите запись. Журнал в %LocalAppData%\\ShadowClip\\recorder.log.");
        }
        public void Finish()
        {
            queue.CompleteAdding();
            images.CompleteAdding();
            if(!enc.WaitForExit(14000)) {Abort();throw Problem();}
            enc.WaitForExit();
            if(enc.ExitCode!=0 || failed)throw Problem();
        }
        void Abort() {try{if(!enc.HasExited)enc.Kill();}catch{}}
        public void Dispose()
        {
            if(guard!=null)guard.Dispose();
            queue.CompleteAdding();
            images.CompleteAdding();
            if(imageWriter==null && input!=null)input.Close();
            try { if(!enc.WaitForExit(3500))Abort(); }catch{}
            if(sound!=null) sound.Dispose();
            if(writer==null || writer.Join(500)) queue.Dispose();
            if(imageWriter==null || imageWriter.Join(500)) images.Dispose();
            enc.Dispose();
        }
    }
    static class Program
    {
        internal static EventWaitHandle Reopen;
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [STAThread] static void Main()
        {
            bool first;
            using(var mutex=new Mutex(true,@"Local\ShadowClip-1",out first))
            using(Reopen=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\ShadowClip-Show-1")) {
                if(!first){ Reopen.Set();return; }
                SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var recorder=new Recorder();
                try { Application.Run(new MainWindow(recorder)); }
                finally { recorder.Stop(); }
            }
        }
    }
}

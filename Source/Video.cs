using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using P = System.IntPtr;

namespace ShadowClip
{
    // One instance per MTA recording thread. Capture uses the actual game HWND,
    // never a screen rectangle, even if the game is occluded or unavailable.
    internal sealed class VideoCapture : IDisposable
    {
        public int GamePid { get; private set; }
        public string Status { get; private set; }
        const int Bgra = 87;
        readonly int W, H, Bytes, previewHeight;
        readonly bool cropToFill;
        internal bool SoftwareDevice {get; private set;}
        internal int FeatureLevel {get; private set;}
        static readonly P Z = P.Zero;

        [DllImport("combase.dll")] static extern int RoInitialize(int apartment);
        [DllImport("combase.dll")] static extern void RoUninitialize();
        [DllImport("combase.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int WindowsCreateString(string name, int length, out P value);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(P value);
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(P value, ref Guid iid, out P result);
        [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(P adapter, int type, P software, int flags, [In] int[] levels, int count, int sdk, out P dev, out int feature, out P ctx);
        [DllImport("d3d11.dll")] static extern int CreateDirect3D11DeviceFromDXGIDevice(P native, out P winrt);
        [DllImport("d3dcompiler_47.dll", CharSet=CharSet.Ansi, ExactSpelling=true)]
        static extern int D3DCompile(string code, P len, string src, P macros, P include, string entry, string profile, int flags, int flags2, out P blob, out P errors);
        [DllImport("user32.dll")] static extern P MonitorFromPoint(long xy, uint flags);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(P hwnd, out int pid);
        [DllImport("user32.dll")] static extern bool IsIconic(P hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(P hwnd);
        [DllImport("msvcrt.dll",CallingConvention=CallingConvention.Cdecl)]
        static extern unsafe P memset(byte* dest,int value,P count);

        [StructLayout(LayoutKind.Sequential)] struct Size { public int w,h; }
        [StructLayout(LayoutKind.Sequential)] struct Texture {
            public int w,h,mips,array,format,count,quality,usage,bind,cpu,misc;
        }
        [StructLayout(LayoutKind.Sequential)] struct Mapped { public P data; public int pitch, depthPitch; }
        [StructLayout(LayoutKind.Sequential)] struct Sampler {
            public int filter,u,v,w; public float bias; public int anisotropy, comparison;
            public float r,g,b,a,min,max;
        }
        [StructLayout(LayoutKind.Sequential)] struct Viewport { public float x,y,w,h,min,max; }
        delegate int Simple(P p);
        delegate int GetPtr(P p, out P result);
        delegate int GetSize(P p, out Size size);
        delegate int GetInterface(P p, ref Guid id, out P obj);
        delegate int CreateItem(P p, P handle, ref Guid iid, out P item);
        delegate int CreatePool(P p, P dev, int format, int n, Size size, out P pool);
        delegate int ResizePool(P p, P dev, int format, int n, Size size);
        delegate int CreateSession(P p,P item,out P session);
        delegate int RequestAccess(P p,int kind,out P operation);
        delegate int GetEnum(P p,out int value);
        delegate int SetBoolean(P p,byte value);
        delegate int GetBoolean(P p,out byte value);
        delegate int SetInterval(P p, long ticks);
        delegate P BlobData(P p);
        delegate int CreateTexture(P p, ref Texture desc, P data, out P tex);
        delegate int CreateView(P p,P tex,P desc,out P view);
        delegate int CreateShader(P p, P blob, P size, P link, out P shader);
        delegate int CreateSampler(P p, ref Sampler desc, out P sampler);
        delegate void SetTargets(P p, int count, ref P target, P depth);
        delegate void SetViewport(P p, int count, ref Viewport viewport);
        delegate void SetResource(P p, int start, int count, ref P resource);
        delegate void SetShader(P p, P shader, P classes, int count);
        delegate void SetTopology(P p,int topology);
        delegate void Draw(P p, int n, int start);
        delegate void Copy(P p, P dest, P src);
        delegate int Map(P p,P tex,int sub,int type,int flags,out Mapped data);
        delegate void Unmap(P p, P tex, int sub);
        delegate int Protect(P p,int enabled);

        // These slots use the x64 Windows SDK ABI, including IInspectable's three
        // methods for WinRT and the four ID3D11DeviceChild methods on contexts.
        static T Fn<T>(P p, int slot) where T:class {
            if(p==Z) throw new InvalidOperationException("Не получен интерфейс Windows");
            P fn=Marshal.ReadIntPtr(Marshal.ReadIntPtr(p),slot*P.Size);
            return Marshal.GetDelegateForFunctionPointer(fn,typeof(T)) as T;
        }
        static void Check(int hr) { if(hr<0) Marshal.ThrowExceptionForHR(hr); }
        static void Release(ref P ptr) {
            if(ptr!=Z){ P p=ptr; ptr=Z; Marshal.Release(p); }
        }
        static P Query(P ptr,string id) {
            Guid iid=new Guid(id); P result;
            Check(Marshal.QueryInterface(ptr,ref iid,out result)); return result;
        }
        static void Close(ref P ptr) {
            if(ptr==Z) return;
            P disposable=Z;
            try {
                Guid id=new Guid("30d5a829-7fa4-4026-83bb-d75bae4ea99e");
                if(Marshal.QueryInterface(ptr,ref id,out disposable)>=0)
                    Fn<Simple>(disposable,6)(disposable);
            } finally { Release(ref disposable); Release(ref ptr); }
        }
        static P Factory(string name,string id) {
            name="Windows.Graphics.Capture."+name;
            P str; Check(WindowsCreateString(name,name.Length,out str));
            try {
                Guid g=new Guid(id); P ptr;
                Check(RoGetActivationFactory(str,ref g,out ptr)); return ptr;
            } finally { WindowsDeleteString(str); }
        }

        P dev,ctx,winrt,itemFactory,poolFactory;
        P item,pool,session,handle;
        P accessOperation,accessInfo;
        bool accessRequested,allowBorderless;
        internal bool? BorderRequired {get; private set;}
        Size size;
        P vs,ps,sampler,canvas,staging,target,source,sourceView;
        bool initialized,disposed,started;
        int sourceType;
        byte[] previous;
        Stopwatch clock=Stopwatch.StartNew();
        long nextTry,lastFrame;

        public VideoCapture(int height=720):this(VideoFormat.Find(height*16/9,height),false) {}
        public VideoCapture(VideoFormat format,bool crop) {
            H=format.Height; W=format.Width;
            previewHeight=format.PreviewHeight; cropToFill=crop;
            Bytes=W*H*3/2;
            Check(RoInitialize(1));
            initialized=true;
            Status="";
        }
        // Optional preflight for an initially black/audio-only recording.
        // This only initializes the GPU; no WGC session or frame is requested.
        public void Warmup() {
            if(disposed) throw new ObjectDisposedException("VideoCapture");
            try { Prepare(); } catch { Reset(); }
        }

        const string ShaderCode=@"
            Texture2D frame : register(t0);
            SamplerState linearClamp : register(s0);
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            V vertex(uint index : SV_VertexID) {
                V v;
                v.uv = float2((index << 1) & 2, index & 2);
                v.pos = float4(v.uv * float2(2,-2) + float2(-1,1),0,1);
                return v;
            }
            // Render the Y plane followed by interleaved CbCr in a single R8 target.
            float pixel(V v) : SV_TARGET {
                uint w,h;
                frame.GetDimensions(w,h);
                float2 extent = float2(w,h);
                float2 target = float2(OUTPUT_WIDTH,OUTPUT_HEIGHT);
                float2 region = extent * SCALE_TO_FIT(target.x/w, target.y/h);
                float2 pos = v.pos.xy;
                bool chroma = pos.y>=target.y;
                bool blue = (uint(pos.x)&1)==0;
                if(chroma) pos = float2(floor(pos.x*0.5)*2+1,(pos.y-target.y)*2);
                float2 uv = (pos-target*0.5)/region+0.5;
                float3 color = frame.SampleLevel(linearClamp,uv,0).rgb;
                if(any(uv<0) || any(uv>1)) color=0;
                float y = dot(color,float3(0.2126,0.7152,0.0722));
                if(!chroma) return (16.0+219.0*y)/255.0;
                float diff = blue ? (color.b-y)/1.8556 : (color.r-y)/1.5748;
                return (128.0+224.0*diff)/255.0;
            }";
        P Shader(string name,string profile,int slot) {
            P code=Z,errors=Z,shader;
            try {
                string text=ShaderCode.Replace("SCALE_TO_FIT",cropToFill?"max":"min")
                                      .Replace("OUTPUT_WIDTH",W.ToString(System.Globalization.CultureInfo.InvariantCulture))
                                      .Replace("OUTPUT_HEIGHT",H.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Check(D3DCompile(text,(P)text.Length,null,Z,Z,name,profile,0,0,out code,out errors));
                Check(Fn<CreateShader>(dev,slot)(dev,Fn<BlobData>(code,3)(code),Fn<BlobData>(code,4)(code),Z,out shader));
                return shader;
            } finally { Release(ref code); Release(ref errors); }
        }
        P MakeTexture(int w,int h,int bind) {
            Texture desc=new Texture { w=w,h=h,mips=1,array=1,count=1,format=bind==8 ? Bgra : 61,bind=bind };
            if(bind==0) { desc.usage=3; desc.cpu=0x20000; } // staging, CPU read
            P result; Check(Fn<CreateTexture>(dev,5)(dev,ref desc,Z,out result)); return result;
        }
        void Prepare() {
            if(dev!=Z) return;
            // WGC supplies the same textures for D3D9, D3D10 and newer games.
            // This device only converts frames. Use SM 4.0 on FL 10.x adapters,
            // then WARP if the adapter cannot run the conversion shaders.
            int feature;
            int[] levels={0xb000,0xa100,0xa000};
            SoftwareDevice=D3D11CreateDevice(Z,1,Z,0x20,levels,levels.Length,7,out dev,out feature,out ctx)<0;
            if(SoftwareDevice) {
                Release(ref ctx);Release(ref dev);
                Check(D3D11CreateDevice(Z,5,Z,0x20,levels,levels.Length,7,out dev,out feature,out ctx));
            }
            FeatureLevel=feature;
            P mt=Query(ctx,"9b7e4e00-342c-4106-a19f-4f2704f689f0"); // ID3D11Multithread
            try { Fn<Protect>(mt,5)(mt,1); } finally { Release(ref mt); }
            P dxgi=Query(dev,"54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            try { Check(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out winrt)); }
            finally { Release(ref dxgi); }
            itemFactory=Factory("GraphicsCaptureItem","3628e81b-3cac-4c60-b7f4-23ce0e0c3356");
            poolFactory=Factory("Direct3D11CaptureFramePool","589b103f-6bbc-5df5-a991-02e28b3b66d5");
            staging=MakeTexture(W,H*3/2,0);
            canvas=MakeTexture(W,H*3/2,32);
            Check(Fn<CreateView>(dev,9)(dev,canvas,Z,out target));
            Fn<SetTargets>(ctx,33)(ctx,1,ref target,Z);
            vs=Shader("vertex",feature>=0xb000?"vs_5_0":"vs_4_0",12);
            ps=Shader("pixel",feature>=0xb000?"ps_5_0":"ps_4_0",15);
            Sampler sd=new Sampler { filter=0x15, u=3,v=3,w=3,anisotropy=1,comparison=1,max=1 };
            Check(Fn<CreateSampler>(dev,23)(dev,ref sd,out sampler));
            Fn<SetShader>(ctx,11)(ctx,vs,Z,0);
            Fn<SetShader>(ctx,9)(ctx,ps,Z,0);
            Fn<SetResource>(ctx,10)(ctx,0,1,ref sampler);
            Fn<SetTopology>(ctx,24)(ctx,4);
        }
        void ConfigureSize(Size sz) {
            size=sz;
            if(sz.w<1 || sz.h<1) throw new InvalidOperationException();
            Release(ref sourceView); Release(ref source);
            source=MakeTexture(sz.w,sz.h,8);
            Check(Fn<CreateView>(dev,7)(dev,source,Z,out sourceView));
            Fn<SetResource>(ctx,8)(ctx,0,1,ref sourceView);
            Viewport vp=new Viewport {w=W,h=H*3/2,max=1};
            Fn<SetViewport>(ctx,44)(ctx,1,ref vp);
        }
        P FindGame() {
#if CAPTURE_FIXTURE
            Process[] processes=Process.GetProcessesByName("ClipFixture");
#else
            Process[] processes=Process.GetProcessesByName("gmod");
#endif
            try {
                foreach(Process process in processes) {
                    try {
                        P hwnd=process.MainWindowHandle;
                        int pid;
                        if(hwnd!=Z && GetWindowThreadProcessId(hwnd,out pid)!=0 && pid==process.Id) {
                            GamePid=pid; return hwnd;
                        }
                    } catch(InvalidOperationException) { }
                }
            } finally { foreach(Process p in processes)p.Dispose(); }
            return Z;
        }
        // Request the optional Windows permission once per recording. A pending
        // consent dialog must never block the frame loop or switching sources.
        void ReleaseAccess() {
            Release(ref accessInfo);
            Release(ref accessOperation);
        }
        void ConfigureBorder() {
            P options=Z,access=Z;
            try {
                var iid=new Guid("f2cdd966-22ae-5ea1-9596-3a289344c3be"); // IGraphicsCaptureSession3
                if(Marshal.QueryInterface(session,ref iid,out options)<0) return;
                if(!accessRequested) {
                    accessRequested=true;
                    access=Factory("GraphicsCaptureAccess","743ed370-06ec-5040-a58a-901f0f757095");
                    const int Borderless=0;
                    Check(Fn<RequestAccess>(access,6)(access,Borderless,out accessOperation));
                    accessInfo=Query(accessOperation,"00000036-0000-0000-c000-000000000046"); // IAsyncInfo
                }
                if(accessInfo!=Z) {
                    int state,permission;
                    Check(Fn<GetEnum>(accessInfo,7)(accessInfo,out state));
                    if(state==0)return; // Started
                    const int Completed=1,Allowed=4;
                    allowBorderless=state==Completed && Fn<GetEnum>(accessOperation,8)(accessOperation,out permission)>=0
                        && permission==Allowed;
                    ReleaseAccess();
                }
                // IsBorderRequired belongs to each session, including game restarts.
                if(allowBorderless) Check(Fn<SetBoolean>(options,7)(options,0));
                byte required;
                if(Fn<GetBoolean>(options,6)(options,out required)>=0)BorderRequired=required!=0;
            } catch(Exception) {
                // An unsupported feature or denied permission keeps the Windows default.
                ReleaseAccess();
            } finally { Release(ref access); Release(ref options); }
        }
        void Begin(P hwnd) {
            Prepare();
            var iid=new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
            Check(Fn<CreateItem>(itemFactory,sourceType==2 ? 3 : 4)(itemFactory,hwnd,ref iid,out item));
            Size sz; Check(Fn<GetSize>(item,7)(item,out sz));
            ConfigureSize(sz);
            Check(Fn<CreatePool>(poolFactory,6)(poolFactory,winrt,Bgra,2,size,out pool));
            Check(Fn<CreateSession>(pool,10)(pool,item,out session));
            ConfigureBorder();
            // Throttle WGC on supporting Windows 11 versions (avoid capture at 144 Hz).
            P timing; var id=new Guid("67c0ea62-1f85-5061-925a-239be0ac09cb");
            if(Marshal.QueryInterface(session,ref id,out timing)>=0) {
                // Leave room for non-aligned presents and 60/144-Hz refresh timing.
                try { Fn<SetInterval>(timing,7)(timing,225000); }
                finally { Release(ref timing); }
            }
            Check(Fn<Simple>(session,6)(session));
            lastFrame=clock.ElapsedMilliseconds;
            started=true;
        }
        void Render(P frame,byte[] pixels) {
            P surface=Z,access=Z,tex=Z;
            try {
                Check(Fn<GetPtr>(frame,6)(frame,out surface));
                access=Query(surface,"a9b3d012-3df2-4ee3-b8d1-8695f457d3c1");
                var iid=new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
                Check(Fn<GetInterface>(access,3)(access,ref iid,out tex));
                Fn<Copy>(ctx,47)(ctx,source,tex);
                Fn<Draw>(ctx,13)(ctx,3,0);
                Fn<Copy>(ctx,47)(ctx,staging,canvas);
            } finally { Release(ref tex); Release(ref access); Release(ref surface); }
            Mapped data;
            Check(Fn<Map>(ctx,14)(ctx,staging,0,1,0,out data));
            try {
                if(data.pitch==W) Marshal.Copy(data.data,pixels,0,Bytes);
                else for(int y=0;y<H*3/2;y++) Marshal.Copy(P.Add(data.data,y*data.pitch),pixels,y*W,W);
            } finally { Fn<Unmap>(ctx,15)(ctx,staging,0); }
        }
        public unsafe void SetBlack(byte[] pixels) {
            if(pixels==null || pixels.Length<Bytes) throw new ArgumentException();
            fixed(byte* ptr=pixels) {
                memset(ptr,16,(P)(W*H));
                memset(ptr+W*H,128,(P)(W*H/2));
            }
        }
        static int Clamp(int x) { return x<0 ? 0 : (x>255 ? 255 : x); }
        public unsafe void Thumbnail(byte[] pixels,P destination,int stride) {
            if(pixels==null || pixels.Length<Bytes || destination==Z || Math.Abs(stride)<320*4)
                throw new ArgumentException("Ожидается буфер предпросмотра 320 × "+previewHeight);
            fixed(byte* src=pixels) {
                for(int y=0;y<previewHeight;y++) {
                    int* dst=(int*)((byte*)destination+y*stride);
                    int sy=(2*y+1)*H/(2*previewHeight);
                    int yRow=sy*W, uvRow=W*H+(sy/2)*W;
                    for(int x=0;x<320;x++) {
                        int sx=(2*x+1)*W/640;
                        int i=yRow+sx;
                        int c=uvRow+(sx & ~1);
                        int lum=298*(src[i]-16)+128,u=src[c]-128,v=src[c+1]-128;
                        int r=Clamp((lum+459*v)>>8);
                        int g=Clamp((lum-55*u-136*v)>>8);
                        int b=Clamp((lum+541*u)>>8);
                        dst[x]=unchecked((int)0xff000000)|(r<<16)|(g<<8)|b;
                    }
                }
            }
        }
        bool Black(byte[] pixels,string warning) {
            SetBlack(pixels);
            Status=warning;
            previous=null;
            return false;
        }
        bool Grab(byte[] pixels) {
            if(accessInfo!=Z)ConfigureBorder();
            P frame=Z;
            Size current=size;
            try {
                // Discard any queued older frame instead of building up latency.
                for(int i=0;i<2;i++) {
                    P next; Check(Fn<GetPtr>(pool,7)(pool,out next));
                    if(next==Z) break;
                    Close(ref frame);
                    frame=next;
                }
                if(frame==Z) {
                    // A desktop may be completely static; only time out a cached game frame.
                    if(sourceType==2 && clock.ElapsedMilliseconds-lastFrame>3000) {
                        End();
                        return Black(pixels,"Переподключение к Garry’s Mod");
                    }
                    if(previous!=null) {
                        if(previous!=pixels) Buffer.BlockCopy(previous,0,pixels,0,Bytes);
                        return true;
                    }
                    if(clock.ElapsedMilliseconds-lastFrame>3000) End();
                    return Black(pixels,"Ожидание изображения");
                }
                Check(Fn<GetSize>(frame,8)(frame,out current));
                if(current.w==size.w && current.h==size.h) {
                    Render(frame,pixels);
                    previous=pixels; Status="";
                    lastFrame=clock.ElapsedMilliseconds;
                    return true;
                }
            } finally { Close(ref frame); }
            ConfigureSize(current);
            Check(Fn<ResizePool>(pool,6)(pool,winrt,Bgra,2,current));
            lastFrame=clock.ElapsedMilliseconds;
            return Black(pixels,"Меняется размер окна");
        }

        public bool Read(byte[] pixels,int mode) {
            if(disposed) throw new ObjectDisposedException("VideoCapture");
            if(pixels==null || pixels.Length<Bytes) throw new ArgumentException("Ожидается буфер "+W+" × "+H+" NV12");
            int type=(mode==1 || mode==5) ? 1 : (mode==2 || mode==6) ? 2 : 0;
            try {
                if(sourceType!=type) { End(); sourceType=type; nextTry=0; Status=""; }
                if(type==0) return Black(pixels,"");
                if(type==2 && handle!=Z) {
                    int pid;
                    if(GetWindowThreadProcessId(handle,out pid)==0 || pid!=GamePid || !IsWindowVisible(handle)) End();
                }
                if(handle==Z) {
                    if(clock.ElapsedMilliseconds<nextTry) return Black(pixels,Status);
                    handle=type==1 ? MonitorFromPoint(0,1) : FindGame();
                    if(handle==Z) {
                        nextTry=clock.ElapsedMilliseconds+600;
                        return Black(pixels,type==2 ? "Ожидание Garry’s Mod" : "Нет основного монитора");
                    }
                }
                if(type==2 && IsIconic(handle)) return Black(pixels,"Garry’s Mod свёрнут");
                if(!started) Begin(handle);
                return Grab(pixels);
            } catch(Exception e) {
                Reset();
                nextTry=clock.ElapsedMilliseconds+1000;
                return Black(pixels,"Захват видео: 0x"+e.HResult.ToString("X8"));
            }
        }
        void End() {
            started=false; previous=null; GamePid=0; handle=Z;
            BorderRequired=null;
            Close(ref session); Close(ref pool); Release(ref item);
            if(sourceView!=Z) {
                P empty=Z;
                Fn<SetResource>(ctx,8)(ctx,0,1,ref empty);
            }
            Release(ref sourceView); Release(ref source);
        }
        void Reset() {
            End();
            Release(ref vs); Release(ref ps); Release(ref sampler);
            Release(ref target); Release(ref canvas); Release(ref staging);
            Release(ref itemFactory); Release(ref poolFactory);
            Release(ref winrt); Release(ref ctx); Release(ref dev);
        }
        public void Dispose() {
            if(disposed) return;
            disposed=true;
            ReleaseAccess();
            Reset();
            if(initialized) RoUninitialize();
        }
    }
}

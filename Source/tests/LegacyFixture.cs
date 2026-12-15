using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using P = System.IntPtr;

// Standalone x64 test window. The colour changes are presented by the selected
// Direct3D API, not by painting the WinForms background.
sealed class LegacyFixture : Form {
    [StructLayout(LayoutKind.Sequential)] struct PresentParameters {
        public int width,height,format,buffers,samples,quality,effect;
        public P hwnd;
        public int windowed,depthEnabled,depthFormat,flags,refreshRate,interval;
    }
    [StructLayout(LayoutKind.Sequential)] struct SwapChainDesc {
        public int width,height,numerator,denominator,format,scanline,scale;
        public int samples,quality,usage,buffers;
        public P hwnd;
        public int windowed,effect,flags;
    }
    [DllImport("d3d9.dll")] static extern P Direct3DCreate9(int sdk);
    [DllImport("d3d10.dll")] static extern int D3D10CreateDeviceAndSwapChain(
        P adapter,int driver,P software,int flags,int sdk,ref SwapChainDesc desc,out P chain,out P device);
    delegate int Create9(P api,int adapter,int type,P hwnd,int flags,ref PresentParameters desc,out P device);
    delegate int Clear9(P device,int count,P rects,int flags,uint color,float depth,int stencil);
    delegate int Present9(P device,P source,P dest,P window,P dirty);
    delegate int GetBuffer(P chain,int index,ref Guid iid,out P texture);
    delegate int CreateView(P device,P texture,P desc,out P view);
    delegate void Clear10(P device,P view,[In] float[] rgba);
    delegate int Present10(P chain,int sync,int flags);
    static T Method<T>(P obj,int slot) where T:class {
        var address=Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),slot*P.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(address,typeof(T));
    }
    static void Check(int hr) { if(hr<0)Marshal.ThrowExceptionForHR(hr); }
    static void Release(ref P ptr) {
        if(ptr!=P.Zero){Marshal.Release(ptr);ptr=P.Zero;}
    }
    P api,device,chain,view;
    Action<bool> draw;
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override void Dispose(bool disposing) {
        if(disposing){
            Release(ref view);Release(ref chain);Release(ref device);Release(ref api);
        }
        base.Dispose(disposing);
    }
    void Setup9() {
        api=Direct3DCreate9(32);
        if(api==P.Zero)throw new InvalidOperationException("Direct3DCreate9 failed");
        var desc=new PresentParameters {width=ClientSize.Width,height=ClientSize.Height,buffers=1,effect=1,hwnd=Handle,windowed=1};
        // D3DDEVTYPE_HAL and D3DCREATE_HARDWARE_VERTEXPROCESSING.
        Check(Method<Create9>(api,16)(api,0,1,Handle,0x40,ref desc,out device));
        var clear=Method<Clear9>(device,43);
        var present=Method<Present9>(device,17);
        draw=delegate(bool orange) {
            Check(clear(device,0,P.Zero,1,orange?0xffe0a028u:0xff2060d0u,1,0));
            Check(present(device,P.Zero,P.Zero,P.Zero,P.Zero));
        };
    }
    void Setup10() {
        // DXGI_FORMAT_R8G8B8A8_UNORM and DXGI_USAGE_RENDER_TARGET_OUTPUT.
        var desc=new SwapChainDesc {width=ClientSize.Width,height=ClientSize.Height,format=28,samples=1,
            usage=0x20,buffers=1,hwnd=Handle,windowed=1};
        Check(D3D10CreateDeviceAndSwapChain(P.Zero,0,P.Zero,0,29,ref desc,out chain,out device));
        var textureId=new Guid("9b7e4c04-342c-4106-a19f-4f2704f689f0"); // ID3D10Texture2D
        P texture=P.Zero;
        try {
            Check(Method<GetBuffer>(chain,9)(chain,0,ref textureId,out texture));
            Check(Method<CreateView>(device,76)(device,texture,P.Zero,out view));
        } finally {Release(ref texture);}
        var clear=Method<Clear10>(device,35);
        var present=Method<Present10>(chain,8);
        float[] warm={224/255f,160/255f,40/255f,1},cool={32/255f,96/255f,208/255f,1};
        draw=delegate(bool orange) {
            clear(device,view,orange?warm:cool);
            Check(present(chain,1,0));
        };
    }
    [STAThread] static int Main(string[] args) {
        if(args.Length==0 || (args[0]!="9" && args[0]!="10"))return 2;
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        try {
            using(var f=new LegacyFixture())
            using(var timer=new Timer{Interval=33}){
                f.SetStyle(ControlStyles.Opaque,true);
                f.Text="Тест Direct3D "+args[0];
                f.StartPosition=FormStartPosition.Manual;
                f.FormBorderStyle=Array.IndexOf(args,"borderless")>=0?FormBorderStyle.None:FormBorderStyle.FixedSingle;
                f.Location=new Point(50,60);f.ClientSize=new Size(320,Array.IndexOf(args,"wide")>=0?180:240);
                var elapsed=new Stopwatch();
                f.Shown+=delegate {
                    if(args[0]=="9")f.Setup9();else f.Setup10();
                    f.draw(false);elapsed.Start();timer.Start();
                };
                timer.Tick+=delegate {
                    if(elapsed.ElapsedMilliseconds>=2300){timer.Stop();f.Close();return;}
                    f.draw((elapsed.ElapsedMilliseconds/600)%2==1);
                };
                Application.Run(f);
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}

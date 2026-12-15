using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace ShadowClip
{
    // One bounded queue per active WASAPI source. No APIs for changing device volume.
    // Mode switches detach old queues immediately, even during device initialization.
    internal sealed class SoundCapture : IDisposable
    {
        private const int Off = 0, Mic = -1, Desktop = -2;
        private readonly Track sound = new Track("");
        private readonly Track voice;
        private readonly short[] audio = new short[3200], mic = new short[3200];
        private bool speaking;
        public string Status { get; private set; }

        public SoundCapture(string micName = "")
        {
            voice = new Track(micName ?? "");
            Status = "";
        }

        internal static string[] Microphones()
        {
            var names = new List<string>();
            IEnumDevices devices = null;
            try
            {
                devices = (IEnumDevices)new MMDevices();
                ScanMicrophones(devices, null, names);
            }
            catch (COMException) { }
            finally { Release(devices); }
            names.Sort(StringComparer.CurrentCultureIgnoreCase);
            return names.ToArray();
        }

        public unsafe void Read(byte[] pcm, int mode, int gamePid, bool voiceHeld)
        {
            if (pcm == null || pcm.Length != 6400) throw new ArgumentException("Ожидается 1600 стереосэмплов");
            bool system = mode == 1 || mode == 4;
            bool game = mode == 2;
            bool speak = system || (game && voiceHeld);
            sound.Select(system ? Desktop : (game && gamePid > 0 ? gamePid : Off));
            voice.Select(system || game ? Mic : Off);
            // Discard queued voice samples at both edges of the push-to-talk key.
            sound.Pull(audio, true);
            voice.Pull(mic, speak && speaking);
            speaking = speak;
            string note = sound.Error;
            if (voice.Error.Length != 0) note = note.Length == 0 ? voice.Error : note + " · " + voice.Error;
            Status = note;
            fixed (byte* dest = pcm)
            {
                short* p = (short*)dest;
                for (int i = 0; i < 3200; ++i)
                {
                    int s = (audio[i] * 5 + mic[i] * 6) >> 3;
                    p[i] = (short)(s > 32767 ? 32767 : s < -32768 ? -32768 : s);
                }
            }
        }

        public void Dispose() { sound.Dispose(); voice.Dispose(); }

        private sealed class Track : IDisposable
        {
            private readonly object gate = new object();
            private readonly AutoResetEvent changed = new AutoResetEvent(false);
            private readonly short[] queue = new short[48000];
            private int count, generation;
            private volatile int route;
            private volatile bool done;
            private volatile string error = "";
            private readonly string microphone;
            private Thread worker;
            public string Error { get { return error; } }
            public Track(string name) { microphone = name; }

            public void Select(int id)
            {
                if (route == id) return;
                lock (gate) { route = id; ++generation; count = 0; error = ""; }
                if (worker == null)
                {
                    worker = new Thread(Loop) { IsBackground = true, Name = "ShadowClip WASAPI" };
                    worker.SetApartmentState(ApartmentState.MTA);
                    worker.Start();
                }
                else changed.Set();
            }

            public void Pull(short[] samples, bool allow)
            {
                lock (gate)
                {
                    if (!allow) count = 0;
                    // Retain up to 500 ms of sound for catch-up ticks after render stalls.
                    int n = Math.Min(count, samples.Length);
                    if (n < samples.Length) Array.Clear(samples, 0, samples.Length - n);
                    if (n > 0) Array.Copy(queue, 0, samples, samples.Length - n, n);
                    count -= n;
                    if (count > 0) Array.Copy(queue, n, queue, 0, count);
                }
            }

            private void Loop()
            {
                using (var ready = new AutoResetEvent(false))
                {
                    var signals = new WaitHandle[] { changed, ready };
                    while (!done)
                    {
                        int id, token;
                        lock (gate) { id = route; token = generation; }
                        if (id == Off) { changed.WaitOne(); continue; }
                        IAudioClient c = null;
                        ICapture capture = null;
                        try
                        {
                            // Probe application loopback at runtime. Unsupported systems must
                            // never substitute the whole output mix for the selected process.
                            c = id > 0 ? OpenProcess(id) : OpenEndpoint(id == Mic, microphone);
                            var format = new Wave { tag = 1, channels = 2, sampleRate = 48000, bytesPerSecond = 192000, align = 4, bits = 16 };
                            uint flags = 0x80040000u | (id == Mic ? 0u : 0x20000u);
                            c.Initialize(0, flags, 1000000, 0, ref format, IntPtr.Zero);
                            c.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle());
                            var iid = typeof(ICapture).GUID;
                            c.GetService(ref iid, out capture);
                            if (done || id != route) continue;
                            c.Start();
                            lock (gate) if (token == generation) error = "";
                            while (!done && id == route)
                            {
                                if (WaitHandle.WaitAny(signals, 150) == 0) break;
                                int frames;
                                while (!done && id == route)
                                {
                                    capture.GetNextPacketSize(out frames);
                                    if (frames == 0) break;
                                    IntPtr data; int status;
                                    int hr = capture.GetBuffer(out data, out frames, out status, IntPtr.Zero, IntPtr.Zero);
                                    if (hr < 0) Marshal.ThrowExceptionForHR(hr);
                                    if (frames == 0) break;
                                    try
                                    {
                                        lock (gate)
                                        {
                                            if (generation != token) break;
                                            int n = Math.Min(frames * 2, queue.Length);
                                            if (count + n > queue.Length)
                                            {
                                                int keep = queue.Length - n;
                                                Array.Copy(queue, count - keep, queue, 0, keep);
                                                count = keep;
                                            }
                                            if ((status & 2) != 0 || data == IntPtr.Zero) Array.Clear(queue, count, n);
                                            else Marshal.Copy(data, queue, count, n);
                                            count += n;
                                        }
                                    }
                                    finally { capture.ReleaseBuffer(frames); }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            lock (gate)
                            {
                                if (generation == token)
                                {
                                    string target = id == Mic ? "Микрофон" : "Системный звук";
                                    if (id > 0)
                                        error = "Windows не даёт захватить звук GMod отдельно. Звук игры отключён.";
                                    else if (id == Mic && ex.HResult == unchecked((int)0x80070490))
                                        error = microphone.Length == 0 ? "Нет микрофона по умолчанию." : "Выбранный микрофон не найден.";
                                    else
                                        error = target + " недоступен (" + ex.HResult.ToString("X8") + ")";
                                    count = 0;
                                }
                            }
                        }
                        finally
                        {
                            if (c != null) try { c.Stop(); } catch { }
                            Release(capture);
                            Release(c);
                        }
                        if (!done && error.Length != 0) changed.WaitOne(1500);
                    }
                }
            }

            public void Dispose()
            {
                done = true;
                changed.Set();
                if (worker == null || worker.Join(2500)) changed.Dispose();
            }
        }

        private static void Release(object obj)
        {
            if (obj != null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj);
        }

        private static IAudioClient OpenEndpoint(bool microphone, string micName)
        {
            var devices = (IEnumDevices)new MMDevices();
            IDevice device = null;
            try
            {
                if (microphone && micName.Length > 0) device = ScanMicrophones(devices, micName, null);
                else devices.GetDefaultAudioEndpoint(microphone ? 1 : 0, 1, out device);
                Guid guid = typeof(IAudioClient).GUID;
                IAudioClient result;
                device.Activate(ref guid, 23, IntPtr.Zero, out result);
                return result;
            }
            finally { Release(device); Release(devices); }
        }

        private static IDevice ScanMicrophones(IEnumDevices devices, string micName, List<string> names)
        {
            IDevices inputs;
            devices.EnumAudioEndpoints(1, 1, out inputs);
            try
            {
                int count;
                inputs.GetCount(out count);
                var name = new PropertyKey { fmt = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), id = 14 };
                for (int i = 0; i < count; ++i)
                {
                    IDevice dev = null;
                    IProps props = null;
                    Variant pv = new Variant();
                    bool matched = false;
                    try
                    {
                        inputs.Item(i, out dev);
                        dev.OpenPropertyStore(0, out props);
                        props.GetValue(ref name, out pv);
                        string text = pv.kind == 31 ? Marshal.PtrToStringUni(pv.str) : "";
                        if (String.IsNullOrWhiteSpace(text)) continue;
                        if (names != null)
                        {
                            if (!names.Exists(n => String.Equals(n, text, StringComparison.OrdinalIgnoreCase)))
                                names.Add(text);
                        }
                        else if (String.Equals(text, micName, StringComparison.OrdinalIgnoreCase))
                        {
                            matched = true;
                            return dev;
                        }
                    }
                    catch (COMException) { }
                    finally { PropVariantClear(ref pv); Release(props); if (!matched) Release(dev); }
                }
            }
            finally { Release(inputs); }
            if (names != null) return null;
            // Never replace a disconnected mic with an unselected recording source.
            throw new COMException("Микрофон не найден", unchecked((int)0x80070490));
        }

        private static unsafe IAudioClient OpenProcess(int pid)
        {
            // AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK, INCLUDE_TARGET_PROCESS_TREE.
            int* block = stackalloc int[3];
            block[0] = 1; block[1] = pid; block[2] = 0;
            var arg = new Variant { kind = 65, length = 12, value = (IntPtr)block };
            Guid iid = typeof(IAudioClient).GUID;
            var callback = new ActivationDone();
            IActivation op;
            int hr = ActivateAudioInterfaceAsync(@"VAD\Process_Loopback", ref iid, ref arg, callback, out op);
            Marshal.ThrowExceptionForHR(hr);
            try
            {
                if (!callback.Ready.WaitOne(2400)) throw new TimeoutException();
                callback.Ready.Dispose();
                object obj;
                op.GetActivateResult(out hr, out obj);
                Marshal.ThrowExceptionForHR(hr);
                return (IAudioClient)obj;
            }
            finally { Release(op); GC.KeepAlive(callback); }
        }

        [DllImport("Mmdevapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int ActivateAudioInterfaceAsync(string path, ref Guid iid, ref Variant args, IActivationCallback callback, out IActivation op);
        [DllImport("ole32.dll")] private static extern int PropVariantClear(ref Variant value);
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct Wave { public short tag, channels; public int sampleRate, bytesPerSecond; public short align, bits, extra; }
        [StructLayout(LayoutKind.Sequential)] private struct PropertyKey { public Guid fmt; public int id; }
        [StructLayout(LayoutKind.Explicit, Size = 24)]
        private struct Variant
        {
            [FieldOffset(0)] public short kind;
            [FieldOffset(8)] public IntPtr str;
            [FieldOffset(8)] public int length;
            [FieldOffset(16)] public IntPtr value;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDevices {}
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IEnumDevices
        {
            void EnumAudioEndpoints(int flow, int state, out IDevices list);
            void GetDefaultAudioEndpoint(int flow, int role, out IDevice dev);
        }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDevices { void GetCount(out int n); void Item(int index, out IDevice device); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDevice
        {
            void Activate(ref Guid iid, int clsctx, IntPtr parameters, out IAudioClient client);
            void OpenPropertyStore(int mode, out IProps store);
        }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IProps
        {
            void GetCount(out int n);
            void GetAt(int index, out PropertyKey key);
            void GetValue(ref PropertyKey key, out Variant value);
        }
        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            void Initialize(int share, uint flags, long duration, long period, ref Wave format, IntPtr session);
            void GetBufferSize(out uint frames); void GetStreamLatency(out long time); void GetCurrentPadding(out uint frames);
            void IsFormatSupported(); void GetMixFormat(); void GetDevicePeriod();
            void Start(); void Stop(); void Reset();
            void SetEventHandle(IntPtr handle);
            void GetService(ref Guid iid, out ICapture capture);
        }
        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ICapture
        {
            [PreserveSig] int GetBuffer(out IntPtr data, out int frames, out int flags, IntPtr pos, IntPtr qpc);
            void ReleaseBuffer(int frames);
            void GetNextPacketSize(out int frames);
        }
    }

    [ComVisible(true), Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IActivationCallback { [PreserveSig] int ActivateCompleted(IntPtr op); }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IActivation { void GetActivateResult(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object result); }

    [ComVisible(true), Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAgileObject { }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class ActivationDone : IActivationCallback, IAgileObject
    {
        internal readonly ManualResetEvent Ready = new ManualResetEvent(false);
        public int ActivateCompleted(IntPtr op) { Ready.Set(); return 0; }
    }
}

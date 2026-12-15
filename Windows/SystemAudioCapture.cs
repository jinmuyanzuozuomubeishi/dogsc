using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DogSC.Replica {
 public sealed class SystemAudioCapture : IDisposable {
  readonly CancellationTokenSource stop = new CancellationTokenSource();
  readonly Task worker;
  readonly TaskCompletionSource<bool> ready = new TaskCompletionSource<bool>();
  public Task Ready { get { return ready.Task; } }
  public long StartTimestamp { get; private set; }

  internal static bool SupportsProcessLoopback { get { return Environment.OSVersion.Version.Build >= 20348; } }

  public SystemAudioCapture(string path, uint processId = 0) {
   worker = Task.Run(() => {
    try { Capture(path, processId); }
    catch (Exception error) { ready.TrySetException(error); throw; }
   });
  }

  public async Task Finish() {
   stop.Cancel();
   await worker;
  }

  public void Dispose() {
   stop.Cancel();
   try { worker.GetAwaiter().GetResult(); } catch { }
   stop.Dispose();
  }

  void Capture(string path, uint processId) {
   object enumerator = null, device = null, client = null, capture = null;
   IntPtr format = IntPtr.Zero;
   AutoResetEvent packetReady = null;
   try {
    Guid id = typeof(AudioClient).GUID;
    if (processId == 0) {
     enumerator = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
     ((DeviceEnumerator)enumerator).GetDefaultAudioEndpoint(0, 1, out device);
     ((AudioDevice)device).Activate(ref id, 23, IntPtr.Zero, out client);
     ((AudioClient)client).GetMixFormat(out format);
    } else {
     client = ActivateProcess(processId, id);
     // The process loopback endpoint can reject GetMixFormat. Request stereo PCM explicitly.
     format = Marshal.AllocCoTaskMem(18);
     Marshal.WriteInt16(format, 0, 1);
     Marshal.WriteInt16(format, 2, 2);
     Marshal.WriteInt32(format, 4, 44100);
     Marshal.WriteInt32(format, 8, 176400);
     Marshal.WriteInt16(format, 12, 4);
     Marshal.WriteInt16(format, 14, 16);
     Marshal.WriteInt16(format, 16, 0);
     packetReady = new AutoResetEvent(false);
    }
    var audio = (AudioClient)client;
    int alignment = Marshal.ReadInt16(format, 12), rate = Marshal.ReadInt32(format, 4);
    var waveFormat = new byte[18 + (ushort)Marshal.ReadInt16(format, 16)];
    Marshal.Copy(format, waveFormat, 0, waveFormat.Length);
    if (packetReady == null) audio.Initialize(0, 0x20000, 10000000, 0, format, IntPtr.Zero);
    else {
     audio.Initialize(0, unchecked((int)0x80060000), 0, 0, format, IntPtr.Zero);
     audio.SetEventHandle(packetReady.SafeWaitHandle.DangerousGetHandle());
    }
    id = typeof(CaptureClient).GUID;
    audio.GetService(ref id, out capture);
    var input = (CaptureClient)capture;
    using (var wave = new BinaryWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))) {
     FourCC(wave, "RF64"); wave.Write(uint.MaxValue); FourCC(wave, "WAVE");
     FourCC(wave, "ds64"); wave.Write(28); wave.Write(0L); wave.Write(0L); wave.Write(0L); wave.Write(0);
     FourCC(wave, "fmt "); wave.Write(waveFormat.Length); wave.Write(waveFormat);
     if (waveFormat.Length % 2 != 0) wave.Write((byte)0);
     FourCC(wave, "data"); wave.Write(uint.MaxValue);
     long dataStart = wave.BaseStream.Position, framesWritten = 0;
     var zero = new byte[65536];
     byte[] buffer = new byte[0];
     StartTimestamp = Stopwatch.GetTimestamp();
     audio.Start();
     ready.TrySetResult(true);
     WaitHandle[] signals = packetReady == null ? null : new WaitHandle[] { stop.Token.WaitHandle, packetReady };
     try {
      do {
       int packet;
       input.GetNextPacketSize(out packet);
       while (packet > 0) {
        IntPtr sample;
        int frames, flags;
        long devicePosition, timestamp;
        input.GetBuffer(out sample, out frames, out flags, out devicePosition, out timestamp);
        try {
         long offset = (flags & 4) == 0
          ? (long)Math.Round((timestamp / 10000000.0 - StartTimestamp / (double)Stopwatch.Frequency) * rate)
          : framesWritten;
         if (offset > framesWritten)
          WriteSilence(wave, zero, (offset - framesWritten) * alignment);
         int skip = (int)Math.Min(frames, Math.Max(0, framesWritten - offset));
         int size = (frames - skip) * alignment;
         if ((flags & 2) != 0) WriteSilence(wave, zero, size);
         else if (size > 0) {
          if (buffer.Length < size) buffer = new byte[size];
          Marshal.Copy(IntPtr.Add(sample, skip * alignment), buffer, 0, size);
          wave.Write(buffer, 0, size);
         }
         framesWritten = Math.Max(framesWritten, offset + frames);
        } finally { input.ReleaseBuffer(frames); }
        input.GetNextPacketSize(out packet);
       }
      } while (signals == null ? !stop.Token.WaitHandle.WaitOne(10) : WaitHandle.WaitAny(signals) != 0);
      long elapsedFrames = (long)((Stopwatch.GetTimestamp() - StartTimestamp) * (double)rate / Stopwatch.Frequency);
      WriteSilence(wave, zero, Math.Max(0, elapsedFrames - framesWritten) * alignment);
     } finally {
      try { audio.Stop(); }
      finally {
       long end = wave.BaseStream.Position;
       if ((end - dataStart) % 2 != 0) wave.Write((byte)0);
       long fileLength = wave.BaseStream.Position;
       wave.BaseStream.Position = 20;
       wave.Write(fileLength - 8); wave.Write(end - dataStart); wave.Write((end - dataStart) / alignment);
      }
     }
    }
   } finally {
    Marshal.FreeCoTaskMem(format);
    foreach (var item in new[] { capture, client, device, enumerator })
     if (item != null) Marshal.ReleaseComObject(item);
    if (packetReady != null) packetReady.Dispose();
   }
  }

  static object ActivateProcess(uint processId, Guid interfaceId) {
   if (!SupportsProcessLoopback) throw new PlatformNotSupportedException("此 Windows 版本不支持按应用采集声音。");
   var callback = new ActivationCallback();
   IntPtr parameters = Marshal.AllocCoTaskMem(12), operation = IntPtr.Zero;
   try {
    Marshal.WriteInt32(parameters, 0, 1);
    Marshal.WriteInt32(parameters, 4, unchecked((int)processId));
    Marshal.WriteInt32(parameters, 8, 0);
    var variant = new ActivationVariant { Type = 65, Size = 12, Data = parameters };
    Marshal.ThrowExceptionForHR(ActivateAudioInterfaceAsync(@"VAD\Process_Loopback",
     ref interfaceId, ref variant, callback, out operation));
    if (!((IAsyncResult)callback.Result.Task).AsyncWaitHandle.WaitOne(8000))
     throw new TimeoutException("等待 Windows 打开所选应用的声音时超时。");
    return callback.Result.Task.GetAwaiter().GetResult();
   } finally {
    if (operation != IntPtr.Zero) Marshal.Release(operation);
    Marshal.FreeCoTaskMem(parameters);
   }
  }

  [StructLayout(LayoutKind.Explicit, Size = 24)]
  struct ActivationVariant {
   [FieldOffset(0)] public ushort Type;
   [FieldOffset(8)] public uint Size;
   [FieldOffset(16)] public IntPtr Data;
  }

  [DllImport("Mmdevapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
  static extern int ActivateAudioInterfaceAsync(string path, ref Guid id, ref ActivationVariant parameters,
   [MarshalAs(UnmanagedType.Interface)] ActivationHandler callback, out IntPtr operation);

  [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  public interface ActivationOperation {
   void GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object client);
  }

  [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  public interface ActivationHandler {
   void ActivateCompleted(ActivationOperation operation);
  }

  [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  public interface AgileObject { }

  [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
  sealed class ActivationCallback : ActivationHandler, AgileObject {
   public readonly TaskCompletionSource<object> Result = new TaskCompletionSource<object>();
   public void ActivateCompleted(ActivationOperation operation) {
    try {
     int hr;
     object client;
     operation.GetActivateResult(out hr, out client);
     Marshal.ThrowExceptionForHR(hr);
     Result.TrySetResult(client);
    } catch (Exception error) { Result.TrySetException(error); }
   }
  }

  static void FourCC(BinaryWriter wave, string name) { wave.Write(Encoding.ASCII.GetBytes(name)); }

  static void WriteSilence(BinaryWriter wave, byte[] zero, long bytes) {
   while (bytes > 0) {
    int chunk = (int)Math.Min(bytes, zero.Length);
    wave.Write(zero, 0, chunk);
    bytes -= chunk;
   }
  }

  [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface DeviceEnumerator {
   void EnumAudioEndpoints();
   void GetDefaultAudioEndpoint(int flow, int role, [MarshalAs(UnmanagedType.IUnknown)] out object device);
  }

  [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface AudioDevice {
   void Activate(ref Guid id, int context, IntPtr activation, [MarshalAs(UnmanagedType.IUnknown)] out object client);
  }

  [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface AudioClient {
   void Initialize(int shareMode, int flags, long duration, long periodicity, IntPtr format, IntPtr session);
   void GetBufferSize();
   void GetStreamLatency();
   void GetCurrentPadding();
   void IsFormatSupported();
   void GetMixFormat(out IntPtr format);
   void GetDevicePeriod();
   void Start();
   void Stop();
   void Reset();
   void SetEventHandle(IntPtr handle);
   void GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object service);
  }

  [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface CaptureClient {
   void GetBuffer(out IntPtr data, out int frames, out int flags, out long position, out long timestamp);
   void ReleaseBuffer(int frames);
   void GetNextPacketSize(out int frames);
  }
 }
}

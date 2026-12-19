// TcAgent Chat - voice input (TcAgent-internal#573): the microphone (waveIn of winmm, no extra component) and the process that
// turns the audio into text (TcAgent.exe stt serve, src/SpeechToText.cs).
//
// MicRecorder   16 kHz mono 16-bit PCM in memory, chunks of 100 ms with their level for the meter; Stop returns the audio,
//               Cancel drops it. Nothing is written to disk.
// SttClient     starts TcAgent.exe stt serve on the first request and keeps it (the model stays loaded; the process ends
//               by itself after 10 idle minutes and is started again when needed). One JSON line per request and answer.
//               Not inside the IDE: the native Whisper libraries never load into devenv.exe / the XAE Shell.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TcAgentBridge
{
    internal sealed class MicRecorder : IDisposable
    {
        const int Rate = 16000, ChunkBytes = Rate / 10 * 2, Buffers = 4;      // 100 ms per buffer
        const uint WaveMapper = 0xFFFFFFFF, CallbackEvent = 0x00050000, WhdrDone = 0x00000001;

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct WaveFormat { public ushort Tag, Channels; public uint SamplesPerSec, AvgBytesPerSec; public ushort BlockAlign, BitsPerSample, Size; }

        [StructLayout(LayoutKind.Sequential)]
        struct WaveHdr { public IntPtr Data; public uint BufferLength, BytesRecorded; public IntPtr User; public uint Flags, Loops; public IntPtr Next, Reserved; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WaveInCaps
        {
            public ushort Mid, Pid; public uint DriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            public uint Formats; public ushort Channels, Reserved;
        }

        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr hwi, uint device, ref WaveFormat fmt, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr hwi, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr hwi, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr hwi, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr hwi);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr hwi);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr hwi);
        [DllImport("winmm.dll")] static extern int waveInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "waveInGetDevCapsW")] static extern int waveInGetDevCaps(UIntPtr device, ref WaveInCaps caps, int size);

        /// <summary>The recording devices: number and name (the number goes to "device" in the settings).</summary>
        internal static List<(int Id, string Name)> Devices()
        {
            var list = new List<(int, string)>();
            try
            {
                var n = waveInGetNumDevs();
                for (int i = 0; i < n; i++)
                {
                    var caps = new WaveInCaps();
                    if (waveInGetDevCaps((UIntPtr)(uint)i, ref caps, Marshal.SizeOf(typeof(WaveInCaps))) == 0) list.Add((i, caps.Name));
                }
            }
            catch { }
            return list;
        }

        /// <summary>Windows blocks the microphone for desktop apps (Settings > Privacy > Microphone)?</summary>
        internal static bool BlockedByPrivacy()
        {
            bool Deny(Microsoft.Win32.RegistryKey root, string path)
            {
                try { using (var k = root.OpenSubKey(path)) return string.Equals(k?.GetValue("Value") as string, "Deny", StringComparison.OrdinalIgnoreCase); }
                catch { return false; }
            }
            const string store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
            return Deny(Microsoft.Win32.Registry.LocalMachine, store) || Deny(Microsoft.Win32.Registry.CurrentUser, store)
                || Deny(Microsoft.Win32.Registry.CurrentUser, store + @"\NonPackaged");
        }

        IntPtr handle;
        readonly IntPtr[] headers = new IntPtr[Buffers];
        readonly AutoResetEvent ready = new AutoResetEvent(false);
        readonly MemoryStream audio = new MemoryStream();
        Thread pump;
        volatile bool running;
        readonly Stopwatch clock = new Stopwatch();
        static readonly int HdrSize = Marshal.SizeOf(typeof(WaveHdr));

        /// <summary>The level (0..1) of each new 100 ms piece, on the recording thread.</summary>
        internal event Action<double> Level;

        internal TimeSpan Elapsed => clock.Elapsed;
        internal bool Running => running;

        /// <summary>Starts recording from a device (-1 = the Windows default). Throws with a readable reason.</summary>
        internal void Start(int device)
        {
            var fmt = new WaveFormat { Tag = 1, Channels = 1, SamplesPerSec = Rate, AvgBytesPerSec = Rate * 2, BlockAlign = 2, BitsPerSample = 16, Size = 0 };
            var dev = device < 0 ? WaveMapper : (uint)device;
            var r = waveInOpen(out handle, dev, ref fmt, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CallbackEvent);
            if (r != 0)
            {
                handle = IntPtr.Zero;
                throw new InvalidOperationException(r == 2 || r == 6 ? "no microphone found" : r == 4 ? "the microphone is used by another program" : $"the microphone could not be opened (winmm error {r})");
            }
            for (int i = 0; i < Buffers; i++)
            {
                var hdr = new WaveHdr { Data = Marshal.AllocHGlobal(ChunkBytes), BufferLength = ChunkBytes };
                headers[i] = Marshal.AllocHGlobal(HdrSize);
                Marshal.StructureToPtr(hdr, headers[i], false);
                waveInPrepareHeader(handle, headers[i], HdrSize);
                waveInAddBuffer(handle, headers[i], HdrSize);
            }
            running = true;
            clock.Restart();
            pump = new Thread(Pump) { IsBackground = true, Name = "TcAgent voice input" };
            pump.Start();
            waveInStart(handle);
        }

        void Pump()
        {
            var chunk = new byte[ChunkBytes];
            while (running)
            {
                ready.WaitOne(200);
                for (int i = 0; i < Buffers && running; i++)
                {
                    var hdr = (WaveHdr)Marshal.PtrToStructure(headers[i], typeof(WaveHdr));
                    if ((hdr.Flags & WhdrDone) == 0) continue;
                    var n = (int)Math.Min(hdr.BytesRecorded, (uint)ChunkBytes);
                    if (n > 0)
                    {
                        Marshal.Copy(hdr.Data, chunk, 0, n);
                        lock (audio) audio.Write(chunk, 0, n);
                        try { Level?.Invoke(VoiceCore.Level(chunk, n)); } catch { }
                    }
                    // the buffer goes back to the driver
                    waveInUnprepareHeader(handle, headers[i], HdrSize);
                    hdr.Flags = 0; hdr.BytesRecorded = 0;
                    Marshal.StructureToPtr(hdr, headers[i], false);
                    waveInPrepareHeader(handle, headers[i], HdrSize);
                    waveInAddBuffer(handle, headers[i], HdrSize);
                }
            }
        }

        /// <summary>Stops and returns the audio (16 kHz mono 16-bit PCM).</summary>
        internal byte[] Stop()
        {
            Close();
            lock (audio) { var a = audio.ToArray(); Clear(); return a; }
        }

        /// <summary>A copy of the audio so far, while recording goes on (live recognition, #616). Clear it after use.</summary>
        internal byte[] Snapshot() { lock (audio) return audio.ToArray(); }

        /// <summary>Stops and drops the audio.</summary>
        internal void Cancel() { Close(); lock (audio) Clear(); }

        void Clear()
        {
            // overwrite before letting go: the audio stays nowhere
            var buf = audio.GetBuffer();
            Array.Clear(buf, 0, buf.Length);
            audio.SetLength(0);
        }

        void Close()
        {
            if (handle == IntPtr.Zero) return;
            running = false;
            clock.Stop();
            pump?.Join(1000);                     // first the pump: it must not hand a buffer back to the driver after the reset
            waveInReset(handle);                  // marks the buffers done
            // the last pieces the driver handed back after the reset
            for (int i = 0; i < Buffers; i++)
            {
                if (headers[i] == IntPtr.Zero) continue;
                var hdr = (WaveHdr)Marshal.PtrToStructure(headers[i], typeof(WaveHdr));
                if ((hdr.Flags & WhdrDone) != 0 && hdr.BytesRecorded > 0)
                {
                    var n = (int)Math.Min(hdr.BytesRecorded, (uint)ChunkBytes);
                    var chunk = new byte[n];
                    Marshal.Copy(hdr.Data, chunk, 0, n);
                    lock (audio) audio.Write(chunk, 0, n);
                }
                waveInUnprepareHeader(handle, headers[i], HdrSize);
                var zero = new byte[ChunkBytes];
                Marshal.Copy(zero, 0, hdr.Data, ChunkBytes);
                Marshal.FreeHGlobal(hdr.Data);
                Marshal.FreeHGlobal(headers[i]);
                headers[i] = IntPtr.Zero;
            }
            waveInClose(handle);
            handle = IntPtr.Zero;
        }

        public void Dispose() { Cancel(); ready.Dispose(); }
    }

    internal sealed class SttClient : IDisposable
    {
        readonly object gate = new object();
        Process proc;
        Stream stdin;
        int nextId;
        readonly Dictionary<int, TaskCompletionSource<Dictionary<string, object>>> waiting = new Dictionary<int, TaskCompletionSource<Dictionary<string, object>>>();
        readonly Action<string> log;

        internal SttClient(Action<string> log) { this.log = log; }

        static JavaScriptSerializer Json() => new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        void EnsureStarted()
        {
            if (proc != null && !proc.HasExited) return;
            var exe = TcUnitControl.TcAgentExe() ?? throw new InvalidOperationException("TcAgent.exe was not found - set up TcAgent first (⋯ > Set up clients)");
            var psi = new ProcessStartInfo(exe, "stt serve")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            ChatProxy.Apply(psi);          // an external service is reached like the chat's clients (TCAGENT_PROXY, #569)
            var p = Process.Start(psi) ?? throw new InvalidOperationException("TcAgent.exe stt could not be started");
            proc = p;
            stdin = p.StandardInput.BaseStream;   // UTF-8 bytes written by hand: .NET Framework has no StandardInputEncoding
            var reader = new Thread(() => Read(p)) { IsBackground = true, Name = "TcAgent stt" };
            reader.Start();
            p.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) log?.Invoke("stt: " + e.Data); };
            p.BeginErrorReadLine();
            log?.Invoke("stt: started " + exe + " stt serve (pid " + p.Id + ")");
        }

        void Read(Process p)
        {
            try
            {
                string line;
                while ((line = p.StandardOutput.ReadLine()) != null)
                {
                    Dictionary<string, object> js;
                    try { js = Json().Deserialize<Dictionary<string, object>>(line); } catch { continue; }
                    if (js == null || !js.TryGetValue("id", out var idv) || !int.TryParse(Convert.ToString(idv), out var id)) continue;
                    TaskCompletionSource<Dictionary<string, object>> tcs;
                    lock (gate) { if (!waiting.TryGetValue(id, out tcs)) continue; waiting.Remove(id); }
                    tcs.TrySetResult(js);
                }
            }
            catch { }
            // the process ended (idle, crash): whoever still waits gets an error; the next request starts it again
            List<TaskCompletionSource<Dictionary<string, object>>> left;
            lock (gate) { left = waiting.Values.ToList(); waiting.Clear(); if (proc == p) proc = null; }
            foreach (var t in left) t.TrySetException(new InvalidOperationException("the transcription process ended" + (p.HasExited ? " (exit code " + p.ExitCode + ")" : "")));
        }

        /// <summary>One request; the answer as a dictionary ("error" when it failed there).</summary>
        internal Task<Dictionary<string, object>> Send(Dictionary<string, object> request, TimeSpan timeout)
        {
            TaskCompletionSource<Dictionary<string, object>> tcs;
            lock (gate)
            {
                EnsureStarted();
                var id = ++nextId;
                request["id"] = id;
                tcs = new TaskCompletionSource<Dictionary<string, object>>(TaskCreationOptions.RunContinuationsAsynchronously);
                waiting[id] = tcs;
                var bytes = new UTF8Encoding(false).GetBytes(Json().Serialize(request) + "\n");
                try { stdin.Write(bytes, 0, bytes.Length); stdin.Flush(); }
                catch (Exception e) { waiting.Remove(id); proc = null; throw new InvalidOperationException("the transcription process does not take requests: " + e.Message); }
                finally { Array.Clear(bytes, 0, bytes.Length); }
                var cts = new CancellationTokenSource(timeout);
                cts.Token.Register(() =>
                {
                    lock (gate) waiting.Remove(id);
                    tcs.TrySetException(new TimeoutException($"no answer from the transcription within {timeout.TotalSeconds:0} s"));
                    cts.Dispose();
                });
            }
            return tcs.Task;
        }

        public void Dispose()
        {
            lock (gate)
            {
                try { stdin?.Close(); } catch { }        // ends "stt serve" by itself
                try { if (proc != null && !proc.WaitForExit(500)) { proc.Kill(); proc.WaitForExit(3000); } } catch { }   // files are free only once it is gone
                proc = null;
            }
        }
    }
}

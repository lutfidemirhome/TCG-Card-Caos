// Windows audio guard for the isolated standalone player. Built by Start-MutedUnityQA.ps1.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

internal static class MutedUnityQA
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class DeviceEnumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevices { void EnumAudioEndpoints(int flow, uint state, out IDeviceCollection result); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceCollection { void GetCount(out uint count); void Item(uint index, out IDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        void Activate(ref Guid iid, uint context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        void OpenPropertyStore();
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IManager
    {
        void GetAudioSessionControl();
        void GetSimpleAudioVolume(ref Guid sessionId, uint crossProcess, out IVolume volume);
        void GetSessionEnumerator(out ISessions sessions);
    }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessions
    {
        void GetCount(out int count);
        void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object control);
    }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IControl
    {
        void GetState(); void GetDisplayName(); void SetDisplayName(); void GetIconPath(); void SetIconPath();
        void GetGroupingParam(); void SetGroupingParam(); void RegisterNotification(); void UnregisterNotification();
        void GetSessionIdentifier(); void GetSessionInstanceIdentifier();
        [PreserveSig] int GetProcessId(out uint processId);
        [PreserveSig] int IsSystemSoundsSession();
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVolume
    {
        void SetMasterVolume(float level, ref Guid source); void GetMasterVolume(out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid source);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    const string ProofVariable = "TCG_MUTED_QA_PROOF_DIR";
    static readonly int Pid = Process.GetCurrentProcess().Id;
    static readonly ManualResetEvent Ready = new ManualResetEvent(false), Stop = new ManualResetEvent(false);
    static string marker, log;
    static FileStream markerLease;
    static Exception failure;
    static bool selfTest;

    static void Protect(IVolume volume)
    {
        var context = Guid.Empty;
        bool muted; float level;
        volume.GetMute(out muted);
        if (!muted) volume.SetMute(true, ref context);
        volume.GetMasterVolume(out level);
        if (level != 0f) volume.SetMasterVolume(0f, ref context);
        volume.GetMute(out muted); volume.GetMasterVolume(out level);
        if (!muted || level != 0f) throw new InvalidOperationException("WASAPI mute/volume readback failed.");
    }

    static int SweepSessions(IManager manager)
    {
        ISessions sessions;
        manager.GetSessionEnumerator(out sessions);
        try
        {
            int count, owned = 0;
            sessions.GetCount(out count);
            for (int i = 0; i < count; i++)
            {
                object session; sessions.GetSession(i, out session);
                try
                {
                    var control = (IControl)session;
                    uint owner;
                    // Other positive HRESULTs denote a session shared between processes.
                    if (control.GetProcessId(out owner) == 0 && owner == Pid && control.IsSystemSoundsSession() == 1)
                    { Protect((IVolume)session); owned++; }
                }
                finally { Marshal.ReleaseComObject(session); }
            }
            return owned;
        }
        finally { Marshal.ReleaseComObject(sessions); }
    }

    sealed class Endpoint : IDisposable
    {
        public readonly IManager Manager;
        public readonly IVolume Default;
        public Endpoint(IDevice device)
        {
            Guid managerId = typeof(IManager).GUID, sessionId = Guid.Empty;
            object raw; device.Activate(ref managerId, 23, IntPtr.Zero, out raw);
            Manager = (IManager)raw;
            try { Manager.GetSimpleAudioVolume(ref sessionId, 0, out Default); }
            catch { Marshal.ReleaseComObject(Manager); throw; }
        }
        public void Dispose() { Marshal.ReleaseComObject(Default); Marshal.ReleaseComObject(Manager); }
    }

    static int Sweep(IDevices devices, Dictionary<string, Endpoint> endpoints)
    {
        IDeviceCollection collection;
        devices.EnumAudioEndpoints(0, 1, out collection); // Active render devices only.
        var active = new HashSet<string>();
        int owned = 0;
        try
        {
            uint count; collection.GetCount(out count);
            if (count == 0) throw new InvalidOperationException("No active render endpoint to verify.");
            for (uint i = 0; i < count; i++)
            {
                IDevice device; collection.Item(i, out device);
                try
                {
                    string id; device.GetId(out id); active.Add(id);
                    Endpoint endpoint;
                    if (!endpoints.TryGetValue(id, out endpoint)) endpoints.Add(id, endpoint = new Endpoint(device));
                    Protect(endpoint.Default);
                    owned += SweepSessions(endpoint.Manager);
                }
                finally { Marshal.ReleaseComObject(device); }
            }
        }
        finally { Marshal.ReleaseComObject(collection); }
        foreach (var id in endpoints.Keys.Where(id => !active.Contains(id)).ToArray())
        { endpoints[id].Dispose(); endpoints.Remove(id); }
        return owned;
    }

    static void Log(string line) { File.AppendAllText(log, DateTime.UtcNow.ToString("o") + " " + line + Environment.NewLine); }
    static void PublishMarker()
    {
        string temporary = marker + ".tmp";
        // Opening the lease before publication makes native ExitProcess and forced termination revoke proof too.
        markerLease = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete,
                                     64, FileOptions.DeleteOnClose);
        byte[] content = System.Text.Encoding.ASCII.GetBytes(Pid.ToString());
        markerLease.Write(content, 0, content.Length);
        markerLease.Flush();
        File.Move(temporary, marker);
    }

    static void Revoke()
    {
        FileStream lease = Interlocked.Exchange(ref markerLease, null);
        if (lease != null) lease.Dispose();
    }

    static void Guard()
    {
        var endpoints = new Dictionary<string, Endpoint>();
        IDevices devices = null;
        try
        {
            devices = (IDevices)new DeviceEnumerator();
            int owned = Sweep(devices, endpoints);
            if (selfTest)
            {
                // A second, private, deliberately unmuted session. No stream or samples are created.
                Guid sessionId = Guid.NewGuid(), context = Guid.Empty;
                IVolume probe; endpoints.Values.First().Manager.GetSimpleAudioVolume(ref sessionId, 0, out probe);
                try
                {
                    probe.SetMasterVolume(1f, ref context); probe.SetMute(false, ref context);
                    bool mute; float volume; probe.GetMute(out mute); probe.GetMasterVolume(out volume);
                    if (mute || volume != 1f) throw new InvalidOperationException("Probe setup failed.");
                    owned = Sweep(devices, endpoints);
                    probe.GetMute(out mute); probe.GetMasterVolume(out volume);
                    if (!mute || volume != 0f) throw new InvalidOperationException("Guard missed its new private session.");
                    Log("self-test private GUID session readback: mute=true volume=0. No audio stream opened.");
                }
                finally { Marshal.ReleaseComObject(probe); }
            }
            Log("before Unity: pid=" + Pid + " active render endpoints=" + endpoints.Count + " verified private default mute=true volume=0; enumerated own sessions=" + owned);
            PublishMarker();
            Ready.Set();
            while (!Stop.WaitOne(150)) Sweep(devices, endpoints);
        }
        catch (Exception e)
        {
            failure = e;
            try { Revoke(); Log("guard failed: " + e); } finally { Ready.Set(); }
            Environment.Exit(23);
        }
        finally
        {
            foreach (var endpoint in endpoints.Values) endpoint.Dispose();
            if (devices != null) Marshal.ReleaseComObject(devices);
        }
    }

    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr LoadLibraryW(string path);
    [DllImport("kernel32.dll", CharSet=CharSet.Ansi, ExactSpelling=true, SetLastError=true)] static extern IntPtr GetProcAddress(IntPtr module, string symbol);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string name);
    [DllImport("kernel32.dll")] static extern IntPtr GetCommandLineW();
    [DllImport("kernel32.dll", ExactSpelling=true)] static extern void ExitProcess(uint exitCode);
    [UnmanagedFunctionPointer(CallingConvention.Winapi, CharSet=CharSet.Unicode)]
    delegate int UnityMain(IntPtr instance, IntPtr previous, [MarshalAs(UnmanagedType.LPWStr)]string commandLine, int show);

    static void ValidatePlayer(string[] args)
    {
        string productDir = AppDomain.CurrentDomain.BaseDirectory;
        string[] identity = File.ReadAllLines(Path.Combine(productDir, "MutedUnityQA_Data", "app.info"));
        if (identity.Length < 2 || !(identity[0] == "OddForge QA Lab" || identity[0] == "OddForgeQA") ||
            !args.Contains("-batchmode") || !args.Contains("-disableaudio"))
            throw new InvalidOperationException("An isolated QA identity, -batchmode and -disableaudio are required.");
        string boot = Path.Combine(productDir, "MutedUnityQA_Data", "boot.config");
        if (!File.ReadLines(boot).Any(line => line == "disableaudio=1"))
            throw new InvalidOperationException("Isolated QA engine startup requires disableaudio=1 in boot.config.");
    }

    static int RunPlayer()
    {
        string productDir = AppDomain.CurrentDomain.BaseDirectory;
        // Keep Unity in this protected PID. Its generated .exe would create a different process and audio session.
        IntPtr module = LoadLibraryW(Path.Combine(productDir, "UnityPlayer.dll"));
        IntPtr symbol = module == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(module, "UnityMain");
        if (symbol == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        string command = Marshal.PtrToStringUni(GetCommandLineW()).TrimStart();
        int split = command[0] == '"' ? command.IndexOf('"', 1) : command.IndexOfAny(new[]{' ', '\t'});
        string argsOnly = split < 0 ? "" : command.Substring(split + 1).TrimStart();
        var run = (UnityMain)Marshal.GetDelegateForFunctionPointer(symbol, typeof(UnityMain));
        return run(GetModuleHandleW(null), IntPtr.Zero, argsOnly, 0);
    }

    [STAThread]
    static int Main(string[] args)
    {
        selfTest = args.Length == 1 && args[0] == "--self-test";
        try
        {
            string directory = Environment.GetEnvironmentVariable(ProofVariable);
            if (String.IsNullOrEmpty(directory) || !Directory.Exists(directory)) throw new IOException("Missing QA proof directory.");
            marker = Path.Combine(directory, "audio-guard-" + Pid + ".ok");
            log = Path.Combine(directory, "audio-guard-" + Pid + ".log");
            File.Delete(marker); // Clear legacy, unleased proof if Windows has reused its PID.
            Log("verified private Windows desktop: " + UnityQaDesktop.VerifyWorkerDesktop());
            if (!selfTest) ValidatePlayer(args);
            var guard = new Thread(Guard) { IsBackground = true }; guard.SetApartmentState(ApartmentState.MTA); guard.Start();
            Ready.WaitOne();
            if (failure != null) return 23;
            try
            {
                if (selfTest)
                {
                    using (var stream = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new StreamReader(stream))
                        if (reader.ReadToEnd() != Pid.ToString()) throw new IOException("Invalid live proof.");
                    Log("self-test read live PID proof; exercising native ExitProcess with the lease still open");
                    ExitProcess(0);
                    throw new InvalidOperationException("ExitProcess unexpectedly returned.");
                }
                return RunPlayer();
            }
            finally { Stop.Set(); guard.Join(); Revoke(); Log("guard closed"); }
        }
        catch (Exception e) { if (log != null) Log(e.ToString()); Console.Error.WriteLine(e.Message); return 23; }
    }
}

// Native Windows desktop for QA players. It is never assigned to the user's input devices.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

public static class UnityQaDesktop
{
    const string DesktopVariable = "TCG_QA_DESKTOP";

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo
    {
        public int size;
        public string reserved, desktop, title;
        public int x, y, width, height, columns, rows, fill, flags;
        public short show, reservedSize;
        public IntPtr reservedData, input, output, error;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo { public IntPtr process, thread; public int processId, threadId; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr security);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint thread);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool GetUserObjectInformationW(IntPtr handle, int index, StringBuilder info, int size, out int needed);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcessW(string application, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity,
        bool inheritHandles, uint flags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInfo result);
    [DllImport("kernel32.dll", SetLastError = true)] static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);

    public static string VerifyWorkerDesktop()
    {
        string expected = Environment.GetEnvironmentVariable(DesktopVariable);
        var actual = new StringBuilder(128);
        int needed;
        if (!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()), 2, actual, actual.Capacity * 2, out needed))
            throw new Win32Exception();
        if (String.IsNullOrEmpty(expected) || !expected.StartsWith("TCG-QA-", StringComparison.Ordinal) || actual.ToString() != expected)
            throw new InvalidOperationException("QA player did not start on its assigned desktop.");
        return expected;
    }

    public static Process Start(ProcessStartInfo start, string proofDirectory)
    {
        string name = "TCG-QA-" + Guid.NewGuid().ToString("N");
        // Read/write desktop objects, create windows/menus and enumerate. No desktop switch.
        IntPtr desktop = CreateDesktopW(name, IntPtr.Zero, IntPtr.Zero, 0, 0xC7, IntPtr.Zero);
        if (desktop == IntPtr.Zero) throw new Win32Exception();
        IntPtr environment = IntPtr.Zero;
        var handles = new ProcessInfo();
        Process child = null;
        try
        {
            var variables = start.EnvironmentVariables;
            variables[DesktopVariable] = name;
            var entries = variables.Keys.Cast<string>().OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                .Select(k => k + "=" + variables[k]);
            environment = Marshal.StringToHGlobalUni(String.Join("\0", entries.ToArray()) + "\0");
            var startup = new StartupInfo { size = Marshal.SizeOf(typeof(StartupInfo)), desktop = name, flags = 1, show = 0 };
            var command = new StringBuilder("\"" + start.FileName + "\" " + start.Arguments);
            const uint suspended = 4, unicodeEnvironment = 0x400, noConsole = 0x08000000;
            if (!CreateProcessW(start.FileName, command, IntPtr.Zero, IntPtr.Zero, false,
                suspended | unicodeEnvironment | noConsole, environment, start.WorkingDirectory, ref startup, out handles))
                throw new Win32Exception();
            child = Process.GetProcessById(handles.processId);
            // Keep a queryable process handle, including for a very short self-test.
            var processHandle = child.Handle;
            if (ResumeThread(handles.thread) == UInt32.MaxValue) throw new Win32Exception();
            // Keep the desktop alive until the child's main thread has bound to it and verified its name.
            string marker = Path.Combine(proofDirectory, "audio-guard-" + handles.processId + ".ok");
            var timer = Stopwatch.StartNew();
            while (!child.WaitForExit(25) && !File.Exists(marker))
                if (timer.Elapsed.TotalSeconds > 30) throw new TimeoutException("QA desktop or audio startup timed out.");
            return child;
        }
        catch
        {
            if (handles.process != IntPtr.Zero) TerminateProcess(handles.process, 23);
            if (child != null) child.Dispose();
            throw;
        }
        finally
        {
            if (handles.thread != IntPtr.Zero) CloseHandle(handles.thread);
            if (handles.process != IntPtr.Zero) CloseHandle(handles.process);
            if (environment != IntPtr.Zero) Marshal.FreeHGlobal(environment);
            CloseDesktop(desktop);
        }
    }
}

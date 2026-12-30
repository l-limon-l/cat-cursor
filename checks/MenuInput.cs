// Integration check only. The test owns both the foreground menu and the
// background cursor. The observer can run as a basic user on an admin runner.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

static class MenuInput
{
    static readonly string Dir = Path.GetDirectoryName(Program.Exe);
    static string PathFor(string file) => Path.Combine(Dir, file + ".txt");
    [StructLayout(LayoutKind.Sequential)]
    struct Label { public IntPtr sid; public uint attributes; }
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool SetTokenInformation(IntPtr token, int kind, ref Label label, int bytes);
    [DllImport("advapi32.dll", EntryPoint = "GetTokenInformation", SetLastError = true)]
    static extern bool GetLabel(IntPtr token, int kind, IntPtr label, int bytes, out int used);

    // Basic User can still have a high integrity label with UAC disabled.
    // Only lower the integrity of this test process, before it creates any UI.
    static string CheckLevel(bool basic)
    {
        if (!Native.OpenProcessToken(Native.GetCurrentProcess(), basic ? 0x88u : 8u, out var token))
            throw new Exception("Cannot query the fixture's own permissions");
        var mem = Marshal.AllocHGlobal(512);
        try
        {
            string Level()
            {
                if (!GetLabel(token, 25, mem, 512, out _)) throw new System.ComponentModel.Win32Exception();
                return new SecurityIdentifier(Marshal.ReadIntPtr(mem)).Value;
            }
            string before = Level();
            if (basic && before == "S-1-16-12288")
            {
                var standard = new SecurityIdentifier("S-1-16-8192");
                byte[] bytes = new byte[standard.BinaryLength];
                standard.GetBinaryForm(bytes, 0);
                Marshal.Copy(bytes, 0, mem, bytes.Length);
                var lower = new Label { sid = mem, attributes = 32 };
                if (!SetTokenInformation(token, 25, ref lower, Marshal.SizeOf(lower) + bytes.Length))
                    throw new System.ComponentModel.Win32Exception();
            }
            return $"integrity={before}->{Level()}";
        }
        finally { Marshal.FreeHGlobal(mem); Native.CloseHandle(token); }
    }
    static void Pump(int ms)
    {
        var watch = Stopwatch.StartNew();
        do { Application.DoEvents(); Thread.Sleep(5); } while (watch.ElapsedMilliseconds < ms);
    }

    [STAThread]
    static int Main(string[] args)
    {
        string output = PathFor(args[0]);
        try
        {
            string levels = CheckLevel(args[0] == "basic");
            Environment.SetEnvironmentVariable("CATCURSOR_DIR", Path.Combine(Dir, args[0] + "-settings"));
            Application.EnableVisualStyles();
            var model = new Model();
            model.set.hidePointer = model.set.sounds = false;
            var overlay = new Overlay(model);
            int frames = 0;
            overlay.watch = (t, s, f) => Interlocked.Increment(ref frames);
            string result = "no visible full-screen window";
            overlay.Start();
            try
            {
                for (int i = 0; i < 2000 && (overlay.Clicks == null || Volatile.Read(ref frames) < 25) && overlay.failed == null; i++) Pump(10);
                if (overlay.failed != null) throw overlay.failed;
                if (overlay.Clicks != null)
                {
                    File.WriteAllText(PathFor(args[0]+"-ready"), "ready");
                    for (int i = 0; i < 1400 && !File.Exists(PathFor("finished")); i++) Pump(10);
                    var c = overlay.Clicks;
                    result = $"{levels} frames={frames} rights={Reach.Now()} limited={c.limited} left={c.left} right={c.right} middle={c.middle} taps={c.taps}";
                }
            }
            finally { overlay.Stop(); }
            File.WriteAllText(output, result);
            return 0;
        }
        catch (Exception e) { File.WriteAllText(output, e.ToString()); return 1; }
    }
}

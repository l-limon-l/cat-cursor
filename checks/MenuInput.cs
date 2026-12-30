// Integration check only. The test owns both the foreground menu and the
// background cursor. The observer can run as a basic user on an admin runner.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class MenuInput
{
    static readonly string Dir = Path.GetDirectoryName(Program.Exe);
    static string PathFor(string file) => Path.Combine(Dir, file + ".txt");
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
            Environment.SetEnvironmentVariable("CATCURSOR_DIR", Path.Combine(Dir, args[0] + "-settings"));
            Application.EnableVisualStyles();
            var model = new Model();
            model.set.hidePointer = model.set.sounds = false;
            var overlay = new Overlay(model);
            string result = "no visible full-screen window";
            overlay.Start();
            try
            {
                for (int i = 0; i < 1500 && overlay.Clicks == null && overlay.failed == null; i++) Pump(10);
                if (overlay.failed != null) throw overlay.failed;
                if (overlay.Clicks != null)
                {
                    File.WriteAllText(PathFor(args[0]+"-ready"), "ready");
                    for (int i = 0; i < 1400 && !File.Exists(PathFor("finished")); i++) Pump(10);
                    var c = overlay.Clicks;
                    result = $"rights={Reach.Now()} limited={c.limited} left={c.left} right={c.right} middle={c.middle} taps={c.taps}";
                }
            }
            finally { overlay.Stop(); }
            File.WriteAllText(output, result);
            return 0;
        }
        catch (Exception e) { File.WriteAllText(output, e.ToString()); return 1; }
    }
}

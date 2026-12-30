using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;

/// A portable install may have spaces in its path, be renamed, and be running
/// twice (the tray and the pointer guard). Never run a shell or request elevation.
static class UpdateInstall
{
    static string Folder => Path.GetDirectoryName(Program.Exe);
    static string Stage(string id) => Path.Combine(Folder, ".CatCursor-" + id + ".exe");
    static string Signal(string id) => @"Local\CatCursor.Update." + id;
    static Process Start(string path, string args) =>
        Process.Start(new ProcessStartInfo(path, args) { UseShellExecute = false, WorkingDirectory = Folder });

    static void Log(Exception e)
    {
        try { File.WriteAllText(Path.Combine(Store.Folder, "update-error.txt"), e.ToString()); }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
    }

    static void Delete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // Called only after the release archive has been verified. Keep the parent
    // alive until the new worker confirms it can read this particular install.
    public static bool Prepare(ReleaseFeed release)
    {
        string id = Guid.NewGuid().ToString("N"), path = Stage(id);
        bool ready = false;
        try
        {
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                file.Write(release.Exe, 0, release.Exe.Length);
            using (var file = File.OpenRead(path))
            {
                var identity = AssemblyName.GetAssemblyName(path);
                if (identity.Name != "Cat Cursor" || identity.Version != release.Version || identity.Version <= ReleaseFeed.Current)
                    return false;
                using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, Signal(id)))
                using (var worker = Start(path, "--apply-update " + id + " " + Process.GetCurrentProcess().Id))
                    return ready = Wait(signal, worker, 10000);
            }
        }
        finally { if (!ready) Delete(path); }
    }

    static bool Wait(EventWaitHandle signal, Process process, int ms)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < ms && !process.HasExited) if (signal.WaitOne(100)) return true;
        return false;
    }

    // On Windows an exiting process and its pointer guard can still have
    // the image mapped briefly. This applies to both the upgrade and rollback.
    static void Replace(string source, string target, string backup)
    {
        for (int i = 0; ; i++)
        {
            try { File.Replace(source, target, backup); return; }
            catch (Exception e) when (i < 50 && (e is IOException || e is UnauthorizedAccessException)) { Thread.Sleep(150); }
        }
    }

    // Entry point in the verified, newer executable. The destination comes from
    // the live parent, not a user-supplied path or a file from the network.
    public static int Apply(string[] args)
    {
        if (args.Length != 3 || !Guid.TryParseExact(args[1], "N", out _) || !int.TryParse(args[2], out int pid)) return 2;
        string id = args[1], stage = Stage(id), backup = stage + ".previous", temp = stage + ".new";
        if (!string.Equals(Program.Exe, stage, StringComparison.OrdinalIgnoreCase)) return 2;
        try
        {
            string target;
            using (var parent = Process.GetProcessById(pid))
            using (var signal = EventWaitHandle.OpenExisting(Signal(id)))
            {
                target = parent.MainModule.FileName;
                var old = AssemblyName.GetAssemblyName(target);
                if (old.Name != "Cat Cursor" || old.Version >= ReleaseFeed.Current ||
                    !string.Equals(Folder, Path.GetDirectoryName(target), StringComparison.OrdinalIgnoreCase)) return 2;
                File.Copy(stage, temp);
                signal.Set();
                if (!parent.WaitForExit(30000)) return 3;
            }

            bool replaced = false;
            try
            {
                Replace(temp, target, backup);
                replaced = true;
                using (var boot = new EventWaitHandle(false, EventResetMode.AutoReset, Signal(id) + ".Boot"))
                using (var next = Start(target, "--background --updated " + id))
                {
                    if (Wait(boot, next, 30000)) { Delete(backup); return 0; }
                    if (!next.HasExited) return 4;   // keep the backup, never kill a slow launch
                }
            }
            catch (Exception e) when (!(e is OutOfMemoryException)) { Log(e); }
            // If startup failed, restore the prior binary and avoid a restart loop.
            if (replaced) Replace(backup, target, null);
            using (Start(target, "--background --update-failed " + id)) { }
            return 1;
        }
        catch (Exception e) when (!(e is OutOfMemoryException)) { Log(e); return 2; }
        finally { Delete(temp); }
    }

    public static void Started(string id, bool failed)
    {
        if (!Guid.TryParseExact(id, "N", out _)) return;
        if (!failed)
        {
            try { using (var boot = EventWaitHandle.OpenExisting(Signal(id) + ".Boot")) boot.Set(); }
            catch (WaitHandleCannotBeOpenedException) { return; }
        }
        ThreadPool.QueueUserWorkItem(_ =>
        {
            string file = Stage(id);
            for (int i = 0; i < 30 && File.Exists(file); i++) { Thread.Sleep(300); Delete(file); }
        });
    }
}

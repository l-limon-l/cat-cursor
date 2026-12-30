using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

/// Keep recent measurements in memory. Only rendering faults and explicit
/// reports go to disk. Never capture desktop pixels, window titles or input.
static class OverlayLog
{
    public static string FileName => Path.Combine(Store.Folder, "overlay.log");
    const int Limit = 512 * 1024;
    static readonly object gate = new object();
    static readonly Stopwatch clock = Stopwatch.StartNew();
    static readonly Queue<(long time, string line)> recent = new Queue<(long, string)>();
    static readonly Dictionary<string, long> last = new Dictionary<string, long>();
    static Task<bool> pending = Task.FromResult(true);
    static long lastWrite = -1;

    static string Stamp() => DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", System.Globalization.CultureInfo.InvariantCulture);
    static string Header(string kind) => $"{Stamp()} {kind} version={ReleaseFeed.Current.ToString(3)} windows={Environment.OSVersion.Version}";

    // Serialise writes off the rendering thread. A full disk or a locked
    // file must never take the overlay down.
    static Task<bool> Write(string lines)
    {
        return pending = pending.ContinueWith(_ =>
        {
            try
            {
                string file = FileName;
                if (File.Exists(file) && new FileInfo(file).Length + System.Text.Encoding.UTF8.GetByteCount(lines) + 2 > Limit)
                {
                    string previous = Path.Combine(Store.Folder, "overlay.previous.log");
                    File.Delete(previous);
                    File.Move(file, previous);
                }
                File.AppendAllText(file, lines + Environment.NewLine);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException)
            { return false; }
        }, TaskScheduler.Default);
    }

    static void Trim(long now)
    {
        while (recent.Count > 0 && (now - recent.Peek().time > 60000 || recent.Count >= 160)) recent.Dequeue();
    }

    public static void Sample(string state)
    {
        lock (gate)
        {
            long now = clock.ElapsedMilliseconds;
            Trim(now);
            recent.Enqueue((now, Stamp() + " frame " + state));
        }
    }

    public static void Fault(string kind, string detail)
    {
        lock (gate)
        {
            long now = clock.ElapsedMilliseconds;
            // A bad driver can fail every frame. Limit each fault separately.
            if (last.TryGetValue(kind, out var at) && now - at < 15000) return;
            last[kind] = now;
            Trim(now);
            var lines = new System.Text.StringBuilder();
            // Keep only frame samples in the history. A second failure or
            // a manual report must not count the same incident again.
            foreach (var row in recent)
                if (row.time > lastWrite && now - row.time <= 1500) lines.AppendLine(row.line);
            lastWrite = now;
            Write(lines.Append(Header(kind)).Append(' ').Append(detail).ToString());
        }
    }

    // Query only our own window, including at hotkey time before any mouse
    // movement can cause Windows to repaint it. Region coordinates are local.
    public static string Window(IntPtr handle)
    {
        if (handle == IntPtr.Zero || !Native.GetWindowRect(handle, out var r)) return "window=unavailable";
        int type = Native.GetWindowRgnBox(handle, out var b);
        string affinity = Native.GetWindowDisplayAffinity(handle, out uint a) ? a.ToString("X") : "?";
        return $"window={r.r-r.l}x{r.b-r.t} exStyle={Native.GetWindowLong(handle, -20):X} affinity={affinity} region={type}[{b.l},{b.t},{b.r},{b.b}]";
    }

    public static Task<bool> Report(IntPtr handle)
    {
        string marker = Header("user-black-background") + " " + Window(handle);
        lock (gate)
        {
            lastWrite = clock.ElapsedMilliseconds;
            Trim(lastWrite);
            var lines = new System.Text.StringBuilder();
            lines.AppendLine($"--- rendering history ({recent.Count} samples) ---");
            foreach (var row in recent) lines.AppendLine(row.line);
            return Write(lines.Append(marker).ToString());
        }
    }

    public static Task<bool> Ready()
    {
        lock (gate) return pending.IsCompleted && File.Exists(FileName) ? Task.FromResult(true) : Write(Header("log-opened"));
    }

    public static void Flush() { Task<bool> job; lock (gate) job = pending; job.Wait(1000); }
}

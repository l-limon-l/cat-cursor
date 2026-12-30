using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;

public static class PointerCheck
{
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)] struct Info { public int size, flags; public IntPtr cursor; public Point position; }
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref Info info);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    static void Wait(int ms)
    {
        var until = DateTime.UtcNow.AddMilliseconds(ms);
        while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(10); }
    }

    static void Check(Form game, string stage, bool hidden, bool inCorner)
    {
        var layer = FindWindow(null, "Cat Cursor layer");
        Rect r;
        if (!IsWindowVisible(layer) || !GetWindowRect(layer, out r)) throw new Exception("Missing cat layer");
        if (GetForegroundWindow() != game.Handle) throw new Exception("Test window lost focus");
        var ci = new Info { size = Marshal.SizeOf(typeof(Info)) };
        if (!GetCursorInfo(ref ci) || ((ci.flags & 1) == 0) != hidden) throw new Exception("Unexpected cursor visibility");
        int x = (r.left+r.right)/2, y = r.bottom-(r.bottom-r.top)*58/220;
        var bounds = Screen.PrimaryScreen.Bounds;
        Console.WriteLine("{0}: cat ({1},{2}) pointer ({3},{4}) screen {5}", stage, x, y, Cursor.Position.X, Cursor.Position.Y, bounds);
        if (inCorner)
        {
            if (!bounds.Contains(x,y) || bounds.Right-x > 135 || bounds.Bottom-y > 90) throw new Exception("Outside the corner");
        }
        else if (Math.Abs(Cursor.Position.X-x)>55 || Math.Abs(Cursor.Position.Y-y)>55) throw new Exception("Did not follow the pointer");
    }

    public static void Run(bool idle)
    {
        var screen = Screen.PrimaryScreen.Bounds;
        var center = new Point(screen.Width/2, screen.Height/2);
        using (var game = new Form { StartPosition = FormStartPosition.Manual, FormBorderStyle = FormBorderStyle.None, Bounds = screen })
        {
            game.Show(); game.Activate(); Cursor.Position = center; Wait(1000);
            Check(game, "Visible pointer", false, false);
            if (idle)
            {
                Wait(3200); Check(game, "Opt-in idle timer", false, true);
                Cursor.Position = new Point(center.X + 50, center.Y); Wait(1400);
                Check(game, "Visible pointer wakes the cat", false, false);
                return;
            }
            Cursor.Hide();
            try
            {
                for (int i=0; i<30; i++) { Cursor.Position = new Point(center.X + i%2*45, center.Y); Wait(55); }
                Check(game, "Hidden pointer moving in full screen", true, true);
            }
            finally { Cursor.Show(); }
            Wait(1500); Check(game, "Pointer shown", false, false);
            Wait(3600); Check(game, "Visible pointer stays put by default", false, false);
            Cursor.Position = center; Wait(1500); Check(game, "Mouse moved", false, false);
            Wait(2600);
            game.Bounds = Rectangle.Inflate(screen, -60, -60);
            Wait(1600); Check(game, "Left full screen", false, false);
            Wait(2200); Check(game, "Still visible in a window", false, false);
            Cursor.Hide();
            try
            {
                for (int i=0; i<36; i++) { Cursor.Position = new Point(center.X + i%2*45, center.Y); Wait(55); }
                Check(game, "Hidden pointer in a window", true, true);
                Cursor.Position = center; Wait(1100);
                Check(game, "Recentered pointer in a window", true, true);
            }
            finally { Cursor.Show(); }
            Wait(1600); Check(game, "Window releases pointer", false, false);
            try
            {
                Cursor.Clip = new Rectangle(center.X, center.Y, 1, 1);
                Wait(1800); Check(game, "Pointer locked in a window", false, true);
            }
            finally { Cursor.Clip = Rectangle.Empty; }
            Wait(1800); Check(game, "Pointer unlocked in a window", false, false);
            foreach (int x in new[] {screen.Left, screen.Right - 1})
            foreach (int y in new[] {screen.Top, screen.Bottom - 1})
            {
                Cursor.Position = new Point(x, y); Wait(1900);
                Rect r;
                if (!GetWindowRect(FindWindow(null, "Cat Cursor layer"), out r)) throw new Exception("Missing cat");
                int fx = (r.left+r.right)/2, fy = r.bottom-(r.bottom-r.top)*58/220;
                Console.WriteLine("At edge ({0},{1}), feet ({2},{3})", x,y,fx,fy);
                if (fx<screen.Left+32 || fx>screen.Right-32 || fy<screen.Top+60 || fy>screen.Bottom-13 ||
                    Math.Abs(fx-x)>130 || Math.Abs(fy-y)>150) throw new Exception("Cat left the visible screen or lost the cursor");
            }
            Cursor.Position = center;
        }
    }
}

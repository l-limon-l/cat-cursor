using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;

// Run on an isolated Windows runner with the packaged app.
public static class CaretCheck
{
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int left, top, right, bottom; }
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    static void Wait(int ms)
    {
        var until = DateTime.UtcNow.AddMilliseconds(ms);
        while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(10); }
    }
    static Point Cat()
    {
        var layer = FindWindow(null, "Cat Cursor layer");
        Rect r;
        if (!IsWindowVisible(layer) || !GetWindowRect(layer, out r)) throw new Exception("Missing overlay");
        return new Point((r.left+r.right)/2, r.bottom-(r.bottom-r.top)*58/220);
    }
    static void Type(Form editor, TextBox field, string text)
    {
        if (!field.Focused || GetForegroundWindow() != editor.Handle) throw new Exception("Missing focus");
        foreach (char c in text) { SendKeys.SendWait(c.ToString()); Wait(55); }
        Wait(820);
        if (!field.Text.EndsWith(text)) throw new Exception("Input did not reach editor");
        Point caret = field.PointToScreen(field.GetPositionFromCharIndex(field.Text.Length-1));
        Point cat = Cat();
        Console.WriteLine("Text caret {0}, pointer {1}, cat {2}",caret,Cursor.Position,cat);
        if (Math.Abs(caret.X-cat.X)>90 || caret.Y-cat.Y<10 || caret.Y-cat.Y>75) throw new Exception("Cat did not watch above the line");
    }
    public static void Run()
    {
        var bounds = Screen.PrimaryScreen.Bounds;
        using (var editor = new Form { Bounds = Rectangle.Inflate(bounds,-80,-80), StartPosition = FormStartPosition.Manual })
        using (var field = new TextBox { Location = new Point(80,bounds.Height/3), Width = bounds.Width-330 })
        {
            editor.Controls.Add(field);
            editor.Show(); editor.Activate(); field.Focus();
            Cursor.Position = new Point(bounds.Width*3/4,bounds.Height*2/3); Wait(1500);
            Type(editor,field,"typing");
            Cursor.Hide();
            try { Type(editor,field," while hidden"); }
            finally { Cursor.Show(); }
            Cursor.Position = new Point(bounds.Width/2,bounds.Height/2); Wait(1250);
            Point p = Cat();
            Console.WriteLine("Mouse moved {0}, cat {1}",Cursor.Position,p);
            if (Math.Abs(p.X-Cursor.Position.X)>55 || Math.Abs(p.Y-Cursor.Position.Y)>55) throw new Exception("Did not return to pointer");
        }
    }
}

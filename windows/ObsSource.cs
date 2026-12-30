using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

/// A local, opt-in OBS Browser source. Only our own transparent drawing
/// surfaces are available. No screen reads, input commands or file routes.
sealed class ObsSource : IDisposable
{
    public const string ActiveWindow = "window";
    static readonly byte[] blank = Encoding.UTF8.GetBytes("null");
    static readonly byte[] page = Page();
    static byte[] Page()
    {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("obs.html"))
        using (var bytes = new MemoryStream()) { s.CopyTo(bytes); return bytes.ToArray(); }
    }

    sealed class Frame
    {
        public int id, time;
        public byte[] data;
    }
    volatile HttpListener listener;
    volatile Frame frame;
    int serial, requested, encoding, generation;
    public string Url { get; private set; }
    public bool Enabled => listener != null;
    public bool Requested => Enabled && Volatile.Read(ref requested) != 0 && Volatile.Read(ref encoding) == 0;

    public bool Start(Settings settings)
    {
        if (Enabled) return true;
        if (!Guid.TryParseExact(settings.obsKey, "N", out var id) || id == Guid.Empty)
            settings.obsKey = Guid.NewGuid().ToString("N");
        Url = "http://127.0.0.1:37919/" + settings.obsKey + "/";
        var server = new HttpListener();
        try
        {
            server.Prefixes.Add(Url);
            server.Start();
        }
        catch (Exception e) when (e is HttpListenerException || e is InvalidOperationException || e is NotSupportedException)
        {
            server.Close(); return false;
        }
        listener = server;
        _ = Task.Run(() => Serve(server, new Uri(Url)));
        return true;
    }

    async Task Serve(HttpListener server, Uri address)
    {
        while (listener == server)
        {
            try
            {
                var context = await server.GetContextAsync().ConfigureAwait(false);
                using (var response = context.Response)
                {
                    var req = context.Request;
                    if (listener != server || req.HttpMethod != "GET" || !IPAddress.IsLoopback(req.RemoteEndPoint.Address)
                        || req.Url.Authority != address.Authority || req.HasEntityBody)
                    {
                        response.StatusCode = 403; continue;
                    }
                    response.Headers["Cache-Control"] = "no-store";
                    response.Headers["Referrer-Policy"] = "no-referrer";
                    response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
                    response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; img-src data:; frame-ancestors 'none'";
                    byte[] data;
                    if (req.Url.AbsolutePath == address.AbsolutePath)
                    {
                        response.ContentType = "text/html; charset=utf-8";
                        data = page;
                    }
                    else if (req.Url.AbsolutePath == address.AbsolutePath + "frame")
                    {
                        Interlocked.Exchange(ref requested, 1);
                        var latest = frame;
                        if (latest == null || unchecked((uint)(Environment.TickCount - latest.time)) > 500) data = blank;
                        else if (req.QueryString["after"] == latest.id.ToString()) { response.StatusCode = 204; continue; }
                        else data = latest.data;
                        response.ContentType = "application/json";
                    }
                    else { response.StatusCode = 404; continue; }
                    response.ContentLength64 = data.Length;
                    await response.OutputStream.WriteAsync(data, 0, data.Length).ConfigureAwait(false);
                }
            }
            catch (Exception e) when (e is HttpListenerException || e is IOException || e is InvalidOperationException)
            {
                if (!server.IsListening) break;
            }
        }
    }

    public static Rectangle View(string display, IntPtr foreground)
    {
        if (display == ActiveWindow)
        {
            var p = new Native.POINT();
            if (FullScreen.Desktop(foreground) || !Native.GetClientRect(foreground, out var r) ||
                !Native.ClientToScreen(foreground, ref p)) return Rectangle.Empty;
            return new Rectangle(p.x, p.y, r.r - r.l, r.b - r.t);
        }
        var screen = string.IsNullOrEmpty(display) ? Screen.PrimaryScreen :
            Screen.AllScreens.FirstOrDefault(s => s.DeviceName == display);
        return screen?.Bounds ?? Rectangle.Empty;
    }

    sealed class Sprite
    {
        public int x, y;
        public byte alpha;
        public string png;
        internal Bitmap pixels;
    }

    // Copy only on demand on the render thread. The PNG encoder owns the copies.
    // Keep a single frame in flight so a slow browser cannot stall the cat.
    public void Capture(string display, IntPtr foreground, params Layer[] layers)
    {
        if (!Requested) return;
        Interlocked.Exchange(ref requested, 0);
        var view = View(display, foreground);
        var sprites = new List<Sprite>(3);
        int token = Volatile.Read(ref generation);
        try
        {
            foreach (var layer in layers)
            {
                if (layer == null || !layer.Visible || layer.Alpha == 0) continue;
                var clip = Rectangle.Intersect(view, layer.Bounds);
                if (clip.Width <= 0 || clip.Height <= 0) continue;
                var sprite = new Sprite { x = clip.X - view.X, y = clip.Y - view.Y, alpha = layer.Alpha,
                    pixels = new Bitmap(clip.Width, clip.Height, PixelFormat.Format32bppPArgb) };
                sprites.Add(sprite);
                using (var g = Graphics.FromImage(sprite.pixels))
                    g.DrawImageUnscaled(layer.Picture, layer.Bounds.Left - clip.Left, layer.Bounds.Top - clip.Top);
            }
            if (sprites.Count == 0) { Clear(); return; }
            Interlocked.Exchange(ref encoding, 1);
            _ = Task.Run(() => Encode(sprites, view, token));
        }
        catch (Exception ex) when (ex is ArgumentException || ex is System.Runtime.InteropServices.ExternalException)
        {
            foreach (var s in sprites) s.pixels.Dispose();
            Clear();
        }
    }

    void Encode(List<Sprite> layers, Rectangle view, int token)
    {
        try
        {
            foreach (var s in layers)
            using (var bytes = new MemoryStream())
            {
                s.pixels.Save(bytes, ImageFormat.Png);
                s.png = Convert.ToBase64String(bytes.GetBuffer(), 0, (int)bytes.Length);
            }
            int id = Interlocked.Increment(ref serial);
            var json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
            var data = Encoding.UTF8.GetBytes(json.Serialize(new {id, width = view.Width, height = view.Height, layers}));
            if (Enabled && token == Volatile.Read(ref generation))
                frame = new Frame { id = id, data = data, time = Environment.TickCount };
        }
        catch (Exception e) when (e is InvalidOperationException || e is System.Runtime.InteropServices.ExternalException)
        { Clear(); }
        finally
        {
            foreach (var s in layers) s.pixels.Dispose();
            Volatile.Write(ref encoding, 0);
        }
    }

    public void Clear()
    {
        Interlocked.Increment(ref generation);
        frame = null;
    }
    public void Dispose()
    {
        var old = listener; listener = null;
        Clear(); old?.Close();
    }
}

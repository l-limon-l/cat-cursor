using System;

// Keep a second, binary outline on the window. Even if the compositor loses
// per-pixel blending, fully transparent parts of the DIB are outside the HWND.
sealed class LayerShape
{
    // RGNDATAHEADER followed by non-overlapping RECTs in scanline order.
    int[] data = new int[2048];
    bool applied;

    // Only trim transparent padding. The desktop position of every visible
    // pixel is unchanged when the source and destination move together.
    public static unsafe bool CanInset(Surface s)
    {
        if (s.w < 2) return false;
        var p = (uint*)s.bits;
        for (int i = 0; i < s.w * s.h; i += s.w)
            if (p[i] >= 0x01000000u) return false;
        return true;
    }

    unsafe bool Trace(IntPtr bits, int w, int h, int inset)
    {
        int end = 8, left = w, right = 0, top = h, bottom = 0;
        bool changed = !applied;
        var p = (uint*)bits;
        for (int y = 0; y < h; y++, p += w)
        {
            int x = inset;
            while (x < w)
            {
                while (x < w && p[x] < 0x01000000u) x++;
                if (x == w) break;
                int start = x;
                while (x < w && p[x] >= 0x01000000u) x++;
                if (end == data.Length) Array.Resize(ref data, end * 2);
                changed |= data[end] != start - inset || data[end + 1] != y || data[end + 2] != x - inset;
                data[end++] = start - inset; data[end++] = y; data[end++] = x - inset; data[end++] = y + 1;
                left = Math.Min(left, start - inset); right = Math.Max(right, x - inset);
                top = Math.Min(top, y); bottom = y + 1;
            }
        }
        int count = (end - 8) / 4;
        changed |= data[2] != count;
        if (!changed) return false;
        data[0] = 32; data[1] = 1; data[2] = count; data[3] = count * 16;
        data[4] = count == 0 ? 0 : left; data[5] = count == 0 ? 0 : top;
        data[6] = right; data[7] = bottom;
        return true;
    }

    public string Summary => $"mask={data[2]}[{data[4]},{data[5]},{data[6]},{data[7]}]";

    public bool Apply(IntPtr window, Surface s, int inset, bool reset)
    {
        // Compare the last submitted mask before Trace overwrites it. This
        // catches a lost region even when the cat is breathing or moving.
        if (applied && !reset)
        {
            int type = Native.GetWindowRgnBox(window, out var box);
            reset = type == 0 || box.l != data[4] || box.t != data[5] || box.r != data[6] || box.b != data[7];
            if (reset)
                OverlayLog.Fault("region-lost", $"surface={s.w}x{s.h} inset={inset} {Summary} region={type}[{box.l},{box.t},{box.r},{box.b}]");
        }
        if (!Trace(s.bits, s.w, s.h, inset) && !reset) return true;
        IntPtr region = Native.ExtCreateRegion(IntPtr.Zero, 32 + data[3], data);
        applied = region != IntPtr.Zero && Native.SetWindowRgn(window, region, false) != 0;
        if (applied) return true; // Windows owns the region after a successful call.
        int error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
        OverlayLog.Fault(region == IntPtr.Zero ? "region-create-failed" : "region-apply-failed", $"win32={error} {Summary}");
        if (region != IntPtr.Zero) Native.DeleteObject(region);
        return false;
    }
}

using System;

// Keep a second, binary outline on the window. Even if the compositor loses
// per-pixel blending, fully transparent parts of the DIB are outside the HWND.
sealed class LayerShape
{
    // RGNDATAHEADER followed by non-overlapping RECTs in scanline order.
    int[] data = new int[2048];
    bool applied;

    internal unsafe bool Trace(IntPtr bits, int w, int h)
    {
        int end = 8, left = w, right = 0, top = h, bottom = 0;
        bool changed = !applied;
        var p = (uint*)bits;
        for (int y = 0; y < h; y++, p += w)
        {
            int x = 0;
            while (x < w)
            {
                while (x < w && p[x] < 0x01000000u) x++;
                if (x == w) break;
                int start = x;
                while (x < w && p[x] >= 0x01000000u) x++;
                if (end == data.Length) Array.Resize(ref data, end * 2);
                changed |= data[end] != start || data[end + 1] != y || data[end + 2] != x;
                data[end++] = start; data[end++] = y; data[end++] = x; data[end++] = y + 1;
                left = Math.Min(left, start); right = Math.Max(right, x);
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

    public void Apply(IntPtr window, Surface s)
    {
        if (!Trace(s.bits, s.w, s.h)) return;
        IntPtr region = Native.ExtCreateRegion(IntPtr.Zero, 32 + data[3], data);
        applied = region != IntPtr.Zero && Native.SetWindowRgn(window, region, false) != 0;
        if (applied) return; // Windows owns the region after a successful call.
        if (region != IntPtr.Zero) Native.DeleteObject(region);
        Native.SetWindowRgn(window, IntPtr.Zero, false); // never clip to an old pose
    }
}

using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;

/// Confirm editability without reading keys, values or selected text.
sealed class TextFocus
{
    Task<bool> probe;
    IntPtr owner, focus;
    double requested;
    bool discard;

    // UI Automation can call into another process. Keep it off the rendering thread,
    // with at most one request in flight, even when the foreground app hangs.
    static bool Editable()
    {
        try
        {
            var el = AutomationElement.FocusedElement;
            if (el == null || !el.Current.IsEnabled) return false;
            var type = el.Current.ControlType;
            if (type != ControlType.Edit && type != ControlType.Document && type != ControlType.ComboBox) return false;
            if (el.GetCurrentPropertyValue(ValuePattern.IsReadOnlyProperty, true) is bool readOnly) return !readOnly;
            if (el.TryGetCurrentPattern(TextPattern.Pattern, out var pattern))
            {
                var ranges = ((TextPattern)pattern).GetSelection();
                if (ranges.Length > 0 && ranges[0].GetAttributeValue(TextPattern.IsReadOnlyAttribute) is bool ro) return !ro;
            }
            return type == ControlType.Edit;
        }
        catch (Exception e) when (!(e is OutOfMemoryException)) { return false; }  // provider unavailable or focus changed
    }

    public void Cancel() { discard = true; }

    // null means no result yet. The caller only starts a reaction on a confirmed edit.
    public bool? Poll(IntPtr window, bool input, double now, out Native.POINT? caret)
    {
        caret = null;
        if (!input && (probe == null || !probe.IsCompleted)) return null;
        var gt = new Native.GUITHREAD { size = Marshal.SizeOf(typeof(Native.GUITHREAD)) };
        if (!Native.GetGUIThreadInfo(0, ref gt) || gt.focus == IntPtr.Zero)
        {
            if (probe?.IsCompleted == true) probe = null;
            return false;
        }
        if (gt.caret != IntPtr.Zero && gt.rc.b > gt.rc.t)
        {
            var p = new Native.POINT { x = gt.rc.l, y = gt.rc.t };
            if (Native.ClientToScreen(gt.caret, ref p) && Native.MonitorFromPoint(p, 0) != IntPtr.Zero) caret = p;
        }
        if (probe?.IsCompleted == true)
        {
            bool result = probe.Result;
            probe = null;
            if (!discard && window == owner && gt.focus == focus && now - requested < 0.75) return result;
        }
        if (!input || probe != null) return null;
        var name = new System.Text.StringBuilder(64);
        Native.GetClassName(gt.focus, name, name.Capacity);
        string cls = name.ToString();
        if (cls == "Edit" || cls.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) ||
            cls.StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase))
            return (Native.GetWindowLong(gt.focus, -16) & 0x800) == 0;    // ES_READONLY

        owner = window; focus = gt.focus; requested = now; discard = false;
        probe = Task.Run(Editable);
        return null;
    }
}

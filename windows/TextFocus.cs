using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Automation.Text;

/// Confirm editability without reading keys, values or selected text.
sealed class TextFocus
{
    struct Result
    {
        public bool? editable;
        public Native.POINT? caret, field;
    }

    Task<Result> probe;
    IntPtr owner, focus;
    double requested, next = double.PositiveInfinity;
    bool discard, retry;

    // UI Automation can call into another process. Keep it off the rendering thread,
    // with at most one request in flight, even when the foreground app hangs.
    static Result Inspect()
    {
        var result = new Result();
        try
        {
            var el = AutomationElement.FocusedElement;
            if (el == null) return result;
            var type = el.Current.ControlType;
            // Chromium exposes a plain contenteditable (including embedded live
            // chats) as Group. Only accept a group with a writable text range.
            bool group = type == ControlType.Group;
            if (!el.Current.IsEnabled || !group && type != ControlType.Edit &&
                type != ControlType.Document && type != ControlType.ComboBox)
                return new Result { editable = false };

            if (el.GetCurrentPropertyValue(ValuePattern.IsReadOnlyProperty, true) is bool readOnly)
            {
                if (readOnly) return new Result { editable = false };
                if (!group) result.editable = true;
            }

            TextPatternRange range = null;
            if (el.TryGetCurrentPattern(TextPattern.Pattern, out var pattern))
            {
                var ranges = ((TextPattern)pattern).GetSelection();
                if (group && ranges.Length == 0) return result; // editor rebuilding its line
                if (ranges.Length == 1) range = ranges[0];
                if (range != null && !result.editable.HasValue &&
                    range.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is bool ro)
                    result.editable = !ro;
            }
            if (!result.editable.HasValue) result.editable = type == ControlType.Edit;
            if (result.editable != true) return result;

            // Browsers usually have no Win32 caret. Ask for the insertion point
            // only, never the rectangles of a selection spanning a document.
            var box = el.Current.BoundingRectangle;
            bool bounded = !box.IsEmpty && box.Width > 0 && box.Height > 0;
            if (bounded && type != ControlType.Document)
                result.field = new Native.POINT { x = (int)box.Left, y = (int)box.Top };
            if (range != null && range.CompareEndpoints(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End) == 0)
            {
                var rects = range.GetBoundingRectangles();
                if (rects.Length == 1 && rects[0].Height > 0)
                {
                    var r = rects[0];
                    if (!bounded || box.IntersectsWith(r))
                    {
                        // Stay above a short, growing chat box as the line wraps.
                        double y = bounded && box.Height <= 6 * r.Height ? box.Top : r.Top;
                        result.caret = new Native.POINT { x = (int)r.Left, y = (int)y };
                    }
                }
            }
        }
        catch (Exception e) when (!(e is OutOfMemoryException)) { } // provider refreshing or unavailable
        return result;
    }

    public void Cancel() { discard = true; next = double.PositiveInfinity; }

    // null means no result yet. The caller only starts a reaction on a confirmed edit.
    public bool? Poll(IntPtr window, bool input, double now, out Native.POINT? anchor, out bool hasCaret)
    {
        anchor = null; hasCaret = false;
        if (!input && (probe == null ? now < next : !probe.IsCompleted)) return null;
        var gt = new Native.GUITHREAD { size = Marshal.SizeOf(typeof(Native.GUITHREAD)) };
        if (!Native.GetGUIThreadInfo(0, ref gt) || gt.focus == IntPtr.Zero)
        {
            Cancel();
            if (probe?.IsCompleted == true) probe = null;
            return null;
        }
        if (window != owner || gt.focus != focus)
        {
            Cancel();
            owner = window; focus = gt.focus;
        }
        if (gt.caret != IntPtr.Zero && gt.rc.b > gt.rc.t)
        {
            var p = new Native.POINT { x = gt.rc.l, y = gt.rc.t };
            if (Native.ClientToScreen(gt.caret, ref p) && Native.MonitorFromPoint(p, 0) != IntPtr.Zero) anchor = p;
        }
        // Coalesce input during a slow probe, but always sample the last edit.
        if (input) { next = now; retry = true; }
        bool? editing = null;
        if (probe?.IsCompleted == true)
        {
            var result = probe.Result;
            probe = null;
            if (!discard && now - requested < 0.75)
            {
                editing = result.editable;
                if (result.caret is Native.POINT p && Native.MonitorFromPoint(p, 0) != IntPtr.Zero) anchor = p;
                if (!editing.HasValue && retry && next > now)
                {
                    next = now + 0.06;
                    retry = false;
                }
                hasCaret = anchor.HasValue;
                if (!hasCaret && result.field is Native.POINT field && Native.MonitorFromPoint(field, 0) != IntPtr.Zero)
                    anchor = field;
            }
        }
        if (probe != null || now < next) return editing;
        double age = now - next;
        next = double.PositiveInfinity;
        if (age >= 0.75) return editing;
        var name = new System.Text.StringBuilder(64);
        Native.GetClassName(gt.focus, name, name.Capacity);
        string cls = name.ToString();
        if (cls == "Edit" || cls.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) ||
            cls.StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase))
        {
            hasCaret = anchor.HasValue;
            return (Native.GetWindowLong(gt.focus, -16) & 0x800) == 0;    // ES_READONLY
        }

        requested = now; discard = false;
        probe = Task.Run(Inspect);
        return editing;
    }
}

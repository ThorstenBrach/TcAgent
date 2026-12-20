// TcAgentBridge - the icon a TwinCAT tree path has in the Solution Explorer (TcAgent-internal#434: the tree of the window
// TcAgent Changes shows the same icons as the Solution Explorer, beside its own change mark).
//
// Read from the project hierarchies (IVsHierarchy), never through the UIHierarchy of the Solution Explorer: nothing is
// expanded or selected. The nodes are matched like FindUiItem (TcAgentBridge.cs): by the ORDER of the path segments, the
// first segment (TIPC, TINC ...) skipped, nodes in between allowed in the upper levels. Icon: VSHPROPID_IconHandle, else
// the image list of the hierarchy root with VSHPROPID_IconIndex. UI thread. Cached per path; null when there is none.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace TcAgentBridge
{
    internal static class SolutionIcons
    {
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        static DateTime cleared = DateTime.UtcNow;

        [DllImport("comctl32.dll")] static extern IntPtr ImageList_GetIcon(IntPtr himl, int i, int flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        /// <summary>The Solution Explorer icon of a raw tree path (object or folder), or null.</summary>
        internal static ImageSource For(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            if (DateTime.UtcNow - cleared > TimeSpan.FromMinutes(5)) { cache.Clear(); cleared = DateTime.UtcNow; }
            if (cache.TryGetValue(raw, out var hit)) return hit;
            ImageSource img = null;
            try { img = Find(raw.Split('^')); } catch { }
            cache[raw] = img;
            return img;
        }

        static ImageSource Find(string[] segs)
        {
            if (segs.Length < 2) return null;
            var sol = Package.GetGlobalService(typeof(SVsSolution)) as IVsSolution;
            if (sol == null) return null;
            var guid = Guid.Empty;
            if (sol.GetProjectEnum((uint)__VSENUMPROJFLAGS.EPF_LOADEDINSOLUTION, ref guid, out var en) != VSConstants.S_OK || en == null) return null;
            var roots = new List<(IVsHierarchy, uint)>();
            var arr = new IVsHierarchy[1];
            while (en.Next(1, arr, out var got) == VSConstants.S_OK && got == 1) roots.Add((arr[0], VSConstants.VSITEMID_ROOT));
            var found = Search(roots, segs, 1, 0);
            return found.H == null ? null : Icon(found.H, found.Id);
        }

        static (IVsHierarchy H, uint Id) Search(List<(IVsHierarchy H, uint Id)> items, string[] segs, int idx, int depth)
        {
            foreach (var (h, id) in items)
            {
                bool match = Is(Caption(h, id), segs[idx]);
                if (match && idx + 1 == segs.Length) return (h, id);
                if ((!match && depth > 3) || depth > 9) continue;
                var kids = Kids(h, id);
                if (match) { var r = Search(kids, segs, idx + 1, depth + 1); if (r.H != null) return r; }
                if (depth <= 3) { var r = Search(kids, segs, idx, depth + 1); if (r.H != null) return r; }
            }
            return (null, 0);
        }

        static bool Is(string n, string seg)
        {
            if (string.IsNullOrEmpty(n)) return false;
            if (string.Equals(n, seg, StringComparison.OrdinalIgnoreCase) || n.StartsWith(seg + " (", StringComparison.OrdinalIgnoreCase)) return true;
            var dot = n.LastIndexOf('.');
            if (dot > 0 && n.Substring(dot).StartsWith(".Tc", StringComparison.OrdinalIgnoreCase) && string.Equals(n.Substring(0, dot), seg, StringComparison.OrdinalIgnoreCase)) return true;
            return seg.EndsWith(" Project", StringComparison.OrdinalIgnoreCase) && string.Equals(n, seg.Substring(0, seg.Length - 8), StringComparison.OrdinalIgnoreCase);
        }

        static string Caption(IVsHierarchy h, uint id)
        {
            try
            {
                if (h.GetProperty(id, (int)__VSHPROPID.VSHPROPID_Caption, out var c) == VSConstants.S_OK && c is string s && s.Length > 0) return s;
                if (h.GetProperty(id, (int)__VSHPROPID.VSHPROPID_Name, out var n) == VSConstants.S_OK) return n as string;
            }
            catch { }
            return null;
        }

        /// <summary>The visible children; a nested project (the PLC project) is entered at its own root.</summary>
        static List<(IVsHierarchy, uint)> Kids(IVsHierarchy h, uint id)
        {
            var list = new List<(IVsHierarchy, uint)>();
            try
            {
                if (h.GetProperty(id, (int)__VSHPROPID.VSHPROPID_FirstVisibleChild, out var o) != VSConstants.S_OK) return list;
                var child = Id(o);
                int guard = 0;
                while (child != VSConstants.VSITEMID_NIL && guard++ < 2000)
                {
                    var nested = Nested(h, child);
                    list.Add(nested.H != null ? nested : (h, child));
                    if (h.GetProperty(child, (int)__VSHPROPID.VSHPROPID_NextVisibleSibling, out var s) != VSConstants.S_OK) break;
                    child = Id(s);
                }
            }
            catch { }
            return list;
        }

        static (IVsHierarchy H, uint Id) Nested(IVsHierarchy h, uint id)
        {
            var iid = typeof(IVsHierarchy).GUID;
            try
            {
                if (h.GetNestedHierarchy(id, ref iid, out var p, out var nestedId) == VSConstants.S_OK && p != IntPtr.Zero)
                {
                    try { if (Marshal.GetObjectForIUnknown(p) is IVsHierarchy n) return (n, nestedId); }
                    finally { Marshal.Release(p); }
                }
            }
            catch { }
            return (null, 0);
        }

        static uint Id(object o) => o is int i ? unchecked((uint)i) : o is uint u ? u : o is long l ? unchecked((uint)l) : VSConstants.VSITEMID_NIL;

        static ImageSource Icon(IVsHierarchy h, uint id)
        {
            try
            {
                if (h.GetProperty(id, (int)__VSHPROPID.VSHPROPID_IconHandle, out var ih) == VSConstants.S_OK && ToPtr(ih) is IntPtr hi && hi != IntPtr.Zero)
                    return FromIcon(hi, false);
                if (h.GetProperty(VSConstants.VSITEMID_ROOT, (int)__VSHPROPID.VSHPROPID_IconImgList, out var il) == VSConstants.S_OK && ToPtr(il) is IntPtr list && list != IntPtr.Zero
                    && h.GetProperty(id, (int)__VSHPROPID.VSHPROPID_IconIndex, out var ix) == VSConstants.S_OK)
                {
                    var icon = ImageList_GetIcon(list, Convert.ToInt32(ix), 0);
                    if (icon != IntPtr.Zero) return FromIcon(icon, true);
                }
            }
            catch { }
            return null;
        }

        static IntPtr? ToPtr(object o) => o is int i ? new IntPtr(i) : o is long l ? new IntPtr(l) : o is IntPtr p ? p : o is uint u ? new IntPtr(unchecked((int)u)) : (IntPtr?)null;

        static ImageSource FromIcon(IntPtr icon, bool destroy)
        {
            try
            {
                var src = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(16, 16));
                src.Freeze();
                return src;
            }
            finally { if (destroy) DestroyIcon(icon); }
        }
    }
}

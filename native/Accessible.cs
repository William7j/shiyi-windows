using System;
using System.Runtime.InteropServices;
using Accessibility;
using System.Drawing;

namespace Shiyi
{
    // IAccessible2 Text is the read-only portion of the Chromium accessibility API.
    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAccessServiceProvider
    {
        [PreserveSig] int QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    [ComImport, Guid("24FD2FFB-3AAD-4A08-8335-A3AD89C0FB4B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAccessibleText
    {
        void Reserved0();
        void Reserved1();
        [PreserveSig] int CaretOffset(out int offset);
        [PreserveSig] int CharacterExtents(int offset,int coord,out int x,out int y,out int width,out int height);
        [PreserveSig] int Selections(out int count);
        void Reserved5();
        [PreserveSig] int Selection(int index,out int start, out int end);
        [PreserveSig] int Text(int start,int end,[MarshalAs(UnmanagedType.BStr)] out string text);
        void Reserved8();
        void Reserved9();
        void Reserved10();
        void Reserved11();
        void Reserved12();
        void Reserved13();
        [PreserveSig] int Characters(out int count);
    }

    static class Accessible
    {
        [DllImport("oleacc.dll")] public static extern int AccessibleObjectFromPoint(Point point, [MarshalAs(UnmanagedType.Interface)] out IAccessible accessible, [MarshalAs(UnmanagedType.Struct)] out object child);
        [DllImport("oleacc.dll")] public static extern int WindowFromAccessibleObject(IAccessible acc,out IntPtr hwnd);
        [DllImport("oleacc.dll")] public static extern int AccessibleObjectFromWindow(IntPtr h,uint id,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IAccessible obj);
        public static T Query<T>(IAccessible obj) where T:class
        {
            if (obj is T direct) return direct;
            if (!(obj is IAccessServiceProvider service)) return null;
            var sid=typeof(IAccessible).GUID;
            var iid=typeof(T).GUID;
            return service.QueryService(ref sid,ref iid,out var result)>=0 ? result as T : null;
        }
    }
}

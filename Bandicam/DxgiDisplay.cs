using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Bandicam
{
    // Desktop Duplication uses an output index on the default D3D11 adapter.
    // Screen.AllScreens order can differ, especially on hybrid graphics laptops.
    internal sealed class DxgiDisplay
    {
        public int Index { get; private set; }
        public string DeviceName { get; private set; }
        private string label;
        public override string ToString() { return label; }

        public static DxgiDisplay[] GetDisplays()
        {
            var displays = new List<DxgiDisplay>();
            IntPtr factory = IntPtr.Zero, adapter = IntPtr.Zero;
            try
            {
                Guid id = new Guid("770AAE78-F26F-4DBA-A829-253C83D1B387");
                if (CreateDXGIFactory1(ref id, out factory) < 0) return displays.ToArray();
                // EnumAdapters, EnumOutputs and GetDesc are each the first method
                // following IUnknown and IDXGIObject in their respective vtables.
                var enumAdapter = (Enumerate)FirstDxgiMethod(factory, typeof(Enumerate));
                if (enumAdapter(factory, 0, out adapter) < 0) return displays.ToArray();
                var enumOutput = (Enumerate)FirstDxgiMethod(adapter, typeof(Enumerate));
                for (int index = 0; ; index++)
                {
                    IntPtr output;
                    if (enumOutput(adapter, index, out output) < 0) break;
                    try
                    {
                        OutputInfo info;
                        var describe = (GetDescription)FirstDxgiMethod(output, typeof(GetDescription));
                        if (describe(output, out info) >= 0 && info.Attached != 0)
                            displays.Add(new DxgiDisplay { Index = index, DeviceName = info.Name, label = string.Format("{0}  ·  {1} × {2}",
                                info.Name.Replace(@"\\.\", ""), info.Right - info.Left, info.Bottom - info.Top) });
                    }
                    finally { Marshal.Release(output); }
                }
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            finally
            {
                if (adapter != IntPtr.Zero) Marshal.Release(adapter);
                if (factory != IntPtr.Zero) Marshal.Release(factory);
            }
            return displays.ToArray();
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OutputInfo
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            public int Left, Top, Right, Bottom, Attached, Rotation;
            public IntPtr Monitor;
        }

        private static Delegate FirstDxgiMethod(IntPtr instance, Type type)
        {
            return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), 7 * IntPtr.Size), type);
        }
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int Enumerate(IntPtr self, int index, out IntPtr item);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetDescription(IntPtr self, out OutputInfo info);
        [DllImport("dxgi.dll", ExactSpelling = true)]
        private static extern int CreateDXGIFactory1(ref Guid id, out IntPtr factory);
    }
}

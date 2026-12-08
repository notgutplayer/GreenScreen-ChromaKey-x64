using System.Runtime.InteropServices;

namespace GreenScreenApp;

internal enum LibraryMode
{
    Cpp,
    Asm
}

internal static unsafe class NativeMethods
{
    [DllImport("GreenScreenCpp.dll", EntryPoint = "ProcessGreenScreen", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void ProcessGreenScreenCpp(
        byte* fgData,
        byte* bgData,
        byte* outData,
        int width,
        int rows,
        int stride,
        int threshold,
        int tolerance);

    [DllImport("GreenScreenAsm.dll", EntryPoint = "ProcessGreenScreen", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void ProcessGreenScreenAsm(
        byte* fgData,
        byte* bgData,
        byte* outData,
        int width,
        int rows,
        int stride,
        int threshold,
        int tolerance);
}

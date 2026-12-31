using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace WinArcherPet.Interop;

public sealed class GlobalMouseHook : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly NativeMethods.LowLevelMouseProc _hookProc;
    private IntPtr _hookHandle = IntPtr.Zero;
    private bool _disposed;

    public Func<int, int, bool>? ShouldSuppressClick { get; set; }
    public event Action<int, int>? LeftClick;

    public GlobalMouseHook(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _hookProc = HookCallback;
    }

    public void Start()
    {
        if (_disposed || _hookHandle != IntPtr.Zero)
        {
            return;
        }

        using Process currentProcess = Process.GetCurrentProcess();
        using ProcessModule? mainModule = currentProcess.MainModule;
        IntPtr moduleHandle = NativeMethods.GetModuleHandle(mainModule?.ModuleName);

        _hookHandle = NativeMethods.SetWindowsHookEx(
            NativeMethods.WH_MOUSE_LL,
            _hookProc,
            moduleHandle,
            0);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && wParam == (IntPtr)NativeMethods.WM_LBUTTONDOWN)
        {
            var hookStruct = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
            int x = hookStruct.pt.X;
            int y = hookStruct.pt.Y;

            if (ShouldSuppressClick?.Invoke(x, y) == true)
            {
                return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
            }

            _dispatcher.BeginInvoke(
                DispatcherPriority.Background,
                new Action(() => LeftClick?.Invoke(x, y)));
        }

        return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_hookHandle != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
    }
}

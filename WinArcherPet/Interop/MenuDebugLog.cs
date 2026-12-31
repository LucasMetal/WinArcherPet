using System.IO;

namespace WinArcherPet.Interop;

public static class MenuDebugLog
{
    public static bool Enabled { get; set; }

    public static string LogPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinArcherPet",
            "menu-debug.log");

    public static void Init()
    {
        try
        {
            string? dir = Path.GetDirectoryName(LogPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string header =
                $"=== WinArcherPet menu-debug started {DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} (UTC {DateTime.UtcNow:HH:mm:ss.fff}) pid={Environment.ProcessId} path='{Environment.ProcessPath}' ==={Environment.NewLine}";
            File.WriteAllText(LogPath, header);
        }
        catch
        {
            // Ignore logging failures.
        }
    }

    public static void Write(string message)
    {
        if (!Enabled)
        {
            return;
        }

        try
        {
            File.AppendAllText(LogPath, $"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}");
        }
        catch
        {
            // Ignore logging failures.
        }
    }

    public static string DescribeHwnd(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return "0x0";
        }

        string cls = NativeMethods.GetWindowClassName(hwnd, new char[64]);
        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        string owner = pid == (uint)Environment.ProcessId ? "(self)" : "(other)";
        return $"0x{hwnd.ToInt64():X} class='{cls}' pid={pid} {owner}";
    }

    public static string DescribeFocusState()
    {
        return $"fg=[{DescribeHwnd(NativeMethods.GetForegroundWindow())}] active=[{DescribeHwnd(NativeMethods.GetActiveWindow())}] capture=[{DescribeHwnd(NativeMethods.GetCapture())}]";
    }
}

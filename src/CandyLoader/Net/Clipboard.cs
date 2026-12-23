using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CandyLoader.Net;

/// <summary>
/// The Windows clipboard as Unicode text (CF_UNICODETEXT) through user32 and kernel32. Never throws: a failure is
/// null or false, each kind logged once. The text itself is never logged. While another program holds the
/// clipboard, opening is tried 5 times, 20 ms apart. The clipboard is always closed and memory the system did not
/// take is always freed.
/// </summary>
internal static class Clipboard
{
    private const uint CfUnicodeText = 13;
    private const uint GmemMoveable = 0x0002;
    private const int Attempts = 5;
    private const int RetryMs = 20;
    private const int MaxChars = 65536; // an invite is under 100 characters; a huge clipboard is cut, not read whole

    public static string? GetText()
    {
        try
        {
            if (!Open()) return null;
            try
            {
                IntPtr handle = GetClipboardData(CfUnicodeText);
                if (handle == IntPtr.Zero) return null; // no text on the clipboard
                IntPtr data = GlobalLock(handle);
                if (data == IntPtr.Zero) return null;
                try
                {
                    // The clipboard owns this memory: it is read, never freed. GlobalSize bounds the read.
                    int chars = (int)Math.Min((ulong)GlobalSize(handle) / 2, MaxChars);
                    var buffer = new char[chars];
                    Marshal.Copy(data, buffer, 0, chars);
                    int end = Array.IndexOf(buffer, '\0');
                    return new string(buffer, 0, end < 0 ? chars : end);
                }
                finally
                {
                    GlobalUnlock(handle);
                }
            }
            finally
            {
                CloseClipboard();
            }
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("pano okuma", e);
            return null;
        }
    }

    public static bool SetText(string text)
    {
        IntPtr memory = IntPtr.Zero;
        try
        {
            text ??= "";
            memory = GlobalAlloc(GmemMoveable, (UIntPtr)(uint)((text.Length + 1) * 2));
            if (memory == IntPtr.Zero) return false;
            IntPtr data = GlobalLock(memory);
            if (data == IntPtr.Zero) return false;
            try
            {
                Marshal.Copy(text.ToCharArray(), 0, data, text.Length);
                Marshal.WriteInt16(data, text.Length * 2, 0);
            }
            finally
            {
                GlobalUnlock(memory);
            }

            if (!Open()) return false;
            try
            {
                if (!EmptyClipboard()) return false;
                if (SetClipboardData(CfUnicodeText, memory) == IntPtr.Zero) return false;
                memory = IntPtr.Zero; // the system owns it now
                return true;
            }
            finally
            {
                CloseClipboard();
            }
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("pano yazma", e);
            return false;
        }
        finally
        {
            if (memory != IntPtr.Zero) GlobalFree(memory);
        }
    }

    private static bool Open()
    {
        IntPtr owner = Owner();
        for (int i = 0; i < Attempts; i++)
        {
            if (i > 0) Thread.Sleep(RetryMs);
            if (OpenClipboard(owner)) return true;
        }
        return false;
    }

    /// <summary>
    /// The game's window. Windows documents that with a null owner EmptyClipboard leaves the clipboard ownerless and
    /// SetClipboardData can fail, so null is only the last resort.
    /// </summary>
    private static IntPtr Owner()
    {
        IntPtr window = GetActiveWindow();
        if (window != IntPtr.Zero) return window;
        try
        {
            using var self = Process.GetCurrentProcess();
            return self.MainWindowHandle;
        }
        catch (Exception)
        {
            return IntPtr.Zero;
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr owner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetClipboardData(uint format);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetClipboardData(uint format, IntPtr memory);

    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalUnlock(IntPtr memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern UIntPtr GlobalSize(IntPtr memory);
}

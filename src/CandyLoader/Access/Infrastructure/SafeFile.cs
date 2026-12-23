#nullable enable
using System;
using System.IO;
using System.Text;

namespace CandyLoader.Access.Infrastructure;

/// <summary>File steps that never leave a half-written file behind.</summary>
public static class SafeFile
{
    /// <summary>Null when the file does not exist. Any other problem throws.</summary>
    public static string? Read(string path)
    {
        try { return File.ReadAllText(path); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    public static void WriteAtomic(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool created = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
            created = false;
        }
        finally
        {
            if (created)
            {
                try { File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    /// <summary>Keeps a damaged file as .bad, never over an earlier one. False when it could be neither moved nor copied: then leave it alone.</summary>
    public static bool SetAside(string path)
    {
        string kept = path + (File.Exists(path + ".bad") ? "." + Guid.NewGuid().ToString("N") : "") + ".bad";
        try { File.Move(path, kept); return true; }
        catch (Exception) { }
        try { File.Copy(path, kept); return true; }
        catch (Exception) { return false; }
    }
}

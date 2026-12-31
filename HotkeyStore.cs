using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

// One small, plain-text keyboard preference attached to this copy of the EXE.
internal sealed class HotkeyStore
{
    private const string StreamName = ":PiPClickThrough.Hotkey";
    private const int MaxBytes = 128;
    private readonly string executable;

    internal HotkeyStore(string executable)
    {
        this.executable = executable;
    }

    // .NET Framework's path-based FileStream rejects named streams.
    private FileStream Open(bool write)
    {
        if (!File.Exists(executable)) return null;
        const uint readAccess = 0x80000000, writeAccess = 0x40000000;
        var handle = CreateFile(executable + StreamName, write ? readAccess | writeAccess : readAccess,
            FileShare.Read, IntPtr.Zero, write ? FileMode.OpenOrCreate : FileMode.Open, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }
        try
        {
            return new FileStream(handle, write ? FileAccess.ReadWrite : FileAccess.Read);
        }
        catch
        {
            // FileStream only takes ownership after successful construction.
            handle.Dispose();
            throw;
        }
    }

    private static Keys? Parse(string text)
    {
        Keys value;
        return Enum.TryParse(text, out value) && Hotkey.Valid(value) ? (Keys?)value : null;
    }

    internal Keys? Read()
    {
        try
        {
            using (var stream = Open(false))
            {
                if (stream == null || stream.Length > MaxBytes) return null;
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                    return Parse(reader.ReadToEnd());
            }
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    internal bool Save(Keys value)
    {
        if (!Hotkey.Valid(value)) return false;
        try
        {
            using (var stream = Open(true))
            {
                if (stream == null) return false;
                var bytes = Encoding.UTF8.GetBytes(value.ToString());
                stream.Write(bytes, 0, bytes.Length);
                stream.SetLength(bytes.Length);
                stream.Flush(true);
            }
            return Read() == value;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    internal Keys Load(string legacyFile)
    {
        Keys? stored = Read();
        if (stored.HasValue) return stored.Value;
        if (legacyFile == null || !File.Exists(legacyFile)) return Hotkey.Default;

        Keys? legacy = null;
        try
        {
            var file = new FileInfo(legacyFile);
            if (file.Length > MaxBytes || (file.Attributes & FileAttributes.ReparsePoint) != 0
                || (file.Directory.Attributes & FileAttributes.ReparsePoint) != 0) return Hotkey.Default;

            string text = File.ReadAllText(legacyFile);
            legacy = Parse(text);
            // Only retire an unchanged legacy preference after a verified ADS write.
            if (legacy.HasValue && Save(legacy.Value) && File.ReadAllText(legacyFile) == text)
                File.Delete(legacyFile);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return legacy ?? Hotkey.Default;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, FileShare share,
        IntPtr security, FileMode mode, uint flags, IntPtr template);
}

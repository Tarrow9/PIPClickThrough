using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class Hotkey : IDisposable
{
    internal const Keys Default = Keys.Control | Keys.Alt | Keys.P;
    internal const Keys Modifiers = Keys.Control | Keys.Alt | Keys.Shift;
    internal static readonly Keys[] MainKeys = BuildMainKeys();
    private const int NoRepeat = 0x4000;
    private readonly IntPtr window;
    private readonly HotkeyStore store;
    private int id;

    internal Keys Current { get; private set; }
    internal bool Registered { get { return id != 0; } }

    internal Hotkey(IntPtr window, string executable, string legacyFile = null)
    {
        this.window = window;
        store = new HotkeyStore(executable);
        Current = store.Load(legacyFile);
        if (Register(1, Current)) id = 1;
    }

    private static Keys[] BuildMainKeys()
    {
        var keys = new List<Keys>();
        for (Keys k = Keys.A; k <= Keys.Z; k++) keys.Add(k);
        for (Keys k = Keys.D0; k <= Keys.D9; k++) keys.Add(k);
        for (Keys k = Keys.F1; k <= Keys.F24; k++)
            if (k != Keys.F12) keys.Add(k); // Reserved by Windows for debugging.
        for (Keys k = Keys.NumPad0; k <= Keys.NumPad9; k++) keys.Add(k);
        keys.AddRange(new[] { Keys.Space, Keys.Insert, Keys.Delete, Keys.Home, Keys.End,
            Keys.PageUp, Keys.PageDown, Keys.Left, Keys.Right, Keys.Up, Keys.Down,
            Keys.Add, Keys.Subtract, Keys.Multiply, Keys.Divide, Keys.Decimal,
            Keys.OemMinus, Keys.Oemplus, Keys.Oemcomma, Keys.OemPeriod, Keys.OemQuestion,
            Keys.OemSemicolon, Keys.OemQuotes, Keys.OemOpenBrackets, Keys.OemCloseBrackets,
            Keys.OemPipe, Keys.Oemtilde });
        return keys.ToArray();
    }

    internal static bool Valid(Keys value)
    {
        Keys key = value & Keys.KeyCode;
        return (value & ~(Modifiers | Keys.KeyCode)) == 0 && Array.IndexOf(MainKeys, key) >= 0
            && ((value & Modifiers) != 0 || (key >= Keys.F1 && key <= Keys.F24));
    }

    internal static string Format(Keys value)
    {
        Keys key = value & Keys.KeyCode;
        string name;
        switch (key)
        {
            case Keys.PageUp: name = "PageUp"; break;
            case Keys.PageDown: name = "PageDown"; break;
            case Keys.OemMinus: name = "-"; break;
            case Keys.Oemplus: name = "="; break;
            case Keys.Oemcomma: name = ","; break;
            case Keys.OemPeriod: name = "."; break;
            case Keys.OemQuestion: name = "/"; break;
            case Keys.OemSemicolon: name = ";"; break;
            case Keys.OemQuotes: name = "'"; break;
            case Keys.OemOpenBrackets: name = "["; break;
            case Keys.OemCloseBrackets: name = "]"; break;
            case Keys.OemPipe: name = "\\"; break;
            case Keys.Oemtilde: name = "`"; break;
            default:
                name = key >= Keys.D0 && key <= Keys.D9 ? (key - Keys.D0).ToString() : key.ToString();
                break;
        }
        return ((value & Keys.Control) != 0 ? "Ctrl+" : "")
            + ((value & Keys.Alt) != 0 ? "Alt+" : "")
            + ((value & Keys.Shift) != 0 ? "Shift+" : "") + name;
    }

    internal bool Matches(IntPtr messageId)
    {
        return Registered && messageId == new IntPtr(id);
    }

    private bool Register(int nextId, Keys value)
    {
        int flags = NoRepeat;
        if ((value & Keys.Alt) != 0) flags |= 1;
        if ((value & Keys.Control) != 0) flags |= 2;
        if ((value & Keys.Shift) != 0) flags |= 4;
        return RegisterHotKey(window, nextId, flags, (int)(value & Keys.KeyCode));
    }

    internal bool TryChange(Keys next, out string error, Func<bool> allowSessionOnly = null)
    {
        error = null;
        if (!Valid(next))
        {
            error = "기능 키를 제외한 키는 Ctrl, Alt, Shift 중 하나와 함께 사용해 주세요.";
            return false;
        }
        if (Registered && next == Current) return true;

        // Keep the old registration until the new key is both reserved and saved.
        int nextId = id == 1 ? 2 : 1;
        if (!Register(nextId, next))
        {
            error = Marshal.GetLastWin32Error() == 1409
                ? "이미 사용 중인 단축키예요. 다른 조합을 선택해 주세요."
                : "등록할 수 없는 단축키예요. 다른 조합을 선택해 주세요.";
            return false;
        }
        try
        {
            if (!store.Save(next) && (allowSessionOnly == null || !allowSessionOnly()))
            {
                error = "단축키를 저장하지 못해 기존 설정을 유지했어요.";
                return false;
            }
            if (Registered) UnregisterHotKey(window, id);
            id = nextId;
            Current = next;
            return true;
        }
        finally
        {
            // Release the provisional binding on cancellation or an exception.
            if (id != nextId) UnregisterHotKey(window, nextId);
        }
    }

    public void Dispose()
    {
        if (Registered) UnregisterHotKey(window, id);
        id = 0;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, int modifiers, int key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}

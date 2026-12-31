using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

// Keep WinForms' native menu navigation, accessibility, and tray positioning.
internal sealed class TrayMenu : ContextMenuStrip
{
    private readonly MenuRenderer painter;
    private readonly Font menuFont = new Font("Segoe UI", 10.5f);
    private bool systemCorners;

    internal TrayMenu()
    {
        Font = menuFont;
        ShowImageMargin = ShowCheckMargin = false;
        DropShadowEnabled = true;
        using (var g = Graphics.FromHwnd(IntPtr.Zero))
            painter = new MenuRenderer(g.DpiX / 96f);
        Renderer = painter;
    }

    protected override void OnOpening(CancelEventArgs e)
    {
        painter.SetTheme(IsDark());
        BackColor = painter.Surface;
        ForeColor = painter.Ink;
        base.OnOpening(e);
    }

    // NotifyIcon positions the popup using its size before the Opening event.
    internal void FitItems()
    {
        // Include room for the longest configured shortcut, even for OFF.
        int width = painter.Px(244);
        foreach (ToolStripItem item in Items)
        {
            var entry = item as ToolStripMenuItem;
            if (entry == null) continue;
            int needed = painter.Px(60) + TextRenderer.MeasureText(entry.Text, Font).Width;
            if (!string.IsNullOrEmpty(entry.ShortcutKeyDisplayString))
                needed += painter.Px(22) + TextRenderer.MeasureText(entry.ShortcutKeyDisplayString, Font).Width;
            width = Math.Max(width, needed);
        }
        SuspendLayout();
        MinimumSize = new Size(width, 0);
        if (Items.Count != 0)
        {
            Items[0].Margin = new Padding(0, painter.Px(3), 0, 0);
            Items[Items.Count - 1].Margin = new Padding(0, 0, 0, painter.Px(3));
        }
        foreach (ToolStripItem item in Items)
        {
            item.AutoSize = false;
            item.Size = new Size(width, painter.Px(item is ToolStripSeparator ? 9 : item.Enabled ? 36 : 40));
        }
        ResumeLayout(true);
    }

    private static bool IsDark()
    {
        // Some desktop themes supply dark system colors independently of the app setting.
        if (SystemColors.Window.GetBrightness() < 0.5f) return true;
        try
        {
            const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
            return Equals(Registry.GetValue(key, "AppsUseLightTheme", 1), 0);
        }
        catch (System.Security.SecurityException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (System.IO.IOException) { return false; }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        const int cornerPreference = 33;
        int round = 2;
        systemCorners = DwmSetWindowAttribute(Handle, cornerPreference, ref round, sizeof(int)) == 0;
        UpdateCorners();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateCorners();
    }

    private void UpdateCorners()
    {
        if (systemCorners || painter == null || !IsHandleCreated || Width < 20 || Height < 20) return;
        using (var path = MenuRenderer.RoundRect(ClientRectangle, painter.Px(8)))
            Region = new Region(path);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        menuFont.Dispose();
        if (painter != null) painter.Dispose();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}

internal sealed class MenuRenderer : ToolStripRenderer, IDisposable
{
    private readonly float scale;
    private readonly Font symbols;
    private readonly Font detail = new Font("Segoe UI", 9.75f);
    private Color hover, line, muted, accent, border;
    internal Color Surface { get; private set; }
    internal Color Ink { get; private set; }

    internal MenuRenderer(float scale)
    {
        this.scale = scale;
        symbols = new Font("Segoe Fluent Icons", 12f);
        if (symbols.Name != "Segoe Fluent Icons")
        {
            symbols.Dispose();
            symbols = new Font("Segoe MDL2 Assets", 12f);
        }
    }

    internal int Px(int dip) { return (int)Math.Round(dip * scale); }

    internal void SetTheme(bool dark)
    {
        Surface = dark ? Color.FromArgb(44, 44, 44) : Color.FromArgb(249, 249, 249);
        Ink = dark ? Color.White : Color.FromArgb(26, 26, 26);
        muted = dark ? Color.FromArgb(201, 201, 201) : Color.FromArgb(92, 92, 92);
        hover = dark ? Color.FromArgb(61, 61, 61) : Color.FromArgb(234, 234, 234);
        line = dark ? Color.FromArgb(66, 66, 66) : Color.FromArgb(226, 226, 226);
        border = dark ? Color.FromArgb(76, 76, 76) : Color.FromArgb(214, 214, 214);
        accent = dark ? Color.FromArgb(96, 205, 255) : Color.FromArgb(0, 103, 192);
        if (SystemInformation.HighContrast)
        {
            Surface = SystemColors.Menu;
            Ink = muted = accent = line = border = SystemColors.MenuText;
            hover = SystemColors.Highlight;
        }
    }

    internal static GraphicsPath RoundRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        e.Graphics.Clear(Surface);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        var bounds = e.ToolStrip.ClientRectangle;
        bounds.Width--;
        bounds.Height--;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var edge = RoundRect(bounds, Px(8)))
        using (var pen = new Pen(border)) e.Graphics.DrawPath(pen, edge);
    }

    private void Divider(Graphics g, int width, int y)
    {
        using (var pen = new Pen(line)) g.DrawLine(pen, Px(10), y, width - Px(10), y);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        Divider(e.Graphics, e.Item.Width, e.Item.Height / 2);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var item = e.Item;
        if (!item.Enabled)
        {
            Divider(e.Graphics, item.Width, item.Height - Px(4));
            return;
        }
        if (!item.Selected) return;
        var bounds = new Rectangle(Px(5), Px(1), item.Width - Px(10), item.Height - Px(2));
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = RoundRect(bounds, Px(4)))
        using (var fill = new SolidBrush(hover)) e.Graphics.FillPath(fill, path);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        var item = (ToolStripMenuItem)e.Item;
        bool secondary = !item.Enabled || e.Text != item.Text;
        bool highlighted = item.Enabled && item.Selected && SystemInformation.HighContrast;
        var ink = highlighted ? SystemColors.HighlightText : secondary ? muted : Ink;
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
            | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        var bounds = new Rectangle(Px(44), 0, item.Width - Px(62), item.Height);
        if (!item.Enabled) bounds.Height -= Px(5);
        if (e.Text != item.Text) flags |= TextFormatFlags.Right;
        TextRenderer.DrawText(e.Graphics, e.Text, secondary ? detail : item.Font, bounds, ink, flags);
        if (e.Text != item.Text) return;

        var mark = new Rectangle(Px(10), 0, Px(26), bounds.Height);
        if (!item.Enabled)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var dot = new SolidBrush(item.Tag is Color ? (Color)item.Tag : muted))
                e.Graphics.FillEllipse(dot, Px(19), (mark.Height - Px(8)) / 2, Px(8), Px(8));
            return;
        }
        string glyph = item.Checked ? "\uE73E" : item.Tag as string;
        if (glyph != null)
            TextRenderer.DrawText(e.Graphics, glyph, symbols, mark, item.Checked && !highlighted ? accent : ink,
                flags | TextFormatFlags.HorizontalCenter);
    }

    public void Dispose()
    {
        symbols.Dispose();
        detail.Dispose();
    }
}

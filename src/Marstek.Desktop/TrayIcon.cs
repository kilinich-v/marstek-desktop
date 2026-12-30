using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace Marstek.Desktop;

/// <summary>Tray icon that shows the charge as a number.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon = new() { Visible = true };
    private (string, Color)? _drawn;

    public TrayIcon(Action open, Action refresh, Action exit)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Відкрити", null, (_, _) => open());
        menu.Items.Add("Оновити зараз", null, (_, _) => refresh());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Вийти", null, (_, _) => exit());
        _icon.ContextMenuStrip = menu;
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) open(); };
        Update(null, true, "Marstek: пошук станції");
    }

    public void Update(double? soc, bool stale, string tooltip)
    {
        // Windows limits the tooltip to 127 characters.
        _icon.Text = tooltip.Length <= 127 ? tooltip : tooltip[..127];
        var text = soc is { } s ? Math.Round(s).ToString("0") : "–";
        var color = stale || soc is null ? Color.FromArgb(0x66, 0x66, 0x66)
            : soc <= 15 ? Color.FromArgb(0xdc, 0x3c, 0x3d)
            : Color.FromArgb(0x1b, 0x64, 0xbe);
        if (_drawn == (text, color)) return;
        _drawn = (text, color);

        var old = _icon.Icon;
        _icon.Icon = Draw(text, color);
        old?.Dispose();
    }

    public void Notify(string title, string text) => _icon.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.Info);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }

    internal static Icon Draw(string text, Color background)
    {
        const int size = 32;
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var tile = new GraphicsPath();
            const int r = 10;
            tile.AddArc(0, 0, r, r, 180, 90);
            tile.AddArc(size - 1 - r, 0, r, r, 270, 90);
            tile.AddArc(size - 1 - r, size - 1 - r, r, r, 0, 90);
            tile.AddArc(0, size - 1 - r, r, r, 90, 90);
            tile.CloseFigure();
            using var fill = new SolidBrush(background);
            g.FillPath(fill, tile);

            using var family = new FontFamily("Segoe UI");
            using var glyphs = new GraphicsPath();
            glyphs.AddString(text, family, (int)FontStyle.Bold, text.Length > 2 ? 18 : 26, PointF.Empty, StringFormat.GenericTypographic);
            var b = glyphs.GetBounds();
            using var center = new Matrix();
            center.Translate((size - 1) / 2f - b.X - b.Width / 2, (size - 1) / 2f - b.Y - b.Height / 2);
            glyphs.Transform(center);
            g.FillPath(Brushes.White, glyphs);
        }
        var handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally { DestroyIcon(handle); }
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint handle);
}

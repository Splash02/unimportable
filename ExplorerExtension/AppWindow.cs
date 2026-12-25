using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using static Unimportable.Poster;

namespace Unimportable;

internal sealed class AppWindow : Form
{
    private const int Page = 600;
    private const int PageHeight = 527;
    private const int CloseInset = 12;
    private const int CloseSize = 36;
    private const int ActionY = PageHeight - 91;
    private const int BodyTop = 143;
    private const int BodyHeight = ActionY - 24 - BodyTop;
    private const int MarginX = 44;
    private const int Content = Page - 2 * MarginX;
    private const int Half = (Content - 14) / 2;
    private const int RightColumn = Page - MarginX - Half;
    private readonly string section;
    private string headline;
    private readonly PosterButton closeButton;
    private readonly System.Windows.Forms.Timer motion = new() { Interval = 16 };
    private readonly Stopwatch clock = new();
    private float progress = 1;
    private bool busy;
    private Action<Graphics>? artwork;
    private float ScaleFactor => DeviceDpi / 96f;

    private AppWindow(string section, string headline)
    {
        this.section = section;
        this.headline = headline;
        Text = "unimportable";
        AccessibleName = headline;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = MinimizeBox = false;
        DoubleBuffered = true;
        BackColor = Cream;
        ForeColor = Pink;
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        ClientSize = new Size(Px(Page), Px(PageHeight));
        closeButton = new PosterButton("Close", close: true);
        var inset = Px(CloseInset);
        var size = Px(CloseSize);
        closeButton.Bounds = new Rectangle(ClientSize.Width - inset - size, inset, size, size);
        closeButton.Click += (_, _) => Close();
        Controls.Add(closeButton);
        motion.Tick += (_, _) =>
        {
            var t = Math.Min(1, clock.ElapsedMilliseconds / 290f);
            progress = 1 - MathF.Pow(1 - t, 3);
            Invalidate(new Rectangle(0, 0, Width, Px(129)));
            if (t >= 1)
                motion.Stop();
        };
    }

    private int Px(float value) => (int)Math.Round(value * ScaleFactor);

    private T Place<T>(T control, int x, int y, int width, int height) where T : Control
    {
        control.Bounds = new Rectangle(Px(x), Px(y), Px(x + width) - Px(x), Px(y + height) - Px(y));
        Controls.Add(control);
        return control;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        AnimateHeadline();
    }

    private void AnimateHeadline()
    {
        if (!SystemInformation.IsMenuAnimationEnabled)
            return;
        progress = 0;
        clock.Restart();
        motion.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            motion.Dispose();
        base.Dispose(disposing);
    }

    protected override void WndProc(ref Message message)
    {
        base.WndProc(ref message);
        if (message.Msg == 0x84 && message.Result == 1 && PointToClient(Cursor.Position).Y < Px(129))
            message.Result = 2;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (busy)
            e.Cancel = true;
        base.OnFormClosing(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Cream);
        Begin(g, ScaleFactor);
        var brand = headline == "unimportable";
        var watermark = section switch
        {
            "extension setup" => "SETUP",
            "explorer extension" => "OPTIONS",
            "uninstall" => "REMOVE",
            _ => "RESULTS"
        };
        var saved = g.Save();
        g.SetClip(new RectangleF(4, 4, Page - 8, PageHeight - 8));
        Poster.Text(g, watermark, Color.FromArgb(33, Pink), new(137, -54, 393, 82),
            stretch: true, stroke: 3.5f);
        Shape(g, Pink, new(14, 14), new(101, 14), new(14, 101));
        Poster.Text(g, $"v{Setup.Version}", Cream, new(20, 23, 50, 13), stretch: true, spacing: 4);
        var closeCenter = (closeButton.Left + closeButton.Width / 2f) / ScaleFactor;
        for (var i = 0; i < 4; i++)
            Plus(g, closeCenter, 63 + 18 * i, 9);
        Footer(g);
        g.Restore(saved);
        using var border = new Pen(Pink, 5);
        g.DrawRectangle(border, 2.5f, 2.5f, Page - 5, PageHeight - 5);

        saved = g.Save();
        g.SetClip(new RectangleF(64, 40, 478, 88));
        g.TranslateTransform(-25 * (1 - progress), 0);
        var width = Math.Clamp(headline.Length * 27, 247, 454);
        if (brand)
            Poster.Text(g, "UNIMPORTABLE", Pink, new(91, 48, 418, 38), stretch: true, slant: .32f, stroke: 1.6f, spacing: 2);
        else
            Poster.Text(g, headline.ToUpperInvariant(), Pink, new((Page - width) / 2f, 49, width, 36),
                stretch: true, slant: .26f, spacing: 2);
        Poster.Text(g, $"[{section}]", Pink, new(130, 94, 340, 23), slant: .28f, spacing: 6);
        g.Restore(saved);
        artwork?.Invoke(g);
    }

    private void Footer(Graphics g)
    {
        var y = PageHeight - 28;
        using var line = new Pen(Pink, 1);
        for (var i = 0; i < 4; i++)
        {
            var x = 22 + 17 * i;
            g.DrawRectangle(line, x, y, 11, 11);
            g.DrawLine(line, x, y, x + 11, y + 11);
        }

        using var corner = new GraphicsPath();
        corner.AddPolygon(new PointF[] { new(Page - 109, PageHeight), new(Page, PageHeight - 109), new(Page, PageHeight) });
        using var fill = new SolidBrush(Pink);
        g.FillPath(fill, corner);
        g.SetClip(corner, CombineMode.Intersect);
        for (var i = 1; i <= 5; i++)
            Poster.Text(g, "ADD", Cream, new(Page - 85, PageHeight - 7 - i * 21, 76, 18),
                stretch: true, stroke: 1, spacing: 3);
    }

    private static void Section(Graphics g, string number, string title, int y)
    {
        Poster.Text(g, number, Pink, new(MarginX + 4, y, 44, 27), stretch: true, slant: .19f);
        Poster.Text(g, "// " + title + ".", Pink, new(MarginX + 57, y + 3, 325, 25), false, false, spacing: 8, uniform: true);
    }

    private PosterButton ActionButton(string text, int x, int y, int width, int height = 50)
        => Place(new PosterButton(text), x, y, width, height);

    private (PosterButton Cancel, PosterButton Apply) Pair(string title)
    {
        const int width = Half - 31;
        var cancel = ActionButton("Cancel", MarginX + 31, ActionY, width);
        var apply = ActionButton(title, RightColumn, ActionY, width);
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        AcceptButton = apply;
        return (cancel, apply);
    }

    private void Single(string title)
    {
        var button = ActionButton(title, (Page - Half) / 2, ActionY, Half);
        button.DialogResult = DialogResult.OK;
        AcceptButton = CancelButton = button;
        ActiveControl = button;
    }

    private void Details(string message, int y, int height, bool scroll = false, int width = Content)
    {
        var font = new Font(Regular, Px(21), FontStyle.Regular, GraphicsUnit.Pixel);
        var measured = TextRenderer.MeasureText(message, font, new Size(Px(width) - 12, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
        if (measured.Height < Px(height) && measured.Width < Px(width))
        {
            Place(new Label
            {
                Text = message, BackColor = Cream, ForeColor = Pink, Font = font, UseMnemonic = false,
                TextAlign = scroll ? ContentAlignment.TopLeft : ContentAlignment.MiddleCenter
            }, (Page - width) / 2, y, width, height);
            return;
        }
        Place(new TextBox
        {
            Text = message, Font = font, BackColor = Cream, ForeColor = Pink, BorderStyle = BorderStyle.None,
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, TabStop = false
        }, (Page - width) / 2, y, width, height);
    }

    private (ArchiveToggle Archives, ArchiveToggle Videos) Options(AppConfig config, int x, int y, int spacing)
    {
        var width = Page - x * 2;
        var archives = Place(new ArchiveToggle("Delete archives after successful import", config.DeleteSourceArchive), x, y, width, 40);
        var videos = Place(new ArchiveToggle("Skip videos", config.DeleteVideoFiles), x, y + spacing, width, 40);
        return (archives, videos);
    }

    internal static AppWindow About() => About(AppConfig.Read(AppContext.BaseDirectory), (archives, videos) => Setup.SaveSettings(archives, videos));

    internal static AppWindow About(AppConfig config, Action<bool, bool> save)
    {
        var form = new AppWindow("explorer extension", "unimportable");
        var (archives, videos) = form.Options(config, 94, 227, 60);
        foreach (var toggle in new[] { archives, videos })
        {
            toggle.Click += (_, _) =>
            {
                try { save(archives.Checked, videos.Checked); }
                catch (Exception error)
                {
                    toggle.Checked = !toggle.Checked;
                    using var notice = Notice("Setting not saved", error.Message);
                    notice.ShowDialog(form);
                }
            };
        }
        form.Details($"Made With ♥ by {Setup.Publisher}", ActionY + 6, 38, width: 340);
        form.KeyPreview = true;
        form.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) form.Close(); };
        return form;
    }

    internal static AppWindow Installer()
    {
        var form = new AppWindow("extension setup", "unimportable");
        form.artwork = g =>
        {
            Section(g, "01", "install folder", 140);
            using var pen = new Pen(Pink, 1.7f);
            g.DrawLine(pen, MarginX + 5, 210, 418, 210);
            Section(g, "02", "explorer menu", 234);
        };
        var location = form.Place(new TextBox
        {
            Text = Setup.DefaultDirectory, BorderStyle = BorderStyle.None, BackColor = Cream,
            ForeColor = Pink, Font = new Font(Regular, form.Px(19), FontStyle.Regular, GraphicsUnit.Pixel),
            AccessibleName = "Installation folder"
        }, 51, 179, 365, 25);
        var browse = form.ActionButton("Browse", 428, 173, 130, 40);
        browse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog
            {
                InitialDirectory = location.Text, Description = "Choose installation folder", UseDescriptionForTitle = true
            };
            if (dialog.ShowDialog(form) == DialogResult.OK)
                location.Text = dialog.SelectedPath;
        };

        var modern = form.Place(new MenuChoice("Windows 11", Setup.ModernAvailable ? "Direct right-click menu" : "Requires Windows 11"),
            MarginX, 271, Half, 70);
        var classic = form.Place(new MenuChoice("Windows 10", "Classic menu only"), RightColumn, 271, Half, 70);
        modern.Enabled = Setup.ModernAvailable;
        modern.Checked = modern.Enabled;
        classic.Checked = !modern.Checked;
        var (archives, videos) = form.Options(new AppConfig(), MarginX, 347, 42);
        var (_, install) = form.Pair("Install");
        string? updateFolder = null;
        void CheckFolder()
        {
            string? existing = null;
            var config = new AppConfig();
            try
            {
                var path = location.Text.Trim().Trim('"');
                if (Path.IsPathFullyQualified(path))
                {
                    var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
                    if (Setup.IsInstallation(folder))
                    {
                        existing = folder;
                        config = Setup.ReadConfig(folder);
                    }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
            {
                existing = null;
            }
            if (string.Equals(existing, updateFolder, StringComparison.OrdinalIgnoreCase))
                return;
            updateFolder = existing;
            modern.Checked = modern.Enabled && config.ExplorerPackage;
            classic.Checked = !modern.Checked;
            archives.Checked = config.DeleteSourceArchive;
            videos.Checked = config.DeleteVideoFiles;
            install.Text = install.AccessibleName = existing == null ? "Install" : "Update";
        }
        location.TextChanged += (_, _) => CheckFolder();
        CheckFolder();
        install.Click += async (_, _) =>
        {
            if (form.busy)
                return;
            var folder = location.Text.Trim().Trim('"');
            var direct = modern.Checked;
            var deleteArchives = archives.Checked;
            var deleteVideos = videos.Checked;
            form.busy = true;
            form.UseWaitCursor = true;
            form.Enabled = false;
            var updating = updateFolder != null;
            install.Text = updating ? "Updating…" : "Installing…";
            install.Refresh();
            try
            {
                var success = await Task.Run(() => Setup.Install(folder, direct, deleteArchives, deleteVideos));
                form.ShowInstalled(success, direct, updating);
            }
            catch (Exception error)
            {
                form.busy = false;
                form.Enabled = true;
                install.Text = updating ? "Update" : "Install";
                form.UseWaitCursor = false;
                using var notice = Notice("Setup failed", error.Message);
                notice.ShowDialog(form);
            }
        };
        form.ActiveControl = install;
        return form;
    }

    private void ShowInstalled(bool success, bool direct, bool updating)
    {
        SuspendLayout();
        AcceptButton = CancelButton = null;
        ActiveControl = null;
        foreach (var control in Controls.Cast<Control>().ToArray())
            if (control != closeButton)
                control.Dispose();
        artwork = null;
        headline = updating ? "Updated!" : "Installed!";
        AccessibleName = headline;
        var hint = !success ? "The direct menu was unavailable. Choose Show more options → Add to UNBEATABLE." :
            direct ? "Right-click an archive and choose Add to UNBEATABLE." :
            "Choose Add to UNBEATABLE from the classic right-click menu.";
        Details("unimportable is ready.\r\n" + hint, BodyTop, BodyHeight);
        busy = false;
        UseWaitCursor = false;
        Enabled = true;
        Single("Done");
        ResumeLayout();
        AnimateHeadline();
        Invalidate();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        BringToFront();
        Activate();
        if (Visible && ActiveForm != this && !TopMost)
        {
            TopMost = true;
            TopMost = false;
        }
    }

    internal static AppWindow Report(ImportResult result)
    {
        if (result.Added.Count == 0 && result.Skipped.Count == 1 && result.Skipped[0].EndsWith(DesktopImport.NoMap, StringComparison.Ordinal))
            return Notice("Not a beatmap", result.Skipped[0][..^(DesktopImport.NoMap.Length + 3)]);

        var groups = new List<string>();
        if (result.Added.Count > 0)
            groups.Add(string.Join("\r\n", result.Added));
        if (result.Skipped.Count > 0)
            groups.Add("Not imported\r\n" + string.Join("\r\n", result.Skipped));
        if (result.Kept.Count > 0)
            groups.Add("Imported, but original archive kept\r\n" + string.Join("\r\n", result.Kept));
        var heading = result.Added.Count == 0 ? "Nothing imported" :
            result.Skipped.Count == 0 ? "Added to UNBEATABLE" : $"{result.Added.Count} added · {result.Skipped.Count} skipped";
        return Notice(heading, string.Join("\r\n\r\n", groups));
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private readonly record struct PropertyKey(Guid Format, uint Id);

    [StructLayout(LayoutKind.Sequential, Size = 24)]
    private struct PropVariant
    {
        public long Type;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Value;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(in PropertyKey key, nint value);
        [PreserveSig] int SetValue(in PropertyKey key, in PropVariant value);
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetPropertyStoreForWindow(nint window, in Guid iid, out IPropertyStore store);

    private void SetTaskbarId(string? id)
    {
        if (SHGetPropertyStoreForWindow(Handle, typeof(IPropertyStore).GUID, out var store) < 0)
            return;
        var key = new PropertyKey(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);
        var value = id == null ? default : new PropVariant { Type = (long)VarEnum.VT_LPWSTR, Value = id };
        try { store.SetValue(key, value); }
        finally { Marshal.ReleaseComObject(store); }
    }

    internal static AppWindow Notice(string title, string message)
    {
        var lines = message.Split('\n').Sum(line => 1 + line.Length / 42);
        var form = new AppWindow("unimportable", title);
        form.HandleCreated += (_, _) => form.SetTaskbarId("Splash02.unimportable");
        form.HandleDestroyed += (_, _) => form.SetTaskbarId(null);
        form.Details(message, BodyTop, BodyHeight, lines >= 9);
        form.Single("OK");
        return form;
    }

    internal static AppWindow Removal()
    {
        return RemovalPrompt("Remove unimportable?", "Remove");
    }

    private static AppWindow RemovalPrompt(string message, string action, bool updating = false)
    {
        var form = new AppWindow(updating ? "extension setup" : "uninstall", "unimportable");
        form.Details(message, BodyTop, BodyHeight);
        var (cancel, remove) = form.Pair(action);
        remove.DialogResult = DialogResult.OK;
        form.AcceptButton = cancel;
        form.ActiveControl = cancel;
        return form;
    }

    internal static bool ConfirmExplorerRestart(bool updating = false)
    {
        var operation = updating ? "updating" : "uninstalling";
        using var form = RemovalPrompt($"Restart Windows Explorer to finish {operation}?\r\n\r\n" +
            "Explorer is still using the menu extension. Folder windows may close and the taskbar will disappear briefly. " +
            "Finish any file transfers first.", "Restart Explorer", updating);
        return form.ShowDialog() == DialogResult.OK;
    }

    internal static bool RetryRemoval(bool updating = false)
    {
        using var form = RemovalPrompt("Windows is still using ExplorerCommand.dll.\r\n\r\n" +
            "Close any open context menus. If the file stays in use, restart Windows Explorer in Task Manager, then try again.", "Retry", updating);
        return form.ShowDialog() == DialogResult.OK;
    }

    internal static bool ConfirmRemoval()
    {
        using var form = Removal();
        return form.ShowDialog() == DialogResult.OK;
    }
}

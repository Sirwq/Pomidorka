using System.Runtime.InteropServices;

sealed partial class TimerWindow
{
    readonly NotifyIcon trayIcon = new() { Text = "Помидорка" };
    readonly ContextMenuStrip trayMenu = new();
    bool hiding;
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint FindWindow(string className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint FindWindowEx(nint parent, nint after, string className, string? title);

    Rectangle TrayDestination()
    {
        var bar = FindWindow("Shell_TrayWnd", null);
        var area = Screen.FromHandle(Handle).WorkingArea;
        if (bar != 0) {
            var notify = FindWindowEx(bar, 0, "TrayNotifyWnd", null);
            if (notify != 0) {
                var bounds = System.Windows.Forms.Screen.FromHandle(notify).Bounds;
                var point = new System.Drawing.Point();
                if (ClientToScreen(notify, ref point) && bounds.Contains(point))
                    return new Rectangle(point.X,point.Y,32,16);
            }
        }
        return new Rectangle(area.Right - 48, area.Bottom - 26, 32, 16);
    }

    [DllImport("user32.dll")]
    static extern bool ClientToScreen(nint window, ref Point point);

    // Animate a frozen copy so the real window never changes size, DPI or layout.
    sealed class TrayPreview : Form
    {
        protected override bool ShowWithoutActivation => true;
        public TrayPreview(Image image)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            BackgroundImage = image;
            BackgroundImageLayout = ImageLayout.Stretch;
        }
    }

    async Task AnimateToTray()
    {
        if (hiding || closed || !Visible) return;
        hiding = true;
        try {
            using var png = new MemoryStream();
            await web.CoreWebView2.CapturePreviewAsync(
                Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, png);
            if (closed || !Visible || compact || WindowState == FormWindowState.Minimized) return;
            png.Position = 0;
            using var image = Image.FromStream(png);
            var start = Bounds;
            var end = TrayDestination();
            if (smoke) end.Location = start.Location;
            using var preview = new TrayPreview(image) { Bounds = start, TopMost = true, Opacity = Opacity };
            preview.Show();
            preview.Update();
            HideToTray();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!closed && !Visible && clock.ElapsedMilliseconds < 300) {
                var t = clock.Elapsed.TotalMilliseconds / 300;
                var ease = t*t*(3-2*t);
                int Mix(int a, int b) => (int)Math.Round(a+(b-a)*ease);
                preview.Bounds = new Rectangle(Mix(start.X,end.X), Mix(start.Y,end.Y),
                    Mix(start.Width,end.Width), Mix(start.Height,end.Height));
                preview.Opacity = Opacity * Math.Clamp((1-t)*3,0,1);
                await Task.Delay(12);
            }
        } catch (Exception ex) {
            if (smoke) { Fail(ex); return; }
            if (!closed && !trayIcon.Visible && Visible) HideToTray();
        } finally { hiding = false; }
    }

    void InitializeTray()
    {
        trayMenu.Items.Add("Открыть", null, (_, _) => RestoreFromTray());
        trayMenu.Items.Add("Выход", null, (_, _) => BeginInvoke(Close));
        trayIcon.ContextMenuStrip = trayMenu;
        trayIcon.MouseClick += TrayClick;
    }

    void HideToTray()
    {
        if (closed || !Visible) return;
        trayIcon.Icon = Icon;
        trayIcon.Visible = true;
        // Hide keeps the HWND, the child WebView and the native timer alive.
        Hide();
    }

    void TrayClick(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) RestoreFromTray();
    }

    void RestoreFromTray()
    {
        if (closed || !trayIcon.Visible) return;
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Show();
        Activate();
        trayIcon.Visible = false;
    }

    void DisposeTray()
    {
        trayIcon.Visible = false;
        trayIcon.Dispose();
        trayMenu.Dispose();
    }

    async Task CheckTray()
    {
        var original = Bounds;
        await Check("void 0","(()=>{const a=select('#actions').getBoundingClientRect(),b=select('#tray').getBoundingClientRect();return a.top===b.top && a.bottom===b.bottom && Math.abs(a.left-(innerWidth-b.right))<1 && select('figure').getBoundingClientRect().bottom<=a.top+1})()");
        var point = await web.ExecuteScriptAsync("(()=>{const b=select('#tray').getBoundingClientRect();return {type:'mouseMoved',x:b.x+10,y:b.y+10}})()");
        await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",point);
        await Check("void 0","!hint.hidden && hint.textContent===select('#tray').ariaLabel && hint.getBoundingClientRect().right<=innerWidth");
        await CaptureWindow("tray-hover");
        await web.ExecuteScriptAsync("select('#tray').click()");
        for (int i = 0; (Visible || hiding) && i < 50; i++) await Task.Delay(60);
        if (Visible || !trayIcon.Visible || trayIcon.Icon == null || !pulse.Enabled)
            throw new Exception("Hide to tray interrupted the timer or failed to show the icon");
        TrayClick(trayIcon, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
        if (!Visible || trayIcon.Visible || Bounds != original || !pulse.Enabled)
            throw new Exception("Tray click failed to restore the running timer");
        await Check("void 0", "timer.state==='work'");
        await Check("window.chrome.webview.postMessage('tray instant')","timer.state==='work'");
        if (Visible || hiding || !trayIcon.Visible) throw new Exception("Instant hide failed");
        RestoreFromTray();
    }
}

using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var linuxPath = args is ["--rattle-wsl", var path] ? path : null;
        Application.Run(new TimerWindow(args.Contains("--smoke"), linuxPath));
    }
}

sealed partial class TimerWindow : Form
{
    static readonly Size DefaultWindowSize = new(390, 630), MinimumWindowSize = new(330, 510);
    const int HTCAPTION = 2, WS_THICKFRAME = 0x40000, WS_CAPTION = 0xc00000;
    const int WS_EX_LAYERED = 0x80000;
    const int DWMWA_NCRENDERING_POLICY = 2;
    const int DWMNCRP_USEWINDOWSTYLE = 0, DWMNCRP_DISABLED = 1;
    const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2;
    const int DWMWA_BORDER_COLOR = 34, DWMWA_COLOR_NONE = -2;
    readonly string profile;
    readonly WebView2 web = new() { Dock = DockStyle.Fill };
    readonly Process engine = new();
    readonly SemaphoreSlim gate = new(1);
    readonly System.Windows.Forms.Timer pulse = new() { Interval = 200 };
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly string folder = AppContext.BaseDirectory;
    readonly bool smoke;
    readonly string? linuxPath;
    bool closed, started, pageReady, compact, pinned, restoreMaximized, switchingMode;
    bool soundEnabled = true, finished, systemCorners;
    int testChimes, testResizeHit;
    Rectangle normalBounds;
    string? lastMode;
    string page = "";
    public TimerWindow(bool smoke, string? linuxPath)
    {
        this.smoke = smoke;
        profile = smoke ? Path.Combine(Path.GetTempPath(), "Pomodoro-test-"+Guid.NewGuid())
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PomidorKa");
        this.linuxPath = linuxPath;
        Text = "Помидорка · " + (linuxPath != null ? "Rattle (WSL)" : File.ReadAllText(Path.Combine(folder, "engine.txt")).Trim());
        AutoScaleDimensions = new SizeF(96,96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.None;
        Size = DefaultWindowSize;
        MinimumSize = MinimumWindowSize;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(27,27,56);
        web.DefaultBackgroundColor = BackColor;
        Controls.Add(web);
        InitializeTray();
        Resize += (_,_) => UpdateWindowMode();
        ResizeEnd += (_,_) => SaveWindowSize();
        DpiChanged += (_,_) => UpdateWindowMode();
        if (smoke) { ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Location = new Point(-5000,-5000); }
        Shown += async (_,_) => await Init();
        pulse.Tick += async (_,_) => { if (gate.CurrentCount != 0) await Request("tick"); };
        FormClosed += (_,_) => {
            closed = true;
            pulse.Dispose();
            DisposeTray();
            StopAudio();
            if (started && !engine.HasExited) { engine.StandardInput.Close(); if (!engine.WaitForExit(300)) engine.Kill(); }
            engine.Dispose();
        };
    }

    [DllImport("user32.dll")]
    static extern bool ReleaseCapture();
    [DllImport("user32.dll")]
    static extern nint SendMessage(nint hwnd, int message, nint wParam, nint lParam);
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);

    // Keep Windows' native sizing loop, but give WebView2 the whole frame.
    protected override CreateParams CreateParams
    {
        get {
            var cp = base.CreateParams;
            cp.Style |= WS_THICKFRAME;
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_NCCALCSIZE = 0x83, WM_SYSCOMMAND = 0x112, SC_SIZE = 0xF000;
        if (m.Msg == WM_NCCALCSIZE) { m.Result = 0; return; }
        // The frame enables DWM corners, but the mini-timer stays fixed-size.
        if (compact && m.Msg == WM_SYSCOMMAND && (m.WParam & 0xFFF0) == SC_SIZE) {
            m.Result = 0;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyWindowFrame();
        UpdateWindowMode();
    }

    void ApplyWindowFrame()
    {
        bool Set(int attribute, int value) =>
            DwmSetWindowAttribute(Handle, attribute, ref value, sizeof(int)) == 0;

        // Keep DWM's antialiased edge in both sizes. A custom HWND region
        // prevents native rounding, so use one only on older Windows builds.
        if (Region != null) Region = null;
        systemCorners = Set(DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUND);
        Set(DWMWA_NCRENDERING_POLICY, systemCorners ? DWMNCRP_USEWINDOWSTYLE : DWMNCRP_DISABLED);
        Set(DWMWA_BORDER_COLOR, DWMWA_COLOR_NONE);
    }

    void SetWindowOpacity(double opacity)
    {
        bool layered = Opacity < 1;
        if (opacity == 1) AllowTransparency = false;
        else Opacity = opacity;
        if (layered == (Opacity < 1)) return;
        // Changing WS_EX_LAYERED can reset DWM's frame decisions.
        ApplyWindowFrame();
        UpdateWindowMode();
    }

    void DragWindow(int hit)
    {
        if (hit != HTCAPTION) {
            if (compact || switchingMode || WindowState != FormWindowState.Normal) return;
            if (smoke) { testResizeHit = hit; return; }
        }
        if (closed || !MouseButtons.HasFlag(MouseButtons.Left)) return;
        const int WM_NCLBUTTONDOWN = 0xA1;
        var cursor = Cursor.Position;
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, hit, (cursor.Y << 16) | (cursor.X & 0xffff));
    }

    static int ResizeHit(string direction) => direction switch {
        "w" => 10, "e" => 11, "n" => 12, "nw" => 13, "ne" => 14,
        "s" => 15, "sw" => 16, "se" => 17, _ => 0
    };

    string SizeFile => Path.Combine(profile, "window-size.txt");

    void SaveWindowSize()
    {
        if (compact || switchingMode || WindowState != FormWindowState.Normal) return;
        try {
            Directory.CreateDirectory(profile);
            File.WriteAllText(SizeFile, $"{Width} {Height} {DeviceDpi}");
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            if (smoke) throw;
        }
    }

    Size InitialWindowSize()
    {
        var area = Screen.FromHandle(Handle).WorkingArea;
        try {
            if (File.Exists(SizeFile) && File.ReadAllText(SizeFile).Split(' ') is [var w, var h, var d]
                && int.TryParse(w, out int width) && int.TryParse(h, out int height)
                && int.TryParse(d, out int dpi) && width > 0 && height > 0 && dpi > 0) {
                double scale = (double)DeviceDpi / dpi;
                return new Size((int)Math.Min(area.Width, Math.Round(width * scale)),
                    (int)Math.Min(area.Height, Math.Round(height * scale)));
            }
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            if (smoke) throw;
        }
        var standard = LogicalToDeviceUnits(DefaultWindowSize);
        return new Size(Math.Min(standard.Width, area.Width), Math.Min(standard.Height, area.Height-60));
    }

    void Maximize()
    {
        // Win32 positions maximized windows relative to the monitor origin.
        var monitor = Screen.FromHandle(Handle);
        var work = monitor.WorkingArea;
        work.Offset(-monitor.Bounds.Left, -monitor.Bounds.Top);
        MaximizedBounds = work;
        WindowState = FormWindowState.Maximized;
    }

    void UpdateWindowMode()
    {
        if (closed || switchingMode || WindowState == FormWindowState.Minimized || Width == 0 || Height == 0) return;
        var maximized = WindowState == FormWindowState.Maximized;
        // An HWND region would disable the system's antialiased corners.
        if (maximized || systemCorners) Region = null;
        else {
            // Arc bounds use the diameter. In compact mode each end spans the full height.
            int w = ClientSize.Width, h = ClientSize.Height;
            int d = compact ? h : 2 * LogicalToDeviceUnits(22);
            using var outline = new GraphicsPath();
            outline.AddArc(0, 0, d, d, 180, 90);
            outline.AddArc(w-d, 0, d, d, 270, 90);
            outline.AddArc(w-d, h-d, d, d, 0, 90);
            outline.AddArc(0, h-d, d, d, 90, 90);
            outline.CloseFigure();
            Region = new Region(outline);
        }
        var mode = compact ? "compact" : maximized ? "maximized" : "normal";
        if (!pageReady || mode == lastMode) return;
        web.CoreWebView2.PostWebMessageAsString("window " + mode);
        lastMode = mode;
    }

    void SetCompact(bool enabled)
    {
        if (compact == enabled) return;
        switchingMode = true;
        if (enabled) {
            restoreMaximized = WindowState == FormWindowState.Maximized;
            WindowState = FormWindowState.Normal;
            normalBounds = Bounds;
        }
        compact = enabled;
        ApplyWindowFrame();
        if (enabled) {
            var work = Screen.FromHandle(Handle).WorkingArea;
            MinimumSize = Size.Empty;
            var pill = LogicalToDeviceUnits(new Size(240, 56));
            Bounds = new Rectangle(new Point(work.Left + (work.Width - pill.Width)/2,
                work.Top + LogicalToDeviceUnits(12)), pill);
        } else {
            Bounds = normalBounds;
            MinimumSize = LogicalToDeviceUnits(MinimumWindowSize);
            if (restoreMaximized) Maximize();
        }
        TopMost = compact || pinned;
        switchingMode = false;
        UpdateWindowMode();
    }

    void PlayFinish() => PlayAtVolume();

    void Fail(Exception ex)
    {
        if (closed) return;
        Environment.ExitCode = 1;
        if (smoke) File.WriteAllText(Path.Combine(folder,"smoke.log"),ex.ToString());
        else MessageBox.Show(this,ex.Message,"Ошибка таймера",MessageBoxButtons.OK,MessageBoxIcon.Error);
        Close();
    }
    async Task Init()
    {
        try {
            Size = InitialWindowSize();
            if (!smoke) CenterToScreen();
            engine.StartInfo = new(Path.Combine(folder,"timer.exe")) {
                WorkingDirectory=folder, RedirectStandardInput=true, RedirectStandardOutput=true,
                UseShellExecute=false, CreateNoWindow=true
            };
            if (linuxPath != null) {
                if (!linuxPath.StartsWith('/')) throw new ArgumentException("Expected an absolute Linux path");
                engine.StartInfo.FileName = Path.Combine(Environment.SystemDirectory,"wsl.exe");
                engine.StartInfo.ArgumentList.Add("--exec");
                engine.StartInfo.ArgumentList.Add(linuxPath);
            }
            started = engine.Start();
            var data = Path.Combine(profile, "WebView");
            await web.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null,data));
            var core = web.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            page = new Uri(Path.Combine(folder,"index.html")).AbsoluteUri;
            core.NavigationStarting += (_,e) => e.Cancel = e.Uri != page;
            core.NewWindowRequested += (_,e) => e.Handled = true;
            core.WebMessageReceived += async (_,e) => {
                if (e.Source != page) return;
                var message = e.TryGetWebMessageAsString();
                if (message == "drag") BeginInvoke(() => DragWindow(HTCAPTION));
                else if (message.StartsWith("resize ")) {
                    int hit = ResizeHit(message[7..]);
                    if (hit != 0) BeginInvoke(() => DragWindow(hit));
                }
                else if (message == "close") BeginInvoke(Close);
                else if (message == "tray") await AnimateToTray();
                else if (message == "tray instant") HideToTray();
                else if (message == "minimize") WindowState = FormWindowState.Minimized;
                else if (message == "maximize" && !compact) {
                    if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
                    else Maximize();
                }
                else if (message == "compact") SetCompact(true);
                else if (message == "expand") SetCompact(false);
                else if (message == "pin") { pinned = !pinned; TopMost = compact || pinned; }
                else if (message == "beep") PlayFinish();
                else if (message.StartsWith("audio ")) HandleAudio(message);
                else if (message.StartsWith("volume ") && int.TryParse(message[7..],out int volume))
                    soundVolume = Math.Clamp(volume,0,100);
                else if (message is "sound on" or "sound off") soundEnabled = message == "sound on";
                else if (message.StartsWith("opacity ") && int.TryParse(message[8..],out int amount))
                    SetWindowOpacity(1 - Math.Clamp(amount,0,60)/100d);
                else if (message is "start" or "reset" or "pause" or "tick") await Request(message);
                else if (message.StartsWith("set ") && int.TryParse(message[4..],out int n) && n is >=1 and <=99)
                    await Request("set",n);
            };
            core.NavigationCompleted += async (_,e) => {
                if (!e.IsSuccess) return;
                if (!File.Exists(SizeFile) && !pageReady) {
                    var ratio = await web.ExecuteScriptAsync("window.devicePixelRatio");
                    if (!closed && double.TryParse(ratio,System.Globalization.CultureInfo.InvariantCulture,out double scale)) {
                        var area = Screen.FromHandle(Handle).WorkingArea;
                        Size = new Size(Math.Min(area.Width,(int)Math.Round(DefaultWindowSize.Width * scale)),
                            Math.Min(area.Height-60,(int)Math.Round(DefaultWindowSize.Height * scale)));
                        if(!smoke) CenterToScreen();
                    }
                }
                if (closed) return;
                pageReady = true;
                lastMode = null;
                UpdateWindowMode();
            };
            if (smoke) core.NavigationCompleted += async (_,e) => {
                try {
                    if(!e.IsSuccess) throw new Exception(e.WebErrorStatus.ToString());
                    await Check("void 0","document.fonts.status==='loaded' && clock.ariaLabel==='25:00'");
                    await CaptureWindow("timer");
                    await CheckResizeHandles();
                    CheckCorners();
                    var fullSize = Size;
                    await CheckFractionalScale();
                    Size = LogicalToDeviceUnits(new Size(350,510));
                    OnResizeEnd(EventArgs.Empty);
                    if (InitialWindowSize() != Size || Size != ClientSize)
                        throw new Exception($"Borderless resize or persistence failed: {Size}, {ClientSize}, {InitialWindowSize()}");
                    await Check("theme.click()", "!app.classList.contains('night')");
                    await CaptureWindow("short");
                    await Check("void 0","document.documentElement.scrollHeight<=innerHeight+1 && select('#quit').getBoundingClientRect().right<=innerWidth");
                    Size = fullSize;
                    await Check("theme.click()", "app.classList.contains('night')");
                    await Check("duration(2)","timer.minutes===2");
                    await Check("toggle.click()","timer.state==='work'");
                    await CaptureWindow("work");
                    await CheckTray();
                    SetWindowOpacity(.01);
                    CenterToScreen();
                    var original = Bounds;
                    await Check("select('#compact').click()", "app.dataset.window==='compact' && timer.state==='work'");
                    CheckResizeDisabled();
                    if (!TopMost || Size != LogicalToDeviceUnits(new Size(240,56))) throw new Exception("Compact size or pin failed");
                    await Check("void 0","document.activeElement===select('#pillToggle') && select('#pillClose').getBoundingClientRect().right<=innerWidth");
                    await web.ExecuteScriptAsync("document.activeElement.blur()");
                    await CaptureWindow("compact");
                    await Check("select('#pillToggle').click()", "timer.state==='paused'");
                    await Check("select('#pillToggle').click()", "timer.state==='work'");
                    await Check("select('#expand').click()", "app.dataset.window==='normal'");
                    if (TopMost || Bounds != original) throw new Exception("Compact restore failed");
                    CheckCorners();
                    await Check("pin.click();select('#maximize').click()", "app.dataset.window==='maximized'");
                    if (Bounds != Screen.FromHandle(Handle).WorkingArea) throw new Exception("Maximize failed");
                    CheckResizeDisabled();
                    await CaptureWindow("maximized");
                    await Check("select('#compact').click()", "app.dataset.window==='compact'");
                    CheckCorners();
                    await Check("select('#expand').click()", "app.dataset.window==='maximized'");
                    if (!TopMost || Bounds != Screen.FromHandle(Handle).WorkingArea) throw new Exception("Pinned maximized restore failed");
                    await Check("select('#maximize').click()", "app.dataset.window==='normal'");
                    if (Bounds != original) throw new Exception("Maximize restore failed");
                    CheckCorners();
                    Location = new Point(-5000,-5000);
                    SetWindowOpacity(1);
                    await Check("toggle.click()","timer.state==='paused'");
                    await Check("menu.click();glassMode.value=45;glassMode.dispatchEvent(new Event('input'))","app.classList.contains('glass') && !settings.hidden && glassMode.value==='45'");
                    if (!TopMost) throw new Exception("Pin failed");
                    CheckCorners();
                    await CaptureWindow("settings");
                    await CheckPalette();
                    await Check("select('#animate').click()", "!studio.hidden");
                    await CaptureWindow("studio");
                    await CheckDesign();
                    await Check("select('#audioTab').click();select('#volume').value=35;select('#volume').oninput();select('#testSound').click()",
                        "!select('#soundPanel').hidden && select('#volumeValue').textContent==='35%'");
                    if (soundVolume != 35 || testChimes != 1) throw new Exception("Volume preview failed");
                    testChimes = 0;
                    await Check("select('[data-track=fire]').click();select('#options').click()", "studio.hidden && track==='fire'");
                    await Check("glassMode.value=0;glassMode.dispatchEvent(new Event('input'))","!app.classList.contains('glass')");
                    await Check("glassMode.value=100;glassMode.dispatchEvent(new Event('input'))","app.classList.contains('glass') && getComputedStyle(app).getPropertyValue('--blur') === '20px'");
                    await Check("opacity.value=20;opacity.oninput()", "opacity.value==='20'");
                    if (Math.Abs(Opacity-.8)>.01) throw new Exception("Window opacity failed");
                    CheckCorners();
                    await Check("openSettings(false);select('#reset').click()","timer.state==='idle' && timer.remaining===120");
                    await Check("toggle.click()", "timer.state==='work'");
                    HideToTray();
                    if (ambience == null || playingSound != "fire") throw new Exception("Missing background sound in tray");
                    await Request("tick", (int)clock.ElapsedMilliseconds + 120001);
                    if (ambience != null) throw new Exception("Sound continued after finish");
                    trayMenu.Items[0].PerformClick();
                    if (!Visible || trayIcon.Visible || !TopMost) throw new Exception("Tray menu restore failed");
                    await Check("void 0", "timer.state==='finish' && clock.ariaLabel==='00:00'");
                    await Request("tick");
                    if (testChimes != 1) throw new Exception("Finish chime missing or duplicated");
                    await Check("chime.click();toggle.click()", "timer.state==='work'");
                    await Request("tick", (int)clock.ElapsedMilliseconds + 120001);
                    if (testChimes != 1) throw new Exception("Mute failed");
                    File.WriteAllText(Path.Combine(folder,"smoke.log"),"PASS "+Text);
                    HideToTray();
                    trayMenu.Items[1].PerformClick();
                } catch(Exception ex) { Fail(ex); }
            };
            core.Navigate(page);
        } catch(Exception ex) { Fail(ex); }
    }

    [DllImport("user32.dll")]
    static extern int GetWindowRgn(nint hwnd, nint region);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("gdi32.dll")]
    static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(nint handle);

    async Task CheckResizeHandles()
    {
        int expected = 10; // HTLEFT through HTBOTTOMRIGHT
        foreach (var direction in new[] { "w", "e", "n", "nw", "ne", "s", "sw", "se" }) {
            testResizeHit = 0;
            await Check($$"""
                (() => {
                    const grip = select('.resizeGrip.{{direction}}');
                    const r = grip.getBoundingClientRect();
                    document.elementFromPoint(r.x+r.width/2, r.y+r.height/2)
                        ?.dispatchEvent(new MouseEvent('mousedown', {button:0}));
                })()
                """, "true");
            if (testResizeHit != expected++) throw new Exception($"Resize handle failed: {direction}");
        }
    }

    void CheckResizeDisabled()
    {
        testResizeHit = 0;
        DragWindow(17);
        OnResizeEnd(EventArgs.Empty);
        if (testResizeHit != 0 || InitialWindowSize() != LogicalToDeviceUnits(new Size(350,510)))
            throw new Exception($"Resize wasn't disabled in {lastMode}");
    }

    void CheckFrame()
    {
        const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
        int style = GetWindowLong(Handle, GWL_STYLE);
        int exStyle = GetWindowLong(Handle, GWL_EXSTYLE);
        if ((style & (WS_THICKFRAME | WS_CAPTION)) != WS_THICKFRAME ||
            ((exStyle & WS_EX_LAYERED) != 0) != (Opacity < 1) || Size != ClientSize)
            throw new Exception($"Unexpected {lastMode} frame: {style:X}, {exStyle:X}, {Size}, {ClientSize}");
        if (!systemCorners) return;
        if (DwmGetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE,
            out int preference, sizeof(int)) != 0 || preference != DWMWCP_ROUND)
            throw new Exception($"Incorrect {lastMode} corner preference");
        if (DwmGetWindowAttribute(Handle, DWMWA_BORDER_COLOR, out int border, sizeof(int)) == 0 &&
            border != DWMWA_COLOR_NONE)
            throw new Exception($"Unexpected {lastMode} border color: {border:X}");
    }

    void CheckCorners()
    {
        CheckFrame();
        if (!systemCorners) { CheckWindowRegion(compact ? Height/2 : LogicalToDeviceUnits(22)); return; }
        if (Region != null) throw new Exception("System corners blocked by a window region");
    }

    void CheckWindowRegion(int radius)
    {
        // Inspect the clip actually installed on the HWND, independently of the WebView.
        var handle = CreateRectRgn(0, 0, 0, 0);
        try {
            if (GetWindowRgn(Handle, handle) == 0) throw new Exception("Missing window region");
            using var clip = Region.FromHrgn(handle);
            // A quarter circle crosses the diagonal about 29% of the radius in.
            foreach (var (inset, inside) in new[] { (radius/5, false), (2*radius/5, true) }) {
                foreach (int x in new[] { inset, Width-1-inset })
                foreach (int y in new[] { inset, Height-1-inset })
                    if (clip.IsVisible(x,y) != inside)
                        throw new Exception($"Incorrect {lastMode} corner at ({x},{y}), radius {radius}");
            }
        } finally { DeleteObject(handle); }
    }

    async Task CaptureWindow(string name)
    {
        await Task.Delay(300);
        if (compact) CheckCorners();
        using var output = File.Create(Path.Combine(folder,"..", name+".png"));
        await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
    }

    async Task Check(string action,string condition)
    {
        await web.ExecuteScriptAsync(action);
        for (int i=0;i<50;i++) {
            await Task.Delay(60);
            if(await web.ExecuteScriptAsync(condition)=="true") return;
        }
        throw new Exception("Failed: "+condition);
    }

    async Task Request(string command,int? value=null)
    {
        await gate.WaitAsync();
        try {
            if (closed) return;
            engine.StandardInput.WriteLine(command+" "+(value ?? clock.ElapsedMilliseconds));
            var line = await engine.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(4));
            if (closed) return;
            var parts = line?.Split(' ',StringSplitOptions.RemoveEmptyEntries);
            if (parts?.Length != 3 || !int.TryParse(parts[1],out _) || !int.TryParse(parts[2],out _))
                throw new IOException("Некорректный ответ таймера: "+line);
            pulse.Enabled = parts[0] is "work" or "1";
            SyncAmbience(pulse.Enabled);
            bool done = parts[0] is "finish" or "3";
            if (done && !finished && soundEnabled) PlayFinish();
            finished = done;
            web.CoreWebView2.PostWebMessageAsString(line!);
        } catch(Exception ex) { Fail(ex); }
        finally { gate.Release(); }
    }
}

#if NIGHTFOX_WEBVIEW
// NightFox desktop host. Adapted from the authorized VIP-Manager native host
// architecture (local WebView2, origin validation, no external navigation).
// Unlike VIP-Manager's Go process and pipe bridge, this uses the existing
// NightFox controller directly in the same process, with a closed action list.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace NightFox
{
    // The first visible surface is native, so it needs neither WebView2 nor
    // a network connection. Draw the existing embedded logo, never a new mark.
    internal sealed class StartupSurface : Control
    {
        readonly System.Windows.Forms.Timer animation = new System.Windows.Forms.Timer();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Image logo;
        readonly LogoMotion animatedLogo;
        readonly Label title, description;
        readonly Button retry, recovery;
        readonly bool motion;
        bool failure, released;

        public StartupSurface(Action retryAction, Action recoveryAction)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Dock = DockStyle.Fill;
            BackColor = Color.FromArgb(16, 17, 30);
            AccessibleName = "NightFox startup";
            logo = LoadStartupLogo();
            motion = MotionPreference.Enabled;
            if (motion && logo != null)
            {
                try { animatedLogo = new LogoMotion(logo); }
                catch (Exception) { animatedLogo = null; } // Safe static fallback.
            }
            title = Theme.Label("NightFox", Scaling.Font("Segoe UI Semibold", 27f), Theme.Text);
            description = Theme.Label("Launcher wird initialisiert ...", Theme.Body, Theme.Dim);
            title.AutoSize = description.AutoSize = false;
            title.TextAlign = description.TextAlign = ContentAlignment.MiddleCenter;
            description.AccessibleName = "Startup status";
            retry = LayoutUnits.Button("Erneut versuchen", true, 42);
            recovery = LayoutUnits.Button("Wiederherstellungsmodus", false, 42);
            retry.Visible = recovery.Visible = false;
            retry.Click += delegate { retryAction(); };
            recovery.Click += delegate { recoveryAction(); };
            Controls.AddRange(new Control[] { title, description, retry, recovery });
            animation.Interval = 33;
            animation.Tick += delegate { Invalidate(); };
            VisibleChanged += delegate { Animate(); };
        }

        static Image LoadStartupLogo()
        {
            // Higher-resolution derivative of the same original artwork;
            // the standard app icon remains unchanged.
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("NightFox.StartupIcon"))
                    if (stream != null)
                        using (Image image = Image.FromStream(stream)) return new Bitmap(image);
            }
            catch (Exception) { }
            using (PictureBox mark = Theme.Mark(160))
                return mark.Image != null ? new Bitmap(mark.Image) : null;
        }

        public void SetStage(string text)
        {
            if (failure) clock.Restart();
            failure = false; title.Text = "NightFox";
            description.Text = text; retry.Visible = recovery.Visible = false;
            Arrange(); Animate(); Invalidate();
        }

        public void ShowFailure(string text)
        {
            failure = true; title.Text = "NightFox konnte nicht starten";
            description.Text = text;
            retry.Visible = recovery.Visible = true;
            Arrange(); Animate(); Invalidate(); retry.Focus();
        }

        void Animate()
        {
            if (released) return;
            if (Visible && motion && animatedLogo != null && !failure) animation.Start(); else animation.Stop();
        }

        int LogoSize { get { return Math.Max(32, Math.Min(LayoutUnits.Px(150), Math.Min(ClientSize.Width / 4, ClientSize.Height / 4))); } }
        int CenterY { get { return Math.Max(LogoSize / 2 + LayoutUnits.Px(8), ClientSize.Height / 3); } }

        void Arrange()
        {
            if (title == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            int pad = LayoutUnits.Px(20), available = Math.Max(1, w - 2 * pad);
            int y = CenterY + LogoSize / 2 + LayoutUnits.Px(18);
            int titleH = LayoutUnits.Px(failure ? 58 : 44);
            int descH = Math.Max(LayoutUnits.Px(42), Math.Min(LayoutUnits.Px(failure ? 104 : 50), h - y - titleH - LayoutUnits.Px(failure ? 68 : 16)));
            title.SetBounds(pad, y, available, titleH);
            description.SetBounds(pad, title.Bottom + LayoutUnits.Px(4), available, descH);
            int gap = LayoutUnits.Px(10), width = Math.Max(1, Math.Min(LayoutUnits.Px(225), (available - gap) / 2));
            int x = (w - width * 2 - gap) / 2, by = Math.Min(description.Bottom + gap, h - LayoutUnits.Px(48));
            retry.SetBounds(x, by, width, LayoutUnits.Px(40));
            recovery.SetBounds(x + width + gap, by, width, LayoutUnits.Px(40));
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            float cx = ClientSize.Width / 2f, cy = CenterY;
            if (logo == null) return;
            Image image = animatedLogo != null && motion && !failure
                ? animatedLogo.Frame(clock.Elapsed.TotalSeconds, true) : logo;
            float scale = Math.Min((float)LogoSize / image.Width, (float)LogoSize / image.Height);
            float w = image.Width * scale, h = image.Height * scale;
            // Keep the entire mark fixed and upright. Only its local pixels
            // change; there is no rotation, scale pulse or orbiting ring.
            g.DrawImage(image, new RectangleF(cx - w / 2, cy - h / 2, w, h));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !released)
            {
                released = true; animation.Stop(); animation.Dispose();
                if (animatedLogo != null) animatedLogo.Dispose();
                if (logo != null) logo.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class WebSurface : IDisposable
    {
        const string Origin = "https://nightfox.local";
        const string Home = Origin + "/";
        readonly WebView2 view = new WebView2();
        readonly Action<string> request;
        readonly Action<string> failed;
        bool disposed;
        bool ready;
        static readonly Dictionary<string, string[]> Resources = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "/", new string[] { "NightFox.Web.index.html", "text/html; charset=utf-8" } },
            { "/nebula.css", new string[] { "NightFox.Web.nebula.css", "text/css; charset=utf-8" } },
            { "/nightfox.css", new string[] { "NightFox.Web.nightfox.css", "text/css; charset=utf-8" } },
            { "/icons.js", new string[] { "NightFox.Web.icons.js", "application/javascript; charset=utf-8" } },
            { "/render-state.js", new string[] { "NightFox.Web.render-state.js", "application/javascript; charset=utf-8" } },
            { "/app.js", new string[] { "NightFox.Web.app.js", "application/javascript; charset=utf-8" } },
            { "/icon.png", new string[] { "NightFox.Icon", "image/png" } },
            { "/logo.png", new string[] { "NightFox.Logo", "image/png" } },
            { "/favicon.ico", new string[] { "NightFox.Favicon", "image/x-icon" } }
        };

        public Control Control { get { return view; } }
        public bool Ready { get { return ready && !disposed; } }

        public WebSurface(Action<string> request, Action<string> failed)
        {
            this.request = request; this.failed = failed;
            view.Dock = DockStyle.Fill;
            view.DefaultBackgroundColor = Color.FromArgb(16, 17, 30);
            view.AllowExternalDrop = false;
        }

        static bool LocalPage(string url)
        {
            Uri u;
            return Uri.TryCreate(url, UriKind.Absolute, out u) && u.AbsoluteUri == Home;
        }

        public async Task Initialize()
        {
            var options = new CoreWebView2EnvironmentOptions { ReleaseChannels = CoreWebView2ReleaseChannels.Stable };
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Store.Dir, "webview2-profile"), options);
            if (disposed) return;
            await view.EnsureCoreWebView2Async(env);
            if (disposed) return;
            var core = view.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsWebMessageEnabled = true;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += HandleRequest;
            core.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs e) { e.Cancel = !LocalPage(e.Uri); };
            core.FrameNavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs e) { e.Cancel = true; };
            core.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; };
            core.PermissionRequested += delegate(object sender, CoreWebView2PermissionRequestedEventArgs e) { e.State = CoreWebView2PermissionState.Deny; };
            core.DownloadStarting += delegate(object sender, CoreWebView2DownloadStartingEventArgs e) { e.Cancel = true; };
            core.ProcessFailed += delegate { if (!disposed) failed("WebView2 process failed. Native recovery mode is available."); };
            core.NavigationCompleted += delegate(object sender, CoreWebView2NavigationCompletedEventArgs e) {
                if (!e.IsSuccess && !disposed) failed("NightFox desktop UI could not be loaded: " + e.WebErrorStatus);
            };
            core.WebMessageReceived += delegate(object sender, CoreWebView2WebMessageReceivedEventArgs e)
            {
                if (disposed || !LocalPage(e.Source)) return;
                string message;
                try { message = e.TryGetWebMessageAsString(); }
                catch (Exception) { return; }
                if (message == null || message.Length > 65536) return;
                ready = true;
                request(message);
            };
            core.Navigate(Home);
        }

        void HandleRequest(object sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            var env = view.CoreWebView2.Environment;
            Uri uri;
            string[] resource;
            if (e.Request.Method != "GET" || !Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out uri) ||
                uri.GetLeftPart(UriPartial.Authority) != Origin || uri.Query.Length != 0 ||
                !Resources.TryGetValue(uri.AbsolutePath, out resource))
            {
                e.Response = env.CreateWebResourceResponse(null, 403, "Forbidden", "Cache-Control: no-store\r\n");
                return;
            }
            Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource[0]);
            if (stream == null)
            {
                e.Response = env.CreateWebResourceResponse(null, 404, "Not Found", "Cache-Control: no-store\r\n");
                return;
            }
            // WebView2 reads the supplied stream after this event; keep it open.
            string headers = "Content-Type: " + resource[1] + "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n" +
                "Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self'; connect-src 'none'; frame-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'\r\n";
            e.Response = env.CreateWebResourceResponse(stream, 200, "OK", headers);
        }

        public void Send(string message)
        {
            if (!Ready) return;
            view.CoreWebView2.PostWebMessageAsString(message);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            view.Dispose();
        }
    }

    partial class MainForm
    {
        WebSurface modern;
        StartupSurface startup;
        bool modernPainted;
        bool modernHandling;
        readonly System.Windows.Forms.Timer diagnosticRefresh = new System.Windows.Forms.Timer();
        string verifiedCacheStamp = "";
        string diagnosticStage = "";
        bool diagnosticBusy;
        volatile bool diagnosticCancelled;
        string installState = "Noch nicht geprüft";
        string testState = "Noch nicht geprüft";
        string testKey = "";
        MfgProbeReport lastProbe;
        bool cleanerBusy;
        string cleanerStage = "", cleanerError = "";
        StorageCleaner.Scan cleanerScan;
        StorageCleaner.Result cleanerResult;
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 512 * 1024, RecursionLimit = 12 };

        void PrepareStartupSurface()
        {
            PreferredWindow(1270, 800, 700, 500);
            shell.Visible = false;
            startup = new StartupSurface(OpenModern, OpenNativeRecovery);
            diagnosticRefresh.Interval = 900;
            diagnosticRefresh.Tick += delegate { if (diagnosticBusy) PublishModern(); else diagnosticRefresh.Stop(); };
            FormClosed += delegate { diagnosticRefresh.Stop(); diagnosticRefresh.Dispose(); };
            Controls.Add(startup);
            startup.BringToFront();
        }

        void OpenNativeRecovery()
        {
            if (cleanerBusy) { MessageBox.Show(this, "Speicherbereinigung zuerst abschließen.", "NightFox"); return; }
            if (startup != null) startup.Visible = false;
            shell.Visible = true;
            shell.BringToFront();
            status.Text = "Native recovery mode. Restart NightFox to retry the modern desktop.";
        }

        async void OpenModern()
        {
            if (IsDisposed || modern != null) return;
            if (startup == null) PrepareStartupSurface();
            startup.Visible = true;
            startup.BringToFront();
            startup.SetStage("WebView2 wird gestartet ...");
            startup.Update();
            shell.Visible = false;
            modernPainted = false;
            WebSurface surface = null;
            try
            {
                surface = new WebSurface(
                    delegate(string message) { if (modern == surface) ModernCommand(message); },
                    delegate(string error) { if (modern == surface) ModernFailed(error); });
                modern = surface;
                Controls.Add(surface.Control);
                // Keep the browser visible behind the overlay: its renderer must
                // run even though the user cannot see the not-yet-ready document.
                surface.Control.Visible = true;
                startup.BringToFront();
                Task initialization = surface.Initialize();
                if (await Task.WhenAny(initialization, Task.Delay(20000)) != initialization)
                {
                    // Observe a later fault even when initialization times out.
                    initialization.ContinueWith(delegate(Task t) { var ignored = t.Exception; },
                        TaskContinuationOptions.OnlyOnFaulted);
                    throw new TimeoutException("WebView2 startup timed out.");
                }
                await initialization;
                if (modern != surface || IsDisposed) return;
                startup.SetStage("Oberfläche wird geladen ...");
                for (int attempt = 0; attempt < 120 && modern == surface && !modernPainted; attempt++)
                    await Task.Delay(100);
                if (modern != surface || IsDisposed) return;
                if (!modernPainted) throw new TimeoutException("NightFox UI did not finish its first render.");
                startup.Visible = false;
                surface.Control.BringToFront();
                surface.Control.Focus();
                bool verified = await Task.Run(delegate { return MfgProxy.Installed(); });
                if (modern != surface || IsDisposed) return;
                if (!diagnosticBusy && installState == "Noch nicht geprüft") RememberVerifiedCache(verified);
                PublishModern();
            }
            catch (Exception ex)
            {
                if (!IsDisposed && modern == surface) ModernFailed("WebView2: " + ex.Message);
            }
        }

        void ModernFailed(string error)
        {
            if (IsDisposed || modern == null && startup != null && !startup.Visible) return;
            try
            {
                Directory.CreateDirectory(Store.LogDir);
                File.AppendAllText(Path.Combine(Store.LogDir, "launcher-ui.log"), DateTime.Now.ToString("o") + " " + error + "\r\n");
            }
            catch (Exception) { }
            if (diagnosticBusy) diagnosticCancelled = true;
            WebSurface old = modern;
            modern = null; modernPainted = false;
            if (startup == null) PrepareStartupSurface();
            shell.Visible = false;
            startup.Visible = true;
            startup.BringToFront();
            startup.ShowFailure("Die Desktop-Oberfläche konnte nicht geladen werden. Prüfe Microsoft Edge WebView2 Evergreen. " +
                "Details: launcher-ui.log. Du kannst erneut versuchen oder den Wiederherstellungsmodus öffnen.");
            if (old != null)
            {
                // Dispose after the originating WebView2 event has returned.
                BeginInvoke(new Action(delegate { Controls.Remove(old.Control); old.Dispose(); }));
            }
            status.Text = error;
        }

        static string Tail(string path, int bytes)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
                using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long length = f.Length;
                    int count = (int)Math.Min(length, bytes);
                    f.Seek(length - count, SeekOrigin.Begin);
                    byte[] buffer = new byte[count];
                    int read = 0;
                    while (read < count)
                    {
                        int n = f.Read(buffer, read, count - read);
                        if (n == 0) break;
                        read += n;
                    }
                    string tail = Encoding.UTF8.GetString(buffer, 0, read);
                    // Do not display a partial first UTF-8 line after truncation.
                    int first = length > count ? tail.IndexOf('\n') : -1;
                    return first >= 0 ? tail.Substring(first + 1) : tail.TrimStart('\uFEFF');
                }
            }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
        }

        static string LatestLog()
        {
            try
            {
                if (!Directory.Exists(Store.LogDir)) return "";
                string[] files = Directory.GetFiles(Store.LogDir, "nightfox-*.log");
                Array.Sort(files, StringComparer.Ordinal);
                return files.Length == 0 ? "" : files[files.Length - 1];
            }
            catch (Exception) { return ""; }
        }

        static string CacheStamp()
        {
            try
            {
                FileInfo info = new FileInfo(MfgProxy.CachedDll);
                return info.Exists ? info.Length + ":" + info.LastWriteTimeUtc.Ticks : "";
            }
            catch (Exception) { return ""; }
        }

        void RememberVerifiedCache(bool verified)
        {
            verifiedCacheStamp = verified ? CacheStamp() : "";
            installState = verifiedCacheStamp.Length > 0 ? "Verifiziert" : "Nicht installiert / nicht verifiziert";
        }

        void CheckCachedState()
        {
            if (diagnosticBusy || verifiedCacheStamp.Length == 0) return;
            if (verifiedCacheStamp != CacheStamp())
            {
                verifiedCacheStamp = "";
                installState = "Geändert – erneut prüfen";
                testKey = "";
            }
        }

        void DiagnosticStage(string stage)
        {
            Ui(delegate { diagnosticStage = stage; status.Text = stage; PublishModern(); });
        }

        string TestIdentity(Dictionary<string, string> env)
        {
            var entries = new List<string>();
            foreach (KeyValuePair<string, string> item in env)
                if (item.Key != "VICTORY_MFG_WINMM_PROXY") entries.Add(item.Key + "=" + item.Value);
            entries.Sort(StringComparer.Ordinal);
            string sdk;
            if (env.TryGetValue("VICTORY_STREAMLINE_DIR", out sdk))
            {
                foreach (string file in new string[] { "sl.interposer.dll", "sl.common.dll", "sl.dlss.dll", "sl.dlss_g.dll", "sl.reflex.dll", "sl.pcl.dll" })
                {
                    try {
                        FileInfo info = new FileInfo(Path.Combine(sdk, file));
                        entries.Add(file + ":" + (info.Exists ? info.Length + ":" + info.LastWriteTimeUtc.Ticks : "missing"));
                    } catch (Exception) { entries.Add(file + ":unavailable"); }
                }
            }
            return Victory + "|" + File.GetLastWriteTimeUtc(Victory).Ticks + "|" + card.Name + "|" +
                store.Get("mfg_loader", "winmm") + "|game-unlock=" + Settings.GameFgUnlock(store, card) + "|" + Recommended.GpuScheduling() + "|" + CacheStamp() + "|" + string.Join("\n", entries.ToArray());
        }

        string ChoiceLabel(string key)
        {
            Opt o = Array.Find(Settings.Options(card), delegate(Opt item) { return item.Key == key; });
            if (o == null) return "";
            int i = Array.IndexOf(o.Values, store.Get(key, o.Otherwise));
            if (i < 0) i = Array.IndexOf(o.Values, o.Otherwise);
            return i < 0 ? "" : OptionsPanel.ChoiceName(o, i);
        }

        void PublishModern()
        {
            if (modernHandling || modern == null || !modern.Ready || IsDisposed || status == null) return;
            try
            {
                CheckCachedState();
                Dictionary<string, string> env = Settings.Environment_(store, card, false);
                var options = new List<object>();
                foreach (Opt o in Settings.Options(card))
                {
                    string[] names = new string[o.Names.Length];
                    for (int i = 0; i < names.Length; i++) names[i] = OptionsPanel.ChoiceName(o, i);
                    string choice = store.Get(o.Key, o.Otherwise);
                    if (Array.IndexOf(o.Values, choice) < 0) choice = o.Otherwise;
                    options.Add(new { key = o.Key, label = o.Label, selected = choice, values = o.Values,
                        names = names, section = OptionsPanel.SectionOf(o.Key), live = o.Live, hint = o.Hint, enabled = panel.CanChoose(o.Key) });
                }
                string gamePath = store.Get("game_exe", "");
                string missing = Settings.MissingMfgPlugin(env);
                string cache = Settings.CacheDir(store);
                string frames;
                env.TryGetValue("VICTORY_FRAMEGEN_FRAMES", out frames);
                bool mfg = Settings.NeedsMfg(env);
                bool enabled = card.LegacyRtx && store.Get("mfg_unlocker", "0") == "1";
                string fgProblem = Settings.FrameGenerationProblem(store, card, env);
                int hags = Recommended.GpuScheduling();
                bool currentTest = testKey.Length != 0 && testKey == TestIdentity(env);
                string proof = diagnosticBusy && testState == "GPU-Test läuft" ? testState :
                    currentTest ? testState : "Nicht für dieses Profil geprüft";
                MfgProbeReport report = currentTest && !diagnosticBusy ? lastProbe : null;
                string latestGameLog = LatestLog();
                string gameExcerpt = Tail(latestGameLog, 65536);
                GameGraphicsReport gameplay = GameGraphicsReport.Parse(gameExcerpt);
                modern.Send(json.Serialize(new { type = "state", data = new {
                    version = Application.ProductVersion, engine = File.Exists(Victory), enginePath = Victory,
                    motionEnabled = MotionPreference.Enabled,
                    gpu = card.Name, vram = card.Gb, legacyRtx = card.LegacyRtx,
                    nativeDlssFg = card.NativeDlssFg, rtx = card.Rtx,
                    game = gamePath, gameReady = File.Exists(gamePath), streamline = Settings.StreamlineDir(store),
                    cache = cache.Length == 0 ? Settings.DefaultCacheDir : cache, hags = hags,
                    mfgEnabled = enabled, mfgRequest = mfg ? (frames ?? "2") + "x" : "Aus",
                    gameFgUnlock = Settings.GameFgUnlock(store, card), dlssRequested = Settings.On(env, "VICTORY_DLSS"),
                    fgRequested = Settings.On(env, "VICTORY_FRAMEGEN"), dlssMissing = Settings.MissingDlssPlugin(env),
                    mfgMissing = missing, framegenProblem = fgProblem, canTest = card.LegacyRtx && mfg && fgProblem == null && File.Exists(Victory) && hags != 0,
                    dlssOff = !Settings.On(env, "VICTORY_DLSS"), loader = store.Get("mfg_loader", "winmm") == "winmm" ? "WinMM" : "Direct",
                    resolution = ChoiceLabel("resolution"), dlss = ChoiceLabel("dlss"), framegen = ChoiceLabel("framegen"), profile = ChoiceLabel("profile"),
                    installState = installState, testState = proof, status = status.Text, options = options,
                    gameplay = new { file = Path.GetFileName(latestGameLog), dlssEvaluations = gameplay.DlssEvaluations,
                        presents = gameplay.FgPresents, shown = gameplay.FgShown, multiplier = gameplay.RequestedOutput,
                        status = gameplay.Status, moreFrames = gameplay.MoreFramesObserved },
                    probe = report == null ? null : new { requested = report.Requested, accepted = report.Accepted,
                        matched = report.Matched, status = "0x" + report.Status.ToString("x", System.Globalization.CultureInfo.InvariantCulture) },
                    extra = store.Get("extra", ""), busy = cleanerBusy || diagnosticBusy || game != null || loading != null,
                    cleaner = new { busy = cleanerBusy, stage = cleanerStage, error = cleanerError, scan = cleanerScan, result = cleanerResult },
                    diagnosticBusy = diagnosticBusy, diagnosticStage = diagnosticStage,
                    settingsError = store.LastSaveError, logDir = Store.LogDir,
                    uiLog = Tail(Path.Combine(Store.LogDir, "launcher-ui.log"), 12000),
                    installLog = Tail(Path.Combine(Store.LogDir, "get-mfg.log"), 16000),
                    testLog = Tail(Path.Combine(Store.LogDir, "mfg-test.log"), 22000), gameLog = Tail(latestGameLog, 18000)
                } }));
            }
            catch (Exception ex)
            {
                try { modern.Send(json.Serialize(new { type = "error", message = "Status unavailable: " + ex.Message })); }
                catch (Exception) { }
            }
        }

        void ModernCommand(string message)
        {
            if (modern == null || modernHandling || IsDisposed) return;
            modernHandling = true;
            try
            {
                var value = json.Deserialize<Dictionary<string, string>>(message);
                string action, key, selected;
                if (value == null || !value.TryGetValue("action", out action) ||
                    !value.TryGetValue("key", out key) || !value.TryGetValue("value", out selected) ||
                    value.Count != 3 || action == null || key == null || selected == null)
                    throw new ArgumentException("Invalid launcher request");
                if (action == "ready" || action == "refresh") return;
                if (action == "ui-painted") { modernPainted = true; return; }
                if (!modernPainted) throw new InvalidOperationException("Launcher is still initializing.");
                if (action == "cancel-test")
                {
                    if (diagnosticBusy) { diagnosticCancelled = true; diagnosticStage = "Abbruch läuft ..."; status.Text = diagnosticStage; }
                    return;
                }
                if (action == "logs" || action == "proxy-logs")
                {
                    string folder = action == "logs" ? Store.LogDir : MfgProxy.Root;
                    Directory.CreateDirectory(folder);
                    Process.Start("explorer.exe", "\"" + folder + "\"");
                    return;
                }
                if (action == "cleaner-audit")
                {
                    if (cleanerResult == null || string.IsNullOrEmpty(cleanerResult.auditPath) || !File.Exists(cleanerResult.auditPath))
                        throw new IOException("Kein lokaler Bereinigungsbericht vorhanden.");
                    Process.Start("explorer.exe", "/select,\"" + cleanerResult.auditPath + "\"");
                    return;
                }
                if (action == "copy-log")
                {
                    string file;
                    switch (key)
                    {
                        case "game": file = LatestLog(); break;
                        case "install": file = Path.Combine(Store.LogDir, "get-mfg.log"); break;
                        case "test": file = Path.Combine(Store.LogDir, "mfg-test.log"); break;
                        case "ui": file = Path.Combine(Store.LogDir, "launcher-ui.log"); break;
                        default: throw new ArgumentException("Unknown log type");
                    }
                    string excerpt = Tail(file, 22000);
                    if (excerpt.Length == 0) throw new InvalidOperationException("Dieses Protokoll ist leer.");
                    Clipboard.SetText(excerpt);
                    status.Text = "Protokollauszug in die Zwischenablage kopiert.";
                    return;
                }
                if (cleanerBusy || diagnosticBusy || game != null || loading != null)
                    throw new InvalidOperationException("Beende zuerst den laufenden Vorgang.");
                if (action == "cleaner-scan" || action == "cleaner-delete")
                {
                    BeginCleaner(action == "cleaner-delete", key, selected);
                    return;
                }
                // A configuration or session change makes an earlier scan stale.
                cleanerScan = null;
                switch (action)
                {
                    case "play": Play(); break;
                    case "game": PickGame(); break;
                    case "streamline": PickStreamline(); break;
                    case "cache": PickCache(); break;
                    case "recommend":
                        if (Recommended.Ask(this, store, card, false)) { panel.Fill(); status.Text = "Empfohlene Einstellungen gespeichert."; }
                        break;
                    case "option":
                        if (!panel.ApplyChoice(key, selected)) status.Text = "Einstellung nicht geändert.";
                        else status.Text = "Einstellung gespeichert.";
                        break;
                    case "save-extra":
                        if (selected.Length > 32768 || selected.IndexOf('\0') >= 0) throw new ArgumentException("Invalid engine options");
                        extraBox.Text = selected.Replace("\r", "").Replace("\n", "\r\n");
                        store.Set("extra", selected.Replace("\r", "")); store.Save(); panel.Fill();
                        status.Text = "Engine-Optionen gespeichert. Adapteränderungen benötigen einen Launcher-Neustart.";
                        break;
                    case "controls": using (ControlsForm f = new ControlsForm(false)) f.ShowDialog(this); break;
                    case "shortcut": status.Text = MakeShortcut() ? "Desktop-Verknüpfung erstellt." : "Verknüpfung konnte nicht erstellt werden."; break;
                    case "configure-mfg":
                        if (!card.LegacyRtx) throw new InvalidOperationException("Nur für erkannte GeForce RTX 20/30.");
                        if (MessageBox.Show(this, "NightFox MFG-Profil aktivieren?\n\nDLSS Balanced, Vollbild, WinMM, automatische Spiel-FG-Freigabe. Unter 10 GB VRAM wird 1080p (Series S) gewählt. Der bestehende DLSS-Multiplikator bleibt erhalten, andernfalls wird 2x gewählt.\n\nDie optionale Mod wird beim Start verifiziert. Die Spiel-FG-Freigabe kann dem Spiel eine RTX-4090-Kennung zeigen. Die echte GPU bleibt unverändert. Experimentell, nicht von NVIDIA unterstützt.", "NightFox - MFG", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                        {
                            Settings.ConfigureMfgProfile(store, card, true);
                            store.Save(); panel.Fill();
                            status.Text = "MFG-Profil gespeichert. Streamline und HAGS prüfen, dann GPU-Test oder Spielen.";
                        }
                        break;
                    case "install-mfg": BeginMfgDiagnostic(false); break;
                    case "test-mfg": BeginMfgDiagnostic(true); break;
                    default: throw new ArgumentException("Unknown launcher action");
                }
                if (store.LastSaveError != null) status.Text = "Einstellungen konnten nicht gespeichert werden: " + store.LastSaveError;
            }
            catch (Exception ex)
            {
                if (modern != null) modern.Send(json.Serialize(new { type = "error", message = ex.Message }));
            }
            finally { modernHandling = false; PublishModern(); }
        }

        StorageCleaner MakeCleaner()
        {
            Dictionary<string, string> env = Settings.Environment_(store, card, false);
            var protect = new List<string> { here, Settings.DefaultCacheDir, Settings.CaptureDir,
                Store.ExistingSavePath("data"), Store.ExistingSavePath("data-profile1"), Store.ExistingSavePath("data-profile2"),
                Store.ExistingSavePath("data-profile3"), Store.ExistingSavePath("data-profile4"),
                MfgProxy.Root, ControlSet.FilePath };
            string gamePath = store.Get("game_exe", "");
            if (gamePath.Length > 0) protect.Add(Path.GetDirectoryName(Path.GetFullPath(gamePath)));
            foreach (string key in new string[] { "cache_dir", "streamline_dir" })
            {
                string p = store.Get(key, "");
                if (!string.IsNullOrWhiteSpace(p)) protect.Add(Path.GetFullPath(Path.IsPathRooted(p) ? p : Path.Combine(here, p)));
            }
            foreach (string key in new string[] { "VICTORY_CACHE_DIR", "VICTORY_DATA_DIR", "VICTORY_GAME_DIR",
                "VICTORY_STREAMLINE_DIR", "VICTORY_FIDELITYFX_DIR", "VICTORY_CONTROLS_FILE", "VICTORY_RECORD", "VICTORY_STREAMLINE_LOG" })
            {
                string p;
                if (env.TryGetValue(key, out p) && !string.IsNullOrWhiteSpace(p))
                    protect.Add(Path.GetFullPath(Path.IsPathRooted(p) ? p : Path.Combine(here, p)));
            }
            string cache = Settings.CacheDir(store), effective;
            if (env.TryGetValue("VICTORY_CACHE_DIR", out effective) && !string.IsNullOrWhiteSpace(effective)) cache = effective;
            if (cache.Length == 0) cache = Settings.DefaultCacheDir;
            return new StorageCleaner(Store.Dir, Path.GetDirectoryName(MfgProxy.CachedDll),
                Path.GetFullPath(Path.IsPathRooted(cache) ? cache : Path.Combine(here, cache)), protect, StorageCleaner.EngineRunning);
        }

        void BeginCleaner(bool deleting, string scanId, string selection)
        {
            if (cleanerBusy || diagnosticBusy || game != null || loading != null || StorageCleaner.EngineRunning())
                throw new InvalidOperationException("Beende Spiel, Vorbereitung und GPU-Diagnose vor der Speicherbereinigung.");
            StorageCleaner cleaner = MakeCleaner();
            StorageCleaner.Scan previous = cleanerScan;
            string[] ids = null;
            if (deleting)
            {
                if (previous == null || !previous.complete || previous.scanId != scanId ||
                    DateTime.UtcNow < previous.started || DateTime.UtcNow >= previous.expires)
                    throw new InvalidOperationException("Scan ist nicht mehr gültig. Bitte neu scannen.");
                if (selection.Length > 16000) throw new ArgumentException("Ungültige Dateiauswahl.");
                ids = json.Deserialize<string[]>(selection);
                if (ids == null || ids.Length == 0 || ids.Length > 200) throw new ArgumentException("Keine gültige Dateiauswahl.");
                var requested = new HashSet<string>(ids, StringComparer.Ordinal);
                long bytes = 0;
                foreach (StorageCleaner.Item item in previous.items)
                    if (requested.Remove(item.id)) bytes += item.bytes;
                if (requested.Count != 0 || new HashSet<string>(ids, StringComparer.Ordinal).Count != ids.Length)
                    throw new ArgumentException("Unbekannte oder doppelte Dateiauswahl.");
                if (MessageBox.Show(this, ids.Length + " ausgewählte Dateien endgültig löschen?\n\n" +
                    (bytes / 1048576.0).ToString("0.0") + " MiB logische Dateigröße. Tatsächlich freier Speicherplatz kann abweichen.\n\n" +
                    "NightFox prüft alle ausgewählten Dateien erneut. Unbekannte Dateien, SDKs, Spielstände und Caches werden nicht gelöscht.",
                    "NightFox - Speicherbereinigung", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            }
            cleanerScan = null;
            cleanerResult = null;
            cleanerError = "";
            cleanerBusy = true;
            cleanerStage = deleting ? "Auswahl erneut prüfen und bereinigen ..." : "Lokale Dateien und Laufwerke werden geprüft ...";
            status.Text = cleanerStage;
            Thread worker = new Thread(delegate()
            {
                StorageCleaner.Scan scan = null;
                StorageCleaner.Result result = null;
                string error = "";
                try
                {
                    if (deleting) result = cleaner.DeleteSelection(previous, scanId, ids, DateTime.UtcNow);
                    else scan = cleaner.ScanFiles(DateTime.UtcNow);
                }
                catch (Exception ex) { error = ex.Message; }
                Ui(delegate {
                    cleanerBusy = false; cleanerStage = ""; cleanerError = error;
                    cleanerScan = scan; cleanerResult = result;
                    status.Text = error.Length > 0 ? error : deleting
                        ? result.ok ? "Speicherbereinigung abgeschlossen." : "Bereinigung teilweise abgeschlossen; Ergebnis prüfen."
                        : "Speicherprüfung abgeschlossen: " + scan.items.Count + " auswählbare Dateien.";
                    PublishModern();
                });
            });
            worker.IsBackground = true;
            worker.Start();
        }

        void BeginMfgDiagnostic(bool probe)
        {
            if (!card.LegacyRtx || store.Get("mfg_unlocker", "0") != "1")
                throw new InvalidOperationException("Enable MFG Unlocker on a supported legacy RTX GPU first.");
            string engine = Victory;
            if (!File.Exists(engine)) throw new IOException("NightFox engine is missing.");
            if (File.Exists(Path.Combine(here, "winmm.dll")))
                throw new IOException("Manual winmm.dll is present beside the normal engine. Back it up while NightFox is closed.");
            Dictionary<string, string> env = Settings.Environment_(store, card);
            env.Remove("VICTORY_MFG_WINMM_PROXY");
            if (probe)
            {
                string problem = Settings.FrameGenerationProblem(store, card, env);
                if (problem != null) throw new InvalidOperationException(problem);
                if (!Settings.NeedsMfg(env))
                    throw new InvalidOperationException("Wähle einen DLSS-MFG-Multiplikator vor dem GPU-Test.");
            }
            if (probe && Recommended.GpuScheduling() == 0)
                throw new InvalidOperationException("Enable HAGS in Windows and restart before testing MFG.");
            bool needsD3d12 = probe && D3d12Check.Missing(here);
            if (needsD3d12 && MessageBox.Show(this, D3d12Check.Question, "NightFox", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            bool proxy = probe && MfgProxy.Use(store, env);
            string identity = TestIdentity(env);
            diagnosticBusy = true; diagnosticCancelled = false;
            diagnosticRefresh.Start();
            verifiedCacheStamp = "";
            installState = "Prüfung läuft";
            if (probe) { testKey = identity; testState = "GPU-Test läuft"; lastProbe = null; }
            diagnosticStage = probe ? "GPU-Test wird vorbereitet ..." : "MFG-Installation wird geprüft ...";
            status.Text = diagnosticStage;
            Thread worker = new Thread(delegate()
            {
                bool verified = false, passed = false;
                MfgProbeReport report = null;
                string outcome = "";
                try
                {
                    Directory.CreateDirectory(Store.LogDir);
                    string installLog = Path.Combine(Store.LogDir, "get-mfg.log");
                    File.WriteAllText(installLog, "# NightFox MFG " + DateTime.Now.ToString("o") + "\r\n");
                    Func<bool> stop = delegate { return diagnosticCancelled; };
                    if (needsD3d12)
                    {
                        DiagnosticStage("Direct3D 12 wird eingerichtet ...");
                        int d3d12 = RunTool("get-d3d12", env, Path.Combine(Store.LogDir, "get-d3d12.log"), delegate(string line) { }, engine, 240000, stop);
                        if (diagnosticCancelled) throw new OperationCanceledException();
                        if (d3d12 != 0 || D3d12Check.Missing(here)) throw new IOException("Direct3D 12 runtime installation failed.");
                    }
                    if (diagnosticCancelled) throw new OperationCanceledException();
                    DiagnosticStage("MFG Unlocker wird geladen und verifiziert ...");
                    int code = RunTool("get-mfg", env, installLog, delegate(string line) { }, engine, 360000, stop);
                    if (diagnosticCancelled) throw new OperationCanceledException();
                    verified = code == 0 && MfgProxy.Installed();
                    if (!verified) throw new IOException("MFG download or SHA-256 verification failed. See get-mfg.log.");
                    if (probe)
                    {
                        string executable = engine;
                        var probeEnv = new Dictionary<string, string>(env, StringComparer.OrdinalIgnoreCase);
                        if (proxy)
                        {
                            DiagnosticStage("Isolierter WinMM-Proxy wird vorbereitet ...");
                            executable = MfgProxy.Prepare(engine, here);
                            probeEnv["VICTORY_MFG_WINMM_PROXY"] = "1";
                            File.AppendAllText(installLog, "\r\nWinMM proxy runtime: " + Path.GetDirectoryName(executable) + "\r\n");
                        }
                        if (diagnosticCancelled) throw new OperationCanceledException();
                        MfgProxy.ConfigureLaunch(store, card, probeEnv, executable, proxy, installLog);
                        if (diagnosticCancelled) throw new OperationCanceledException();
                        string testLog = Path.Combine(Store.LogDir, "mfg-test.log");
                        string frames; env.TryGetValue("VICTORY_FRAMEGEN_FRAMES", out frames);
                        File.WriteAllText(testLog, "# Requested: " + (frames ?? "2") + "x; method: " + (proxy ? "WinMM" : "Direct") + "\r\n");
                        identity = TestIdentity(env);
                        DiagnosticStage("GPU-Test für " + (frames ?? "2") + "× läuft ...");
                        int tested = RunTool("upscaler-check --require-mfg --output 1920x1080", probeEnv, testLog, delegate(string line) { }, executable, 240000, stop);
                        if (diagnosticCancelled) throw new OperationCanceledException();
                        report = MfgProbeReport.Parse(Tail(testLog, 22000));
                        passed = tested == 0 && report != null && report.Evidence && identity == TestIdentity(env);
                        outcome = passed ? "GPU-Test bestanden: angeforderter Multiplikator in der Testszene bestätigt." :
                            "GPU-Test fehlgeschlagen oder Profil geändert: Multiplikator nicht bestätigt. Siehe mfg-test.log.";
                    }
                    else outcome = "MFG Unlocker installiert und SHA-256 verifiziert.";
                }
                catch (OperationCanceledException) { outcome = "MFG-Vorgang abgebrochen."; }
                catch (Exception ex) { outcome = "MFG: " + ex.Message; }
                Ui(delegate {
                    diagnosticBusy = false;
                    diagnosticRefresh.Stop();
                    diagnosticStage = "";
                    RememberVerifiedCache(verified);
                    if (probe)
                    {
                        testKey = identity; lastProbe = report;
                        testState = diagnosticCancelled ? "Abgebrochen" : passed ? "Bestanden" : "Nicht bestanden";
                    }
                    status.Text = outcome;
                    PublishModern();
                });
            });
            worker.IsBackground = true;
            worker.Start();
        }
    }
}
#endif

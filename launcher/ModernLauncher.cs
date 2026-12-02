#if NIGHTFOX_WEBVIEW
// NightFox desktop host. Adapted from the authorized VIP-Manager native host
// architecture (local WebView2, origin validation, no external navigation).
// Unlike VIP-Manager's Go process and pipe bridge, this uses the existing
// NightFox controller directly in the same process, with a closed action list.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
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
            view.DefaultBackgroundColor = Color.FromArgb(16, 16, 36);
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
        bool modernHandling;
        bool diagnosticBusy;
        volatile bool diagnosticCancelled;
        string installState = "Noch nicht geprüft";
        string testState = "Noch nicht geprüft";
        string testKey = "";
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 512 * 1024, RecursionLimit = 12 };

        async void OpenModern()
        {
            try
            {
                PreferredWindow(1270, 800, 700, 500);
                modern = new WebSurface(ModernCommand, ModernFailed);
                Controls.Add(modern.Control);
                modern.Control.BringToFront();
                modern.Control.Visible = false;
                await modern.Initialize();
                if (modern == null || IsDisposed) return;
                modern.Control.Visible = true;
                for (int attempt = 0; attempt < 80 && modern != null && !modern.Ready; attempt++)
                    await Task.Delay(100);
                if (modern == null || IsDisposed) return;
                if (!modern.Ready) { ModernFailed("Desktop UI did not complete its startup handshake."); return; }
                shell.Visible = false;
                // Hash only once initially, off the UI thread; recheck every
                // actual installation or test, not on every page change.
                bool verified = await Task.Run(delegate { return MfgProxy.Installed(); });
                if (!diagnosticBusy && installState == "Noch nicht geprüft") installState = verified ? "Verifiziert" : "Nicht installiert / nicht verifiziert";
                PublishModern();
            }
            catch (Exception ex) { ModernFailed("WebView2 could not start: " + ex.Message); }
        }

        void ModernFailed(string error)
        {
            if (IsDisposed) return;
            try
            {
                Directory.CreateDirectory(Store.LogDir);
                File.AppendAllText(Path.Combine(Store.LogDir, "launcher-ui.log"), DateTime.Now.ToString("o") + " " + error + "\r\n");
            }
            catch (Exception) { }
            if (diagnosticBusy) { diagnosticCancelled = true; EndProcess(tool); }
            WebSurface old = modern;
            modern = null;
            if (old != null)
            {
                // Do not dispose inside a WebView2 event callback.
                BeginInvoke(new Action(delegate { Controls.Remove(old.Control); old.Dispose(); }));
            }
            shell.Visible = true;
            status.Text = error + "\r\nNative recovery mode. Install Microsoft Edge WebView2 Evergreen and restart.";
        }

        static string Tail(string path, int bytes)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
                using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (f.Length > bytes) f.Seek(-bytes, SeekOrigin.End);
                    using (StreamReader reader = new StreamReader(f, Encoding.UTF8, true)) return reader.ReadToEnd();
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
                store.Get("mfg_loader", "winmm") + "|" + string.Join("\n", entries.ToArray());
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
                bool enabled = store.Get("mfg_unlocker", "0") == "1";
                string proof = testKey.Length != 0 && testKey == TestIdentity(env) ? testState : "Nicht für dieses Profil geprüft";
                modern.Send(json.Serialize(new { type = "state", data = new {
                    version = Application.ProductVersion, engine = File.Exists(Victory), enginePath = Victory,
                    gpu = card.Name, vram = card.Gb, legacyRtx = card.LegacyRtx,
                    nativeDlssFg = card.Nvidia && System.Text.RegularExpressions.Regex.IsMatch(card.Name, @"\bRTX\s*(40|50)\d\d\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase),
                    game = gamePath, gameReady = File.Exists(gamePath), streamline = Settings.StreamlineDir(store),
                    cache = cache.Length == 0 ? Settings.DefaultCacheDir : cache, hags = Recommended.GpuScheduling(),
                    mfgEnabled = enabled, mfgRequest = mfg ? (frames ?? "2") + "x" : "Aus",
                    mfgMissing = missing, canTest = card.LegacyRtx && mfg && missing == null && File.Exists(Victory) && Recommended.GpuScheduling() != 0,
                    dlssOff = !Settings.On(env, "VICTORY_DLSS"), loader = store.Get("mfg_loader", "winmm") == "winmm" ? "WinMM" : "Direct",
                    resolution = ChoiceLabel("resolution"), dlss = ChoiceLabel("dlss"), framegen = ChoiceLabel("framegen"), profile = ChoiceLabel("profile"),
                    installState = installState, testState = proof, status = status.Text, options = options,
                    extra = store.Get("extra", ""), busy = diagnosticBusy || game != null || loading != null,
                    diagnosticBusy = diagnosticBusy, logDir = Store.LogDir,
                    installLog = Tail(Path.Combine(Store.LogDir, "get-mfg.log"), 16000),
                    testLog = Tail(Path.Combine(Store.LogDir, "mfg-test.log"), 22000), gameLog = Tail(LatestLog(), 18000)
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
                if (action == "cancel-test")
                {
                    if (diagnosticBusy) { diagnosticCancelled = true; EndProcess(tool); status.Text = "Cancelling diagnostic..."; }
                    return;
                }
                if (action == "logs" || action == "proxy-logs")
                {
                    string folder = action == "logs" ? Store.LogDir : MfgProxy.Root;
                    Directory.CreateDirectory(folder);
                    Process.Start("explorer.exe", "\"" + folder + "\"");
                    return;
                }
                if (diagnosticBusy || game != null || loading != null)
                    throw new InvalidOperationException("Finish or cancel the current operation first.");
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
                    case "install-mfg": BeginMfgDiagnostic(false); break;
                    case "test-mfg": BeginMfgDiagnostic(true); break;
                    default: throw new ArgumentException("Unknown launcher action");
                }
            }
            catch (Exception ex)
            {
                if (modern != null) modern.Send(json.Serialize(new { type = "error", message = ex.Message }));
            }
            finally { modernHandling = false; PublishModern(); }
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
            if (probe && (!Settings.NeedsMfg(env) || Settings.MissingMfgPlugin(env) != null))
                throw new InvalidOperationException("Configure DLSS, Streamline and a DLSS MFG multiplier before testing.");
            if (probe && Recommended.GpuScheduling() == 0)
                throw new InvalidOperationException("Enable HAGS in Windows and restart before testing MFG.");
            bool needsD3d12 = probe && D3d12Check.Missing(here);
            if (needsD3d12 && MessageBox.Show(this, D3d12Check.Question, "NightFox", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            bool proxy = probe && MfgProxy.Use(store, env);
            string identity = TestIdentity(env);
            diagnosticBusy = true; diagnosticCancelled = false;
            installState = "Prüfung läuft";
            if (probe) { testKey = identity; testState = "GPU-Test läuft"; }
            status.Text = probe ? "MFG GPU-Test wird vorbereitet..." : "MFG-Installation wird geprüft...";
            Thread worker = new Thread(delegate()
            {
                bool verified = false, passed = false;
                string outcome = "";
                try
                {
                    Directory.CreateDirectory(Store.LogDir);
                    string installLog = Path.Combine(Store.LogDir, "get-mfg.log");
                    if (needsD3d12 && RunTool("get-d3d12", env, Path.Combine(Store.LogDir, "get-d3d12.log"), delegate(string line) { }, engine, 240000) != 0)
                        throw new IOException("Direct3D 12 runtime installation failed.");
                    if (diagnosticCancelled) throw new OperationCanceledException();
                    int code = RunTool("get-mfg", env, installLog, delegate(string line) { }, engine, 360000);
                    if (diagnosticCancelled) throw new OperationCanceledException();
                    verified = code == 0 && MfgProxy.Installed();
                    if (!verified) throw new IOException("MFG download or SHA-256 verification failed. See get-mfg.log.");
                    if (probe)
                    {
                        string executable = engine;
                        var probeEnv = new Dictionary<string, string>(env, StringComparer.OrdinalIgnoreCase);
                        if (proxy)
                        {
                            executable = MfgProxy.Prepare(engine, here);
                            probeEnv["VICTORY_MFG_WINMM_PROXY"] = "1";
                            File.AppendAllText(installLog, "\r\nWinMM proxy runtime: " + Path.GetDirectoryName(executable) + "\r\n");
                        }
                        if (diagnosticCancelled) throw new OperationCanceledException();
                        string testLog = Path.Combine(Store.LogDir, "mfg-test.log");
                        string frames; env.TryGetValue("VICTORY_FRAMEGEN_FRAMES", out frames);
                        File.WriteAllText(testLog, "# Requested: " + (frames ?? "2") + "x; method: " + (proxy ? "WinMM" : "Direct") + "\r\n");
                        int tested = RunTool("upscaler-check --require-mfg --output 1920x1080", probeEnv, testLog, delegate(string line) { }, executable, 240000);
                        if (diagnosticCancelled) throw new OperationCanceledException();
                        passed = tested == 0;
                        outcome = passed ? "GPU-Test bestanden: angeforderter Multiplikator in der Testszene bestätigt." :
                            "GPU-Test fehlgeschlagen: Multiplikator nicht bestätigt. Siehe mfg-test.log.";
                    }
                    else outcome = "MFG Unlocker installiert und SHA-256 verifiziert.";
                }
                catch (OperationCanceledException) { outcome = "MFG-Vorgang abgebrochen."; }
                catch (Exception ex) { outcome = "MFG: " + ex.Message; }
                Ui(delegate {
                    diagnosticBusy = false;
                    installState = verified ? "Verifiziert" : "Nicht verifiziert";
                    if (probe) { testKey = identity; testState = passed ? "Bestanden" : diagnosticCancelled ? "Abgebrochen" : "Nicht bestanden"; }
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

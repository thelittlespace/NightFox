// UI-only smoke tests for the real launcher layout. No game, SDK or DLL is needed.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace NightFox
{
    static class LauncherLayoutTests
    {
        static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        static void CheckOptions()
        {
            Card legacy = new Card { Name = "NVIDIA GeForce RTX 2070", Gb = 8 };
            Card native = new Card { Name = "NVIDIA GeForce RTX 5070", Gb = 12 };
            Card amd = new Card { Name = "AMD Radeon RX 7900", Gb = 20 };
            foreach (Card card in new Card[] { legacy, native, amd })
            {
                int[] counts = new int[4];
                foreach (Opt o in Settings.Options(card))
                {
                    int section = OptionsPanel.SectionOf(o.Key);
                    Assert(section >= 0 && section < 4, "No page for " + o.Key);
                    counts[section]++;
                    for (int i = 0; i < o.Values.Length; i++)
                        Assert(!string.IsNullOrWhiteSpace(OptionsPanel.ChoiceName(o, i)), "Empty option name: " + o.Key);
                    if (o.Key == "framegen")
                    {
                        Assert(section == OptionsPanel.FrameGeneration, "FG is in the wrong section");
                        if (card == legacy || card == native)
                            for (int n = 3; n <= 6; n++)
                            {
                                int i = Array.IndexOf(o.Values, n.ToString());
                                Assert(i >= 0 && OptionsPanel.ChoiceName(o, i).StartsWith(n + "x"), "Multiplier hidden: " + n);
                            }
                    }
                }
                Assert(counts[0] == 3 && counts[1] == 3 && counts[2] == 5 && counts[3] == 4, "Settings lost or miscategorized");
            }
        }

        static void CheckCard()
        {
            Opt opt = new Opt("framegen", "Frame Generation", false, "0",
                new string[] { "0", "1", "3", "4", "5", "6" },
                new string[] { "Off", "2x", "3x", "4x", "5x", "6x" }, "Details");
            using (OptionCard card = new OptionCard(opt, "Select a multiplier.", true, opt.Names, delegate { }))
            {
                foreach (int logicalWidth in new int[] { 240, 380, 520, 740 })
                {
                    card.Width = LayoutUnits.Px(logicalWidth);
                    foreach (Control c in card.Controls)
                    {
                        Assert(c.Left >= 0 && c.Top >= 0 && c.Right <= card.ClientSize.Width && c.Bottom <= card.ClientSize.Height,
                            "Control clipped at " + logicalWidth + ": " + c.Text);
                        foreach (Control other in card.Controls)
                            if (other != c)
                                Assert(!c.Bounds.IntersectsWith(other.Bounds), "Overlapping controls: " + c.Text + " / " + other.Text);
                    }
                    Assert(card.Choice.Items.Count == 6, "Choice count changed on resize");
                }
            }
        }

        // Test the same shell and settings deck used by both the launcher and
        // F1 menu, without constructing MainForm (which opens user settings).
        static void CheckShell()
        {
            using (Form form = new Form())
            {
                form.AutoScaleMode = AutoScaleMode.None;
                form.ShowInTaskbar = false;
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(0, 0);
                LauncherShell shell = new LauncherShell("NightFox layout test", "RTX 2070 - synthetic fixture", false);
                OptionsPanel options = new OptionsPanel(new Store(), new Card { Name = "NVIDIA GeForce RTX 2070", Gb = 8 }, false);
                shell.Workspace.Controls.Add(options);
                for (int i = 0; i < OptionsPanel.Titles.Length; i++) shell.Page(i, OptionsPanel.Titles[i]);
                shell.Navigate += delegate(int index) { options.ShowSection(index); shell.Select(index); };
                Button play = LayoutUnits.Button("Play", true, 44);
                shell.Footer.ColumnCount = 1; shell.Footer.RowCount = 1;
                shell.Footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                shell.Footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                play.Dock = DockStyle.Fill;
                shell.Footer.Controls.Add(play, 0, 0);
                form.Controls.Add(shell);
                form.ClientSize = new Size(LayoutUnits.Px(690), LayoutUnits.Px(480));
                // No first-start dialogs, no saved settings, and no game process.
                form.Show();
                Application.DoEvents();
                foreach (int w in new int[] { 690, 1030 })
                {
                    form.ClientSize = new Size(LayoutUnits.Px(w), LayoutUnits.Px(w == 690 ? 480 : 730));
                    Application.DoEvents();
                    Assert(shell.Workspace.Bottom <= shell.Footer.Top, "Workspace overlaps the footer");
                    Assert(shell.Footer.Bottom <= shell.ClientSize.Height, "Footer outside shell");
                    Assert(play.Width > 0 && play.Height > 0 && play.Bottom <= shell.Footer.ClientSize.Height, "Play button clipped");
                    for (int section = 0; section < OptionsPanel.Titles.Length; section++)
                    {
                        options.ShowSection(section); shell.Select(section); Application.DoEvents();
                        int visible = 0;
                        foreach (Control child in options.Controls) if (child.Visible) visible++;
                        Assert(visible == 1, "Expected exactly one visible settings page");
                    }
                }
                form.Close();
            }
        }

        static void CheckProxy()
        {
            Store store = new Store();
            Dictionary<string, string> env = new Dictionary<string, string>();
            foreach (string key in new string[] { "VICTORY_MFG_UNLOCKER", "VICTORY_DLSS", "VICTORY_FRAMEGEN", "VICTORY_THIN" })
                env[key] = "1";
            Assert(MfgProxy.Use(store, env), "WinMM should be the default MFG load method");
            store.Set("mfg_loader", "direct");
            Assert(!MfgProxy.Use(store, env), "Direct mode must not stage WinMM");
            store.Set("mfg_loader", "winmm");
            env["VICTORY_FSR_FRAMEGEN"] = "1";
            Assert(!MfgProxy.Use(store, env), "FSR must not stage WinMM");
            env.Remove("VICTORY_FSR_FRAMEGEN"); env.Remove("VICTORY_FRAMEGEN");
            Assert(!MfgProxy.Use(store, env), "Plain DLSS must not stage WinMM");
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nightfox-proxy-test-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                string from = System.IO.Path.Combine(dir, "fixture.txt");
                string to = System.IO.Path.Combine(dir, "copy.txt");
                System.IO.File.WriteAllText(from, "synthetic fixture only");
                string hash = MfgProxy.Sha256(from);
                MfgProxy.CopyVerified(from, to, hash);
                MfgProxy.CopyVerified(from, to, hash);
                Assert(MfgProxy.Sha256(to) == hash, "Verified copy mismatch");
                System.IO.File.WriteAllText(to, "unrelated file");
                bool refused = false;
                try { MfgProxy.CopyVerified(from, to, hash); }
                catch (System.IO.IOException) { refused = true; }
                Assert(refused && System.IO.File.ReadAllText(to) == "unrelated file", "Existing foreign file was overwritten");
                string foreign = System.IO.Path.Combine(dir, "dxgi.dll");
                System.IO.File.WriteAllText(foreign, "synthetic foreign executable");
                refused = false;
                try { MfgProxy.CheckRuntimeDirectory(dir, "nightfox-engine.exe", false); }
                catch (System.IO.IOException) { refused = true; }
                Assert(refused, "Unexpected executable accepted in managed proxy directory");
                System.IO.File.Delete(foreign);
                MfgProxy.CheckRuntimeDirectory(dir, "nightfox-engine.exe", false);
            }
            finally { System.IO.Directory.Delete(dir, true); }
        }

        static void CheckAtomicSettings()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nightfox-settings-test-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                string file = System.IO.Path.Combine(dir, "settings.ini");
                Store.WriteSettingsAtomic(file, new string[] { "first=1" });
                Store.WriteSettingsAtomic(file, new string[] { "second=2" });
                Assert(System.IO.File.ReadAllLines(file)[0] == "second=2", "Atomic settings replacement failed");
                Assert(System.IO.Directory.GetFiles(dir).Length == 1, "Temporary settings file was left behind");
            }
            finally { System.IO.Directory.Delete(dir, true); }
        }

        static void CheckLoadingWindow()
        {
            using (LoadingForm form = new LoadingForm())
            {
                form.Show();
                Application.DoEvents();
                form.Show_("Test preparation", new string('x', 4000), 2, 5);
                form.CanSkip(true);
                Application.DoEvents();
                Assert(form.ClientSize.Height > 0, "Preparation window has no client area");
                form.Show_("Test unknown progress", "Details remain visible", -1, 0);
                form.CanSkip(false);
                form.Close();
            }
        }

        [STAThread]
        static int Main()
        {
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            CheckOptions();
            CheckAtomicSettings();
            CheckLoadingWindow();
            CheckProxy();
            CheckCard();
            CheckShell();
            Console.WriteLine("NightFox launcher layout smoke tests passed at " + Scaling.Dpi + " DPI.");
            return 0;
        }
    }
}

// Offline regression tests for the real launcher settings. Compiled into a
// separate console executable; no game, GPU, launcher window or mod is needed.
using System;
using System.Collections.Generic;
using System.IO;

namespace NightFox
{
    static class MfgLauncherTests
    {
        static void Assert(bool value, string message)
        {
            if (!value) throw new Exception(message);
        }

        static Dictionary<string, string> Env()
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        static Opt Find(Card card, string key)
        {
            foreach (Opt opt in Settings.Options(card)) if (opt.Key == key) return opt;
            throw new Exception("Missing option " + key);
        }

        static void CheckOptions(Card card, bool all)
        {
            Opt fg = Find(card, "framegen");
            Assert(fg.Values.Length == fg.Names.Length, "Framegen menu indices do not match");
            Assert((Array.IndexOf(fg.Values, "5") >= 0) == all, "5x menu availability wrong");
            Assert((Array.IndexOf(fg.Values, "6") >= 0) == all, "6x menu availability wrong");
            Opt mod = Find(card, "mfg_unlocker");
            Assert(mod.Otherwise == "0" && !mod.Live, "Mod must default off and require restart");
        }

        static void CheckMapping(Card card, bool mfg, string choice, string expected)
        {
            Dictionary<string, string> env = Env();
            Settings.SetDlssFg(env, card, choice, mfg);
            if (expected == null)
                Assert(!env.ContainsKey("VICTORY_FRAMEGEN") && !env.ContainsKey("VICTORY_FRAMEGEN_FRAMES"), "Unexpected FG on " + card.Name + "/" + choice);
            else
                Assert(env["VICTORY_FRAMEGEN"] == "1" && env["VICTORY_FRAMEGEN_FRAMES"] == expected, "Wrong multiplier on " + card.Name + "/" + choice);
        }

        static int Main()
        {
            Card turing = new Card { Name = "NVIDIA GeForce RTX 2070", Gb = 8 };
            Card ampere = new Card { Name = "NVIDIA GeForce RTX 3060 Laptop GPU", Gb = 6 };
            Card ada = new Card { Name = "NVIDIA GeForce RTX 4070 SUPER", Gb = 12 };
            Card blackwell = new Card { Name = "NVIDIA GeForce RTX 5070", Gb = 12 };
            Card amd = new Card { Name = "AMD Radeon RX 7900", Gb = 20 };
            Card workstation = new Card { Name = "NVIDIA RTX 2000 Ada Generation", Gb = 16 };
            Card workstation50 = new Card { Name = "NVIDIA RTX 5000 Ada Generation", Gb = 32 };
            Card gtx = new Card { Name = "NVIDIA GeForce GTX 1080", Gb = 8 };
            Card unknown = new Card();
            Assert(ada.NativeDlssFg && blackwell.NativeDlssFg && !turing.NativeDlssFg, "Native DLSS FG classification");
            Assert(!workstation50.Rtx50 && !gtx.Rtx, "Incorrect workstation/GTX classification");
            foreach (Card other in new Card[] { amd, gtx, workstation, workstation50, unknown })
            {
                Opt options = Find(other, "framegen");
                Assert(Array.IndexOf(options.Values, "1") < 0 && options.Values.Length == options.Names.Length, "Unsupported GPU has a DLSS FG option");
                CheckMapping(other, false, "1", null);
            }
            Assert(turing.LegacyRtx && ampere.LegacyRtx && !ada.LegacyRtx && !blackwell.LegacyRtx && !amd.LegacyRtx && !workstation.LegacyRtx, "Incorrect legacy RTX identification");
            CheckOptions(turing, true);
            CheckOptions(ampere, true);
            CheckOptions(ada, false);
            CheckOptions(blackwell, true);
            CheckOptions(amd, false);
            for (int n = 2; n <= 6; n++)
            {
                string choice = n == 2 ? "1" : n.ToString();
                CheckMapping(turing, true, choice, n.ToString());
                CheckMapping(ampere, true, choice, n.ToString());
                CheckMapping(turing, false, choice, null);
                CheckMapping(ada, false, choice, n == 2 ? "2" : null);
                CheckMapping(blackwell, false, choice, n.ToString());
                CheckMapping(amd, true, choice, null);
            }
            foreach (string choice in new string[] { "0", "fsr", "lossless", "7", "" })
                CheckMapping(turing, true, choice, null);

            // Exercise every combination of opt-in, DLSS, DLSS-G, FSR and submission ordering.
            string[] switches = { "VICTORY_MFG_UNLOCKER", "VICTORY_DLSS", "VICTORY_FRAMEGEN", "VICTORY_FSR_FRAMEGEN", "VICTORY_THIN" };
            for (int mask = 0; mask < 32; mask++)
            {
                Dictionary<string, string> env = Env();
                for (int bit = 0; bit < switches.Length; bit++)
                    if ((mask & (1 << bit)) != 0) env[switches[bit]] = "1";
                Assert(Settings.NeedsMfg(env) == (mask == 23), "Incorrect installer gate for mask " + mask);
            }
            Dictionary<string, string> asyncEnv = Env();
            foreach (string key in new string[] { "VICTORY_MFG_UNLOCKER", "VICTORY_DLSS", "VICTORY_FRAMEGEN", "VICTORY_ASYNC_SUBMIT" }) asyncEnv[key] = "1";
            Assert(Settings.NeedsMfg(asyncEnv), "Async submission must allow MFG");
            Assert(Settings.MissingMfgPlugin(asyncEnv) != null, "Missing SDK not detected");
            string dir = Path.Combine(Path.GetTempPath(), "mfg test [" + Guid.NewGuid().ToString("N") + "]");
            Directory.CreateDirectory(dir);
            try
            {
                asyncEnv["VICTORY_STREAMLINE_DIR"] = dir;
                string[] files = { "sl.interposer.dll", "sl.common.dll", "sl.dlss.dll", "sl.dlss_g.dll", "sl.reflex.dll", "sl.pcl.dll" };
                foreach (string file in files)
                {
                    Assert(Settings.MissingMfgPlugin(asyncEnv) == file, "Wrong missing-plugin report for " + file);
                    File.WriteAllText(Path.Combine(dir, file), "not a real DLL");
                }
                Assert(Settings.MissingMfgPlugin(asyncEnv) == null, "Complete fixture not detected");
            }
            finally { Directory.Delete(dir, true); }
            Store selected = new Store();
            selected.Set("framegen", "6");
            Assert(Settings.FrameGenerationProblem(selected, turing, Env()) != null, "Missing DLSS silently discarded a stored request");
            Assert(Settings.FrameGenerationProblem(selected, gtx, Env()) != null, "Incompatible stored multiplier not reported");
            selected.Set("framegen", "1");
            Dictionary<string, string> nativeEnv = Env();
            nativeEnv["VICTORY_DLSS"] = "1";
            nativeEnv["VICTORY_FRAMEGEN"] = "1";
            nativeEnv["VICTORY_FRAMEGEN_FRAMES"] = "6";
            Assert(Settings.FrameGenerationProblem(selected, ada, nativeEnv) != null, "RTX 40 accepted a native 6x request");
            nativeEnv["VICTORY_FRAMEGEN_FRAMES"] = "2";
            Assert(Settings.FrameGenerationProblem(selected, ada, nativeEnv) == null, "RTX 40 rejected 2x");
            selected.Set("extra", "NIGHTFOX_MFG_WINMM_PROXY=1");
            Assert(!Settings.Environment_(selected, turing, false).ContainsKey("VICTORY_MFG_WINMM_PROXY"), "Internal proxy flag can be set by advanced options");
            Store profile = new Store();
            profile.Set("dlss", "off");
            Assert(profile.Get("mfg_unlocker", "0") == "0", "Fresh profile opted in without consent");
            Settings.ConfigureMfgProfile(profile, turing, true);
            Assert(profile.Get("framegen", "") == "1" && profile.Get("dlss", "") == "balanced" &&
                profile.Get("resolution", "") == "1080" && Settings.GameFgUnlock(profile, turing), "Recommended MFG profile incomplete");
            profile.Set("framegen", "4");
            Settings.ConfigureMfgProfile(profile, turing, true);
            Assert(profile.Get("framegen", "") == "4", "Existing multiplier lost");
            profile.Set("mfg_loader", "direct");
            Assert(!Settings.GameFgUnlock(profile, turing), "Direct mode must not manage a game-facing GPU override");
            string controlDir = Path.Combine(Path.GetTempPath(), "nightfox-mfg-control-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(controlDir);
            try
            {
                string ini = Path.Combine(controlDir, "RTX40MFG-UI.ini");
                File.WriteAllText(ini, "[Other]\r\nKeep=42\r\n");
                string config = MfgProxy.WriteControl(controlDir, 4, true, true);
                Assert(File.ReadAllText(ini).Contains("Keep=42") && File.ReadAllText(ini).Contains("GpuNameOverride=1"), "Prelaunch INI missing or unrelated setting lost");
                Assert(File.ReadAllText(config).Contains("\"followGame\":true") && File.ReadAllText(config).Contains("\"multiplier\":4"), "Follow game not prepared");
                MfgProxy.WriteControl(controlDir, 2, false, true);
                Assert(File.ReadAllText(ini).Contains("GpuNameOverride=0"), "Explicit compatibility opt-out was ignored");
                File.Delete(ini);
                MfgProxy.WriteControl(controlDir, 3, true, false);
                Assert(!File.Exists(ini), "Direct mode created a game compatibility INI");
            }
            finally { Directory.Delete(controlDir, true); }
            MfgProbeReport report = MfgProbeReport.Parse("MFG verification: requested 6x, accepted 6x, 38 presents reported exactly 6 frames with status 0; final status 0x0; minimum 30 matching samples\r\n");
            Assert(report != null && report.Evidence && report.Matched == 38, "Valid 6x engine report not recognized");
            report = MfgProbeReport.Parse("MFG verification: requested 6x, accepted 2x, 12 presents reported exactly 6 frames with status 0; final status 0x0; minimum 30 matching samples");
            Assert(report != null && !report.Evidence, "Fallback was presented as proof of 6x");
            Assert(MfgProbeReport.Parse("MFG smoke test passed at the requested multiplier.") == null, "Success message without metrics was accepted");
            GameGraphicsReport gameReport = GameGraphicsReport.Parse("DLSS per frame: 1.00 upscalings by DLSS (1.00 of them with the scene jittered), 0.00 failed, 0.00 left to the title's FidelityFX (200 by DLSS so far)\r\nDLSS Frame Generation: 30 presents with it on, 0 off, 60 frames shown by it (status 0x0, 1 generated a frame asked); latency markers set where the title does it: 30 of 30");
            Assert(gameReport.DlssEvaluations == 200 && gameReport.FgPresents == 30 && gameReport.MoreFramesObserved, "Gameplay observations not recognized");
            gameReport = GameGraphicsReport.Parse("DLSS Frame Generation: 30 presents with it on, 0 off, 30 frames shown by it (status 0x2, 1 generated a frame asked); not running (see above)");
            Assert(!gameReport.MoreFramesObserved && gameReport.Status == "0x2", "Failed FG presented as working");
            Assert(GameGraphicsReport.Parse("upscaling      DLSS on, frame generation on").DlssEvaluations == null, "Capability message counted as actual DLSS work");
            Console.WriteLine("MFG launcher settings tests passed.");
            return 0;
        }
    }
}

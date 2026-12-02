// The launcher: one window for everything a player sets before the title starts.
//
//  - asks once for the folder of the player's own copy of the title (a folder is enough: the
//    executable in it is found);
//  - settings: resolution and console profile, DLSS, frame generation, display mode, the card's
//    memory limit, texture loading, frame-rate target, priority, log, further switches;
//  - before the title starts, behind a loading screen: the title's shaders are translated (once
//    per build of the layer and set of switches) and the pipelines earlier runs asked for are
//    compiled, with the very switches of the run;
//  - starts the title, makes its window what "Display" says, and stays in the background:
//    F1 while playing opens the settings (each marked "at once" or "after restart"), with
//    "Restart the game" and "Quit the game";
//  - makes a desktop shortcut on the first start.
//
// It only starts nightfox-engine.exe (beside it) with environment switches; nothing of the title is in
// it. Settings: %LOCALAPPDATA%\NightFox\launcher.ini. Logs: %LOCALAPPDATA%\NightFox\logs.
//
// Built by scripts\build-launcher.ps1 with the C# compiler of the .NET Framework that every
// Windows 10/11 has (C# 5: no newer syntax here).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("NightFox launcher")]
[assembly: AssemblyProduct("NightFox")]
[assembly: AssemblyDescription("Settings and start for the NightFox layer")]
[assembly: AssemblyCompany("thelittlespace")]
[assembly: AssemblyCopyright("GPL-3.0-or-later")]
[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyFileVersion("0.1.0.0")]
[assembly: AssemblyInformationalVersion("0.1.0-preview")]

namespace NightFox
{
    // The launcher reads no keys, changes no other program's window and starts no system tools: the
    // game's own window tells it of F1 and F2 (VICTORY_LAUNCHER_KEYS) and takes its display mode itself
    // (VICTORY_DISPLAY). Those things, done from outside the game, made antivirus programs flag it.
    static class Native
    {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("dxgi.dll")] public static extern int CreateDXGIFactory1([In] ref Guid iid, out IDxgiFactory1 factory);
    }

    // DXGI's list of graphics adapters (only the calls the card choice makes; the others hold their
    // places in the interfaces' tables).
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DxgiAdapterDesc1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("29038f61-3839-4626-91fd-086879011a05")]
    interface IDxgiAdapter1
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        void EnumOutputs(); void GetDesc(); void CheckInterfaceSupport();
        [PreserveSig] int GetDesc1(out DxgiAdapterDesc1 desc);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("770aae78-f26f-4dba-a829-253c83d1b387")]
    interface IDxgiFactory1
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        void EnumAdapters(); void MakeWindowAssociation(); void GetWindowAssociation(); void CreateSwapChain(); void CreateSoftwareAdapter();
        [PreserveSig] int EnumAdapters1(uint index, out IDxgiAdapter1 adapter);
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLinkObject { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr data, uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int cmd);
        void SetShowCmd(int cmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    // launcher.ini: key=value lines; in a value a line break is written as \n, a backslash as two.
    class Store
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NightFox");
        // Legacy settings are read once if the NightFox settings do not exist.
        public static readonly string LegacyDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "foxhound");
        public static readonly string LogDir = Path.Combine(Dir, "logs");

        public static string ExistingSavePath(string name)
        {
            string target = Path.Combine(Dir, name);
            string old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "victory", name);
            // Do not move or overwrite saves from an earlier fork.
            return !Directory.Exists(target) && Directory.Exists(old) ? old : target;
        }

        public static string ReadPath(string name)
        {
            string target = Path.Combine(Dir, name);
            return File.Exists(target) ? target : Path.Combine(LegacyDir, name);
        }
        readonly Dictionary<string, string> values = new Dictionary<string, string>();
        static string File_ { get { return Path.Combine(Dir, "launcher.ini"); } }

        public static Store Load()
        {
            Store s = new Store();
            try
            {
                string source = ReadPath("launcher.ini");
                foreach (string line in File.ReadAllLines(source, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) s.values[line.Substring(0, eq)] = Unescape(line.Substring(eq + 1));
                }
                if (!File.Exists(File_)) { s.Set("shortcut_made", "0"); s.Save(); }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return s;
        }

        // \\ is a backslash, \n a line break (a path may hold "\n" itself).
        static string Unescape(string v)
        {
            StringBuilder b = new StringBuilder(v.Length);
            for (int i = 0; i < v.Length; i++)
            {
                if (v[i] == '\\' && i + 1 < v.Length) { i++; b.Append(v[i] == 'n' ? '\n' : v[i]); }
                else b.Append(v[i]);
            }
            return b.ToString();
        }

        public string Get(string key, string otherwise)
        {
            string v;
            return values.TryGetValue(key, out v) ? v : otherwise;
        }

        public bool Has(string key) { return values.ContainsKey(key); }

        public void Set(string key, string value) { values[key] = value ?? ""; }

        public string LastSaveError { get; private set; }

        internal static void WriteSettingsAtomic(string path, string[] lines)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(temp, lines, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        public void Save()
        {
            LastSaveError = null;
            try
            {
                Directory.CreateDirectory(Dir);
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, string> p in values) lines.Add(p.Key + "=" + p.Value.Replace("\r", "").Replace("\\", "\\\\").Replace("\n", "\\n"));
                lines.Sort(StringComparer.Ordinal);
                WriteSettingsAtomic(File_, lines.ToArray());
            }
            catch (IOException ex) { LastSaveError = ex.Message; }
            catch (UnauthorizedAccessException ex) { LastSaveError = ex.Message; }
        }
    }

    // Whether Windows can give programs the memory the game needs: RAM and page file together (the
    // commit limit). While the game runs the test PC commits about 48 GB in all (31 GB of RAM, the rest
    // in its page file); past the limit allocations fail and the title stops ("Failed to allocate ...").
    // A page file whose size Windows manages grows as needed: no warning then.
    // Windows 10's own Direct3D 12 refuses the root signatures every translated shader uses (descriptor
    // heaps indexed directly); nightfox-engine.exe then loads Microsoft's newer runtime (the D3D12 Agility SDK)
    // from a D3D12 folder beside it (apps\victory\src\agility.rs). `nightfox-engine get-d3d12` fetches it.
    static class D3d12Check
    {
        static bool Windows10()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int build;
                    return k != null && int.TryParse(Convert.ToString(k.GetValue("CurrentBuildNumber", "")), out build) && build < 22000;
                }
            }
            catch (Exception) { return false; }
        }

        // True on Windows 10 while D3D12\D3D12Core.dll is not beside nightfox-engine.exe.
        public static bool Missing(string here)
        {
            return Windows10() && !File.Exists(Path.Combine(Path.Combine(here, "D3D12"), "D3D12Core.dll"));
        }

        public const string Question =
            "This is Windows 10. Its own Direct3D 12 refuses the root signatures the game's translated shaders need, and the game would stop at the start.\n\n" +
            "Microsoft's newer runtime (the D3D12 Agility SDK, D3D12Core.dll) takes them. Download it now from nuget.org (about 20 MB, once)?\n\n" +
            "It goes into the D3D12 folder beside nightfox-engine.exe and is kept only when Microsoft signed it. It is Microsoft's, under Microsoft's licence (saved beside it).";
    }

    static class MemoryCheck
    {
        [StructLayout(LayoutKind.Sequential)]
        class Status
        {
            public uint Length = 64;
            public uint Load;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtended;
        }

        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] Status s);

        // RAM and page file at least, in GB.
        const double Needed = 52;

        // The PC's RAM in GB (0: not known).
        public static double RamGb()
        {
            Status s = new Status();
            return GlobalMemoryStatusEx(s) ? s.TotalPhys / 1073741824.0 : 0;
        }

        // Null when there is enough, else the warning's text.
        public static string Warning()
        {
            Status s = new Status();
            if (!GlobalMemoryStatusEx(s)) return null;
            double ram = s.TotalPhys / 1073741824.0;
            double most = MostPageFileGb();
            if (most < 0) return ManagedWarning(s, ram);
            if (ram + most >= Needed) return null;
            string file = most == 0 ? "no page file" : string.Format("a page file of at most {0:0} GB", most);
            return string.Format(
                "Windows can give programs at most {0:0} GB of memory on this PC: {1:0} GB of RAM and {2}.\n\n" +
                "While the game runs, the test PC uses about 48 GB of it. When Windows runs out, the game stops, often with \"Failed to allocate\".\n\n" +
                "Fix: Start, type \"View advanced system settings\", then Performance: Settings, Advanced, Virtual memory: Change. Tick \"Automatically manage paging file size for all drives\" (or set a maximum of at least {3:0} MB), then restart Windows.\n\n" +
                "Play anyway?",
                ram + most, ram, file, Math.Ceiling(Needed - ram) * 1024);
        }

        // For a page file whose size Windows manages: null when it can grow far enough, else the
        // warning's text. Windows grows such a file only as far as the drive's free space and its own
        // cap (three times the RAM or 4 GB, at most an eighth of the drive) let it. Issue #9: a PC with
        // 32 GB of RAM stood at a limit of 35 GB, 3.3 GB of it left, when the title stopped with
        // "Failed to allocate upload buffer" as its world loaded.
        static string ManagedWarning(Status s, double ram)
        {
            // (The commit limit less the RAM: the page files' present size.)
            return ManagedWarning(PagingFiles(), ram, Math.Max(0, (s.TotalPageFile - s.TotalPhys) / 1073741824.0), DriveGb);
        }

        // A drive's free space and size in GB, null when they cannot be read.
        static double[] DriveGb(string drive)
        {
            try
            {
                DriveInfo info = new DriveInfo(drive);
                return new double[] { info.AvailableFreeSpace / 1073741824.0, info.TotalSize / 1073741824.0 };
            }
            catch (Exception) { return null; }
        }

        // ManagedWarning for the page file entries `files`, `ram` and `now` GB of RAM and page files,
        // and drives as `readDrive` reads them (free space, size).
        static string ManagedWarning(string[] files, double ram, double now, Func<string, double[]> readDrive)
        {
            if (files == null) return null;
            List<string> drives = new List<string>();
            foreach (string f in files)
            {
                string[] p = f.Trim().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0) continue;
                long min = 0, max = 0;
                bool managed = p[0].StartsWith("?") || p.Length < 3
                    || (long.TryParse(p[1], out min) && long.TryParse(p[2], out max) && min == 0 && max == 0);
                if (!managed) return null;                                  // fixed and managed together: not judged
                if (!p[0].StartsWith("?") && (p[0].Length < 2 || p[0][1] != ':')) return null;
                string drive = p[0].StartsWith("?") ? (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:") : p[0].Substring(0, 2);
                if (!drives.Contains(drive.ToUpperInvariant())) drives.Add(drive.ToUpperInvariant());
            }
            if (drives.Count == 0) return null;
            double free = 0, cap = 0;
            foreach (string d in drives)
            {
                double[] gb = readDrive(d);
                if (gb == null) return null;
                free += gb[0];
                cap += Math.Min(Math.Max(3 * ram, 4), gb[1] / 8);
            }
            double reach = ram + Math.Min(now + free, cap);
            if (reach >= Needed) return null;
            string where = string.Join(", ", drives.ToArray());
            // (Space freed helps only while Windows' own cap is far enough off.)
            bool byDisk = now + free < cap && ram + cap >= Needed;
            return string.Format(
                "Windows manages the page file's size, but it can grow only so far: Windows can give programs at most about {0:0} GB of memory on this PC ({1:0} GB of RAM, a page file of {2:0} GB now on {3}, {4}).\n\n" +
                "While the game runs, the test PC uses about 48 GB of it. When Windows runs out, the game stops, often with \"Failed to allocate\".\n\n" +
                "Fix: {5}, then restart Windows.\n\n" +
                "Play anyway?",
                reach, ram, now, where,
                byDisk ? string.Format("{0:0} GB free there", free) : string.Format("Windows grows it to at most {0:0} GB there", cap),
                byDisk
                    ? string.Format("free at least {0:0} GB on {1}, or put the page file on a drive with more free space (Start, type \"View advanced system settings\", then Performance: Settings, Advanced, Virtual memory: Change)", Math.Ceiling(Needed - reach), where)
                    : string.Format("set a page file of a fixed size instead (Start, type \"View advanced system settings\", then Performance: Settings, Advanced, Virtual memory: Change; untick \"Automatically manage\", choose \"Custom size\" with a maximum of at least {0:0} MB)", Math.Ceiling(Needed - ram) * 1024));
        }

        // The registry's page file entries ("path min max" in MB), null when they cannot be read.
        static string[] PagingFiles()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management"))
                {
                    return k == null ? null : k.GetValue("PagingFiles") as string[];
                }
            }
            catch (Exception) { return null; }
        }

        // The most the page files may grow to, in GB: -1 when Windows manages a size (it grows as
        // needed, ManagedWarning) or the setting cannot be read.
        static double MostPageFileGb()
        {
            string[] files = PagingFiles();
            if (files == null) return -1;
            double sum = 0;
            foreach (string f in files)
            {
                string[] p = f.Trim().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0) continue;
                if (p[0].StartsWith("?") || p.Length < 3) return -1;    // managed by Windows
                long min, max;
                if (!long.TryParse(p[1], out min) || !long.TryParse(p[2], out max)) return -1;
                if (min == 0 && max == 0) return -1;                    // "System managed size"
                sum += max / 1024.0;
            }
            return sum;                                                 // 0: no page file
        }
    }

    // The graphics card a run uses, by the layer's rule: the first hardware adapter whose name holds
    // VICTORY_ADAPTER (a further switch or the environment), else the one with the most memory of its own.
    // The choice is DXGI's: the registry's figure for an integrated GPU can be larger than a graphics
    // card's (issue #14). The size is the registry's for the chosen card where it has one.
    class Card
    {
        public string Name = "";
        public double Gb;   // 0: not found
        public bool Nvidia { get { return Name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 || Name.IndexOf("GeForce RTX", StringComparison.OrdinalIgnoreCase) >= 0; } }
        // Use the same conservative consumer GPU classification in both UIs,
        // recommendations and environment mapping. Do not mistake RTX 5000
        // Ada workstation cards or GTX cards for GeForce RTX 50-series GPUs.
        public int ConsumerRtxSeries
        {
            get
            {
                Match m = Regex.Match(Name ?? "", @"\bGeForce\s+RTX\s*(20|30|40|50)\d{2}\b", RegexOptions.IgnoreCase);
                return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
            }
        }
        public bool Rtx50 { get { return ConsumerRtxSeries == 50; } }
        public bool NativeDlssFg { get { return ConsumerRtxSeries == 40 || ConsumerRtxSeries == 50; } }
        public bool LegacyRtx { get { return ConsumerRtxSeries == 20 || ConsumerRtxSeries == 30; } }
        public bool Rtx { get { return Nvidia && Regex.IsMatch(Name ?? "", @"\bRTX\b", RegexOptions.IgnoreCase); } }
        public bool Amd { get { return Name.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || Name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0; } }

        public static Card Detect()
        {
            string named = Environment.GetEnvironmentVariable("NIGHTFOX_ADAPTER") ?? Environment.GetEnvironmentVariable("VICTORY_ADAPTER") ?? "";
            foreach (string raw in Store.Load().Get("extra", "").Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0 || line.StartsWith("#")) continue;
                string key = line.Substring(0, eq).Trim().ToUpperInvariant();
                if (key == "NIGHTFOX_ADAPTER" || key == "VICTORY_ADAPTER" || key == "ADAPTER") named = line.Substring(eq + 1).Trim();
            }
            named = named.Trim();
            Card best = new Card();
            try
            {
                Guid iid = typeof(IDxgiFactory1).GUID;
                IDxgiFactory1 factory;
                if (Native.CreateDXGIFactory1(ref iid, out factory) == 0 && factory != null)
                {
                    long most = -1;
                    for (uint i = 0; i < 64; i++)
                    {
                        IDxgiAdapter1 a;
                        if (factory.EnumAdapters1(i, out a) != 0 || a == null) break;
                        DxgiAdapterDesc1 d;
                        int hr = a.GetDesc1(out d);
                        Marshal.ReleaseComObject(a);
                        if (hr != 0 || (d.Flags & 2) != 0) continue;   // 2: the software adapter
                        long own = (long)d.DedicatedVideoMemory.ToUInt64();
                        string name = (d.Description ?? "").Trim();
                        if (named.Length > 0 && name.IndexOf(named, StringComparison.OrdinalIgnoreCase) >= 0) { best.Name = name; best.Gb = own / 1073741824.0; break; }
                        if (own > most) { most = own; best.Name = name; best.Gb = own / 1073741824.0; }
                    }
                    Marshal.ReleaseComObject(factory);
                }
            }
            catch (Exception) { }
            if (best.Name.Length == 0) return FromRegistry(null);
            Card listed = FromRegistry(best.Name);
            if (listed.Gb > 0) best.Gb = listed.Gb;
            return best;
        }

        // The registry's cards: the one named (null: the one with the most memory).
        static Card FromRegistry(string only)
        {
            Card best = new Card();
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls == null) return best;
                    foreach (string sub in cls.GetSubKeyNames())
                    {
                        try
                        {
                            using (RegistryKey k = cls.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                object size = k.GetValue("HardwareInformation.qwMemorySize");
                                object name = k.GetValue("DriverDesc");
                                if (size == null || name == null) continue;
                                if (only != null && !string.Equals(name.ToString().Trim(), only, StringComparison.OrdinalIgnoreCase)) continue;
                                double gb = Convert.ToInt64(size) / 1073741824.0;
                                if (gb > best.Gb) { best.Gb = gb; best.Name = name.ToString(); }
                            }
                        }
                        catch (Exception) { }   // subkeys this user may not open
                    }
                }
            }
            catch (Exception) { }
            return best;
        }
    }

    class Opt
    {
        public string Key, Label, Otherwise, Hint;
        public string[] Values, Names;
        public bool Live;   // takes effect at once, in a running game
        public Opt(string key, string label, bool live, string otherwise, string[] values, string[] names, string hint)
        {
            Key = key; Label = label; Live = live; Otherwise = otherwise; Values = values; Names = names; Hint = hint;
        }
    }

    static class Settings
    {
        public static Opt[] Options(Card card)
        {
            string cardText = card.Gb > 0 ? string.Format("{0}, {1:0.#} GB", card.Name, card.Gb) : "not found";
            return new Opt[] {
                new Opt("resolution", "Resolution", false, "1440",
                    new string[] { "1080", "1440", "3440", "4k" },
                    new string[] { "1080p class: Series S profile (lightest)", "1440p: Series X profile (tested)", "3440x1440 ultrawide: Series X profile (one display)", "4K: Series X profile" },
                    "The console profile the title is told it runs on, and its output size. Series S: the title's own low-resolution scene (1080p output), the lightest on the card's memory; for cards under 12 GB, with DLSS and Frame Generation as on Series X. 1440p on the Series X profile is the tested choice. 3440x1440 ultrawide is the same Series X profile at a wider output, run on one 3440x1440 display with DLSS on. 4K is the profile's stock output (scene 1440p unless DLSS sets it)."),
                new Opt("dlss", "DLSS", false, "balanced",
                    new string[] { "off", "dlaa", "quality", "balanced", "performance" },
                    new string[] { "Off (the title's own upscaling)", "DLAA (scene at full size)", "Quality (scene at 67%)", "Balanced (scene at 58%)", "Performance (scene at 50%)" },
                    "NVIDIA RTX cards, both profiles (on Series S it takes the place of the title's own upscaling to 1080p). Needs the folder of NVIDIA's Streamline SDK (set above; NVIDIA's licence does not let it be shipped here). A smaller scene is less work for the card; where the processor is the limit it changes nothing."),
                new Opt("mfg_unlocker", "MFG Unlocker", false, "0",
                    new string[] { "0", "1" },
                    new string[] { "Off", "On (RTX 20/30, third-party mod)" },
                    "Experimental mod from github.com/dashdogy/MFG-Unlocker. After explicit activation, NightFox selects a DLSS FG mode (2x initially if none was selected), enables DLSS if necessary, and checks the mod before Play. NightFox sets Follow game before each managed launch. Not supported by NVIDIA. No driver files are changed."),
                new Opt("mfg_loader", "MFG loading method", false, "winmm",
                    new string[] { "winmm", "direct" },
                    new string[] { "WinMM proxy (community guide)", "Direct DLL loading (previous method)" },
                    "WinMM: the verified MFG Unlocker is placed as winmm.dll beside an isolated copy of the NightFox engine, as in the community guide and official mod documentation. Only used when DLSS Frame Generation and MFG are enabled. The ordinary launcher and engine folder are left unchanged. Direct uses the previous explicit DLL-loading method. Restart to change the method."),
                new Opt("mfg_game_unlock", "Game FG compatibility unlock", false, "1",
                    new string[] { "0", "1" },
                    new string[] { "Off (real GPU description)", "On before launch (WinMM, experimental)" },
                    "MFG Unlocker v1.7.2's documented Game FG option: Unlock. NightFox writes [Compatibility] GpuNameOverride in RTX40MFG-UI.ini beside the managed WinMM engine before starting it. The game-facing adapter name/device ID can be changed to RTX 4090, not the physical GPU. This is not a feature or output verification. Disable if it interferes with adapter detection. Only available with the optional WinMM mod."),
                new Opt("framegen", "Frame Generation", false, "0",
                    card.Rtx50 || card.LegacyRtx ? new string[] { "0", "1", "3", "4", "5", "6", "fsr", "lossless" } :
                    card.NativeDlssFg ? new string[] { "0", "1", "fsr", "lossless" } : new string[] { "0", "fsr", "lossless" },
                    card.LegacyRtx
                        ? new string[] { "Off", "2x (MFG Unlocker, needs DLSS)", "3x (MFG Unlocker, experimental)", "4x (MFG Unlocker, experimental)", "5x (MFG Unlocker, experimental)", "6x (MFG Unlocker, experimental)", "AMD FSR 3, 2x", "Lossless Scaling (start it yourself)" }
                        : card.Rtx50
                            ? new string[] { "Off", "2x (needs DLSS)", "3x (Multi Frame Generation, untested)", "4x (Multi Frame Generation, untested)", "5x (Multi Frame Generation, untested)", "6x (Multi Frame Generation, untested)", "AMD FSR 3, 2x", "Lossless Scaling (start it yourself)" }
                            : card.NativeDlssFg
                                ? new string[] { "Off", "On (RTX 40 or later, needs DLSS)", "AMD FSR 3, 2x", "Lossless Scaling (start it yourself)" }
                                : new string[] { "Off", "AMD FSR 3, 2x", "Lossless Scaling (start it yourself)" },
                    "DLSS Frame Generation: frames between the title's are made by the card (smoother, not more responsive; best from 30 fps up). Needs DLSS on, hardware-accelerated GPU scheduling in Windows, and full screen (in a window it shows no extra frames). 3x through 6x are available on supported RTX 50 cards and experimental with MFG Unlocker on RTX 20/30; the runtime limits the count to what the driver or mod reports. " +
                    "AMD FSR 3: frames between the title's made in the game from its depth and motion vectors, with the picture without the interface (any card; on the Series X profile it needs DLSS upscaling, and choosing it sets DLSS to Balanced). Needs AMD's FidelityFX files (amd_fidelityfx_loader_dx12.dll and amd_fidelityfx_framegeneration_dx12.dll from AMD's FidelityFX SDK, MIT licence) in a fidelityfx folder beside nightfox-engine.exe. On the development PC: about 27 rendered and 54 shown a second, smoother, but with artefacts where frames differ most at this base rate (rain, hard edges such as binocular and letterbox borders, thin details); with DLSS Quality the whole PC froze after a few minutes of busy play, with Balanced not in 14 minutes. " +
                    "Lossless Scaling: the game is set up for the Lossless Scaling app's frame generation, which you start yourself (LSFG, X2 or Adaptive, then Scale and click the game): borderless full screen, DLSS Frame Generation off, frames shown at the next refresh. It sees the finished picture, so the interface and small bright details can smear, and it shares the card with the game: on the development PC busy scenes fell to 15 rendered and 30 shown a second. This choice sets the game up as in the one session that did not freeze there (a window, DLSS Balanced, 2.5 GB of the card left to the app, our helper threads at normal priority); with DLSS Quality and full screen two sessions froze the whole PC. " +
                    "Experimental: reports of the title stopping at its first loading with DLSS on: with the 60 fps frame rate (RTX 4090, RTX 5070 Ti), and with 30 fps on a PC whose memory for programs (RAM and page file) was nearly used up (RTX 5070, issue #9)."),
                new Opt("display", "Display", false, "fullscreen",
                    new string[] { "fullscreen", "borderless", "windowed" },
                    new string[] { "Fullscreen (borderless, fills the monitor)", "Borderless window", "Window with a title bar (shows fps)" },
                    "How the game's window is shown (the game sets it when it starts). Exclusive fullscreen is not available."),
                new Opt("vram", "VRAM limit", false, "auto",
                    new string[] { "auto", "6", "8", "10", "12", "16", "20", "24" },
                    new string[] { "Auto (what Windows gives; card: " + cardText + ")", "6 GB", "8 GB", "10 GB", "12 GB", "16 GB", "20 GB", "24 GB" },
                    "The most of the card's memory the layer plans with. Auto: the budget Windows reports. A lower limit leaves memory to other programs and keeps a small card from overflowing into the PC's memory (which is slow). The tested setup uses 11.6 GB at 1440p; under 12 GB choose the Series S profile."),
                new Opt("textures", "Texture loading", false, "auto",
                    new string[] { "auto", "sharp", "ondemand" },
                    new string[] { "Auto (all detail)", "All detail loaded (sharp)", "Detail on demand (less VRAM, blurry or missing textures)" },
                    "All detail loaded: every texture level is put on the card. On demand: levels are loaded as they are needed; less memory, but on a full card textures stay blurry or missing (Series S test at 6 GB, 2026-11-28). Auto: all detail on every card."),
                new Opt("water", "Water", false, "light",
                    new string[] { "light", "nopatches" },
                    new string[] { "With its light (dark patches can show)", "No dark patches (darker water, faster)" },
                    "The water's see-through light is made tile by tile by two of the game's programs whose translation for NVIDIA cards leaves some tiles black: dark patches around people and floating objects. Leaving them out removes every patch and about 15 ms of the card's work a frame in water scenes, and the water looks darker and bluer (no teal glow). A real fix of the translation would bring the light back without the patches."),
                new Opt("ambient", "Dark areas", false, "0.8",
                    new string[] { "0.6", "0.8", "1.0", "1.3", "1.6" },
                    new string[] { "Darker (0.6)", "As tested (0.8)", "Brighter (1.0)", "Bright (1.3)", "Brightest (1.6)" },
                    "Ray tracing is off: an estimate stands in for the light that reaches rooms and shadows indirectly. This is the share of that estimate that is used; a higher value lifts dark rooms and shadows."),
                new Opt("fps", "Frame rate", false, "title",
                    new string[] { "title", "40", "60" },
                    new string[] { "30 fps (the title's own)", "40 fps (experimental)", "60 fps (up to 60; uneven in busy scenes)" },
                    "The rate the title is told to run at (its own setting is 30; its frame time, its limiter and its simulation step follow, so the game is not faster, only smoother). The layer needs about 26 ms a frame in gameplay on the tested PC, so 40 is near what it reaches and 60 is not reached yet; frames then come as fast as they are made. Frame Generation doubles what is shown. Experimental: with 60 fps and DLSS two runs stopped where the world first loads (\"Failed to allocate upload buffer\", issue #9); at 30 fps one PC did too, with its memory for programs (RAM and page file) nearly used up."),
                new Opt("profile", "Profile", false, "1",
                    new string[] { "1", "2", "3", "4" },
                    new string[] { "Profile 1 (the saves so far)", "Profile 2", "Profile 3", "Profile 4" },
                    "Separate players on one PC: each profile has its own saves and game settings (a data folder of its own under %LOCALAPPDATA%\\NightFox), and its own name in the game (Player, Player 2, ...). Profile 1 is the folder every earlier version used."),
                new Opt("priority", "Process priority", true, "normal",
                    new string[] { "normal", "above", "high" },
                    new string[] { "Normal", "Above normal", "High" },
                    "The priority Windows gives the game's process. Changes at once. Higher can steady frame times when other programs are busy."),
                new Opt("build", "Layer build", false, "release",
                    new string[] { "release", "diag" },
                    new string[] { "Release", "Diagnostics (slower; F2 saves the frame)" },
                    "Diagnostics: for finding faults. Needs nightfox-engine-diag.exe beside the launcher (built from the source with the diagnostics feature; not in the release). While playing, F2 saves the frame being drawn, with everything needed to look at it later, under %LOCALAPPDATA%\\NightFox\\captures (several GB each)."),
                new Opt("log", "Log", false, "full",
                    new string[] { "full", "warn" },
                    new string[] { "Full (for bug reports)", "Warnings only" },
                    "What a run writes to its log file (about 50 MB an hour when full; the last 8 logs are kept)."),
            };
        }

        // The switch set tested on an RTX 4070 SUPER (see scripts\play-nightfox.ps1 for what each is).
        static readonly string[] Base = {
            "VICTORY_THIN=1", "VICTORY_JOIN_PARTS=8", "VICTORY_RELAY=2", "VICTORY_RELAY_COPY=1", "VICTORY_WIDE_BACK=1",
            "VICTORY_CARD_REHASH_RUNS=1", "VICTORY_JOIN_COPIES=1", "VICTORY_CARD_STEPS=2", "VICTORY_CARD_AWAKE=1",
            "VICTORY_CARD_BUFFERS_MIN_KB=64", "VICTORY_INDIRECT_WINDOW=1", "VICTORY_INDIRECT_BATCH=2", "VICTORY_UPLOAD_AHEAD=1",
            "VICTORY_SHOW_AFTER=1", "VICTORY_MAP_THREADS=1", "VICTORY_WC_NO_BACK=1", "VICTORY_WC_NO_BACK_MIN_KB=1024",
            "VICTORY_SOFT_VIEWS=copies", "VICTORY_TEXTURE_POOL=1", "VICTORY_RIPE_BLOCKS=0", "VICTORY_TEXTURE_NO_WAIT=1",
            "VICTORY_TEXTURE_CATCHUP=0", "VICTORY_TEXTURE_STAGE_MS=16", "VICTORY_LEVELS_ON_DEMAND=0", "VICTORY_PRELUDE_UPLOADS=1",
            "VICTORY_SHOW_NEW_LATER=1", "VICTORY_POOL_SMALL=0", "VICTORY_TABLED_REREAD=1", "VICTORY_QUEUE_HOST_TEXTURES=0",
            // A frame's texture passes within 8 ms together; helpers woken at each submission's start (PR #13).
            "VICTORY_TEXSPK_PASS_MS=8", "VICTORY_PASSES_HOT=1",
            // Submissions prepared while the one before is sent, the write watch asked beside the first steps,
            // card steps' slots on the sender (v0.8.2; measured with DLSS Balanced and 60 fps on an RTX 4070 SUPER).
            "VICTORY_SUBMIT_SPLIT=1", "VICTORY_ASK_FIRST=1", "VICTORY_OFF_LINE=1",
            // Write faults open guarded blocks without the guards' lock (issue #8): the title's threads
            // waited 13-17 ms a frame for it; frame time 2-3 % lower (runs mem5/mem6).
            "VICTORY_FAULT_UNLOCKED=1",
            // Stores of the title's into guarded memory done beside the guard, and blocks written again and again
            // left open for 50 ms (session opt1, 2026-11-28, 34 A/B phases: waits for the guards 8.7 -> 2.5 ms a
            // frame, changes of protection 14.3 -> 8.7 ms; on in every short launch after it, no fault seen).
            "VICTORY_STORE_BESIDE=1", "VICTORY_GUARD_HOT=50",
            "VICTORY_HEAP_SYNC_FIRST=1", "VICTORY_SYNC_IN_PLACE=1", "VICTORY_SPANS_QUICK=1", "VICTORY_SYNC_FINE=1",
            "VICTORY_HEAP_SYNC_AT_SUBMIT=1", "VICTORY_HELPER_PRIORITY=1", "VICTORY_AMBIENT=0.8", "VICTORY_AMBIENT_AIR=1.5",
            "VICTORY_AMBIENT_SPECULAR=1", "VICTORY_EARLY_DEPTH=1", "VICTORY_LEAVE_OUT=02384a60fda6f2d0,731a39171b568298",
            "VICTORY_PIPELINE_BOOK=1",
        };

        // Switches that do not change a shader's translation: left out of the stamp that decides
        // whether the shaders are gone through again.
        public static readonly string[] NotOfShaders = {
            "VICTORY_DLSS", "VICTORY_DLSS_MODE", "VICTORY_DLSS_PRESET", "VICTORY_FRAMEGEN", "VICTORY_STREAMLINE_DIR", "VICTORY_VRAM_BUDGET_MB",
            "VICTORY_FRAME_INTERVAL_MS", "VICTORY_RECORD", "VICTORY_LOG", "VICTORY_GAME_DIR", "VICTORY_LEVELS_ON_DEMAND", "VICTORY_RIPE_BLOCKS",
            "VICTORY_AMBIENT", "VICTORY_AMBIENT_AIR", "VICTORY_AMBIENT_SPECULAR", "VICTORY_BVH_BUILDER", "VICTORY_DISPLAY", "VICTORY_LAUNCHER_KEYS", "VICTORY_CONTROLS_FILE",
            "VICTORY_MFG_UNLOCKER", "VICTORY_PLACED_ORDER", "VICTORY_FRAMEGEN_FRAMES", "VICTORY_DATA_DIR", "VICTORY_GAMERTAG", "VICTORY_TEARING", "VICTORY_FSR_FRAMEGEN", "VICTORY_LEAVE_OUT", "VICTORY_HELPER_PRIORITY", "VICTORY_FG_RECT", "VICTORY_FG_BARS_CLEAR", "VICTORY_BCPACK_SAMPLES",
        };

        public static bool SeriesS(Store s) { return s.Get("resolution", "1440") == "1080"; }

        public static readonly string CaptureDir = Path.Combine(Store.Dir, "captures");

        public static bool DiagThere() { return File.Exists(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "nightfox-engine-diag.exe")); }

        public static bool Diag(Store s) { return s.Get("build", "release") == "diag" && DiagThere(); }

        public static string StreamlineDir(Store s)
        {
            string dir = s.Get("streamline_dir", "");
            return dir.Length > 0 && File.Exists(Path.Combine(dir, "sl.interposer.dll")) ? dir : "";
        }

        // Where the layer keeps its caches unless told otherwise (victory-core's default).
        public static readonly string DefaultCacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NightFox", "cache");

        // The cache folder chosen in the launcher, if it is still there ("": the default).
        public static string CacheDir(Store s)
        {
            string dir = s.Get("cache_dir", "");
            return dir.Length > 0 && Directory.Exists(dir) ? dir : "";
        }

        public static bool DlssUsable(Store s, Card card)
        {
            return StreamlineDir(s).Length > 0 && (card.Rtx || string.IsNullOrEmpty(card.Name));
        }

        // This is a saved request, not a guarantee of working MFG. The
        // caller must obtain explicit consent before enabling third-party code.
        public static void ConfigureMfgProfile(Store s, Card card, bool recommended)
        {
            if (!card.LegacyRtx) throw new InvalidOperationException("MFG Unlocker is only offered on recognized GeForce RTX 20/30.");
            s.Set("mfg_unlocker", "1");
            if (!IsDlssFg(s.Get("framegen", "0"))) s.Set("framegen", "1");
            if (s.Get("dlss", "balanced") == "off") s.Set("dlss", "balanced");
            if (recommended)
            {
                s.Set("mfg_loader", "winmm");
                s.Set("mfg_game_unlock", "1");
                s.Set("display", "fullscreen");
                if (card.Gb > 0 && card.Gb < 10) s.Set("resolution", "1080");
                s.Set("dlss", "balanced");
            }
        }

        public static bool GameFgUnlock(Store s, Card card)
        {
            return card.LegacyRtx && s.Get("mfg_unlocker", "0") == "1" &&
                s.Get("mfg_loader", "winmm") == "winmm" && s.Get("mfg_game_unlock", "1") == "1";
        }

        public static string MissingDlssPlugin(Dictionary<string, string> env)
        {
            string dir;
            if (!env.TryGetValue("VICTORY_STREAMLINE_DIR", out dir) || string.IsNullOrWhiteSpace(dir)) return "Streamline folder not set";
            try
            {
                foreach (string file in new string[] { "sl.interposer.dll", "sl.common.dll", "sl.dlss.dll" })
                    if (!File.Exists(Path.Combine(dir, file))) return file;
                return null;
            }
            catch (Exception ex) { return "Invalid Streamline folder: " + ex.Message; }
        }

        // One definition of the DLSS FG choices, shared by environment and menu.
        public static bool IsDlssFg(string value)
        {
            return value == "1" || value == "3" || value == "4" || value == "5" || value == "6";
        }

        public static bool On(Dictionary<string, string> env, string key)
        {
            string value;
            return env.TryGetValue(key, out value) && value != null && value.Trim() == "1";
        }

        public static bool NeedsMfg(Dictionary<string, string> env)
        {
            return On(env, "VICTORY_MFG_UNLOCKER") && On(env, "VICTORY_DLSS")
                && On(env, "VICTORY_FRAMEGEN") && !On(env, "VICTORY_FSR_FRAMEGEN")
                && (On(env, "VICTORY_THIN") || On(env, "VICTORY_ASYNC_SUBMIT"));
        }

        // Called only after DLSS has been selected and its SDK folder is available.
        public static void SetDlssFg(Dictionary<string, string> env, Card card, string fg, bool mfg)
        {
            bool legacyMod = mfg && card.LegacyRtx;
            bool nativeTwo = fg == "1" && card.NativeDlssFg;
            if (IsDlssFg(fg) && (legacyMod || card.Rtx50 || nativeTwo))
            {
                env["VICTORY_FRAMEGEN"] = "1";
                env["VICTORY_FRAMEGEN_FRAMES"] = fg == "1" ? "2" : fg;
            }
        }

        // Check the effective folder, including an advanced override, before installing.
        public static string MissingMfgPlugin(Dictionary<string, string> env)
        {
            string dir;
            if (!env.TryGetValue("VICTORY_STREAMLINE_DIR", out dir) || string.IsNullOrWhiteSpace(dir)) return "Streamline folder not set";
            try
            {
                foreach (string file in new string[] { "sl.interposer.dll", "sl.common.dll", "sl.dlss.dll", "sl.dlss_g.dll", "sl.reflex.dll", "sl.pcl.dll" })
                    if (!File.Exists(Path.Combine(dir, file))) return file;
                return null;
            }
            catch (ArgumentException) { return "Invalid Streamline folder"; }
            catch (NotSupportedException) { return "Invalid Streamline folder"; }
            catch (PathTooLongException) { return "Streamline folder path too long"; }
        }

        // Return a precise reason instead of quietly starting without a
        // requested DLSS multiplier. This checks the effective launch switches,
        // including advanced overrides, and does not change saved preferences.
        public static string FrameGenerationProblem(Store s, Card card, Dictionary<string, string> env)
        {
            bool selected = IsDlssFg(s.Get("framegen", "0"));
            bool dlssFg = On(env, "VICTORY_FRAMEGEN");
            bool fsr = On(env, "VICTORY_FSR_FRAMEGEN");
            bool mod = On(env, "VICTORY_MFG_UNLOCKER");
            if (selected && !dlssFg)
            {
                if (!card.LegacyRtx && !card.NativeDlssFg)
                    return "DLSS Frame Generation ist auf der erkannten GPU nicht verfügbar. Wähle Aus oder eine Alternative.";
                if (!On(env, "VICTORY_DLSS"))
                    return "DLSS Frame Generation ist ausgewählt, aber DLSS oder Streamline fehlt. Prüfe Grafik und Einrichtung.";
                if (card.LegacyRtx && !mod)
                    return "DLSS Frame Generation auf RTX 20/30 benötigt den aktivierten MFG Unlocker.";
                return "Die gespeicherte Frame Generation wird durch die aktuellen Einstellungen oder erweiterten Schalter deaktiviert.";
            }
            if (!dlssFg) return null;
            if (!card.LegacyRtx && !card.NativeDlssFg)
                return "DLSS Frame Generation ist auf der erkannten GPU nicht verfügbar.";
            if (!On(env, "VICTORY_DLSS"))
                return "DLSS Frame Generation benötigt aktives DLSS.";
            if (mod && fsr)
                return "MFG und FSR 3 dürfen nicht gleichzeitig angefordert werden. Prüfe erweiterte Engine-Optionen.";
            if (mod && !card.LegacyRtx)
                return "Der optionale MFG Unlocker ist nur für erkannte GeForce RTX 20/30 vorgesehen.";
            if (!mod && !card.NativeDlssFg && card.LegacyRtx)
                return "DLSS Frame Generation auf RTX 20/30 benötigt den aktivierten MFG Unlocker.";
            if (selected && !On(env, "VICTORY_DLSS"))
                return "Schalte DLSS ein, bevor du den ausgewählten DLSS-Multiplikator verwendest.";
            string frames;
            int multiplier = 2;
            if (env.TryGetValue("VICTORY_FRAMEGEN_FRAMES", out frames) &&
                (!int.TryParse(frames.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out multiplier) || multiplier < 2 || multiplier > 6))
                return "Der Frame-Generation-Multiplikator muss eine ganze Zahl zwischen 2 und 6 sein.";
            if (card.ConsumerRtxSeries == 40 && multiplier > 2)
                return "Für RTX 40 ist im Launcher natives 2x vorgesehen. Prüfe den Multiplikator in den erweiterten Optionen.";
            if (mod)
            {
                if (!NeedsMfg(env))
                    return "MFG benötigt DLSS, DLSS Frame Generation und geordnete Submissions (THIN oder ASYNC_SUBMIT).";
                if (On(env, "VICTORY_STREAMLINE_PRESENT"))
                    return "STREAMLINE_PRESENT ist mit dem strikten MFG-Test nicht kombinierbar.";
                string missing = MissingMfgPlugin(env);
                if (missing != null) return "MFG benötigt das vollständige Streamline SDK. Fehlt: " + missing;
            }
            return null;
        }

        public static Dictionary<string, string> Environment_(Store s, Card card, bool writeControls = true)
        {
            Dictionary<string, string> env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string kv in Base) { int eq = kv.IndexOf('='); env[kv.Substring(0, eq)] = kv.Substring(eq + 1); }
            string res = s.Get("resolution", "1440");
            if (res == "3440") env["VICTORY_NATIVE_ULTRAWIDE"] = "1";
            else if (res == "1440") env["VICTORY_NATIVE_1440P"] = "1";
            bool mfg = card.LegacyRtx && s.Get("mfg_unlocker", "0") == "1";
            if (mfg) env["VICTORY_MFG_UNLOCKER"] = "1";
            string dlss = s.Get("dlss", "balanced");
            if (dlss != "off" && DlssUsable(s, card))
            {
                env["VICTORY_DLSS"] = "1";
                env["VICTORY_DLSS_MODE"] = dlss;
                env["VICTORY_STREAMLINE_DIR"] = StreamlineDir(s);
                string fg = s.Get("framegen", "0");
                SetDlssFg(env, card, fg, mfg);
            }
            double limit;
            if (double.TryParse(s.Get("vram", "auto"), out limit)) env["VICTORY_VRAM_BUDGET_MB"] = ((int)(limit * 1024)).ToString();
            string textures = s.Get("textures", "auto");
            // (auto was "on demand under 11 GB" until 2026-11-28: on a 6 GB card it left a first scene's textures and
            // models missing, ~19,600 waiting; off, as the layer's default, they load)
            if (textures == "ondemand") env["VICTORY_LEVELS_ON_DEMAND"] = "1";
            env["VICTORY_AMBIENT"] = s.Get("ambient", "0.8");
            env["VICTORY_DISPLAY"] = s.Get("display", "fullscreen");
            // Water without its tiled light (the two programs that leave black tiles on NVIDIA).
            if (s.Get("water", "light") == "nopatches") env["VICTORY_LEAVE_OUT"] = env["VICTORY_LEAVE_OUT"] + ",5dc3b25986622949,6f225b641c5b0708";
            // Lossless Scaling (an app the player starts): DLSS Frame Generation off (the DLSS block above sets it only
            // for 1, 3 and 4), borderless full screen, and frames shown at the next refresh, so its capture of the
            // window gets whole frames.
            // AMD FSR 3 frame generation (the layer checks AMD's signatures; without the files it stays off and says so).
            if (s.Get("framegen", "0") == "fsr")
            {
                env["VICTORY_FSR_FRAMEGEN"] = "1";
                // Generation kept inside the picture, the letterbox and binocular bars cleared (VIctory-NVIDIA 12e9a1c9).
                env["VICTORY_FG_RECT"] = "auto";
                env["VICTORY_FG_BARS_CLEAR"] = "1";
            }
            if (s.Get("framegen", "0") == "lossless")
            {
                // As in the one Lossless Scaling session that did not freeze the development PC (2026-11-30): a window
                // (the app scales it), our helper threads at normal priority, frames at the next refresh, and 2.5 GB of
                // the card left to the app when the card's memory is set to automatic.
                env["VICTORY_DISPLAY"] = "windowed";
                env["VICTORY_TEARING"] = "0";
                env["VICTORY_HELPER_PRIORITY"] = "0";
                if (!env.ContainsKey("VICTORY_VRAM_BUDGET_MB") && card.Gb > 4) env["VICTORY_VRAM_BUDGET_MB"] = ((int)((card.Gb - 2.5) * 1024)).ToString();
            }
            env["VICTORY_LAUNCHER_KEYS"] = "1";
            if (writeControls && !File.Exists(ControlSet.FilePath)) ControlSet.Load().Save();
            env["VICTORY_CONTROLS_FILE"] = ControlSet.FilePath;
            if (CacheDir(s).Length > 0) env["VICTORY_CACHE_DIR"] = CacheDir(s);
            string fps = s.Get("fps", "title");
            if (fps == "40") env["VICTORY_FRAME_INTERVAL_MS"] = "25";
            else if (fps == "60") env["VICTORY_FRAME_INTERVAL_MS"] = "16.667";
            // Profiles 2-4: saves and settings in a data folder of their own (issue #11).
            string profile = s.Get("profile", "1");
            if (profile == "2" || profile == "3" || profile == "4")
            {
                env["VICTORY_DATA_DIR"] = Store.ExistingSavePath("data-profile" + profile);
                env["VICTORY_GAMERTAG"] = "Player " + profile;
            }
            env["VICTORY_LOG"] = s.Get("log", "full") == "warn" ? "warn" : "info";
            if (Diag(s)) env["VICTORY_RECORD"] = CaptureDir;
            foreach (string raw in s.Get("extra", "").Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0 || line.StartsWith("#")) continue;
                string name = line.Substring(0, eq).Trim();
                if (name.StartsWith("NIGHTFOX_", StringComparison.OrdinalIgnoreCase)) name = "VICTORY_" + name.Substring(9);
                else if (!name.StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase)) name = "VICTORY_" + name;
                env[name.ToUpperInvariant()] = line.Substring(eq + 1).Trim();
            }
            // This flag is owned by the managed proxy launcher, not advanced
            // user switches. It is assigned only after the verified copy exists.
            env.Remove("VICTORY_MFG_WINMM_PROXY");
            return env;
        }

        // The title's executable in a folder (or one folder below it); null: none or several.
        public static string FindExecutable(string folder)
        {
            try
            {
                string found = OneExecutable(folder);
                if (found != null) return found;
                foreach (string sub in Directory.GetDirectories(folder))
                {
                    found = OneExecutable(sub);
                    if (found != null) return found;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        static string OneExecutable(string folder)
        {
            string[] exes;
            try { exes = Directory.GetFiles(folder, "*.exe"); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            if (exes.Length == 1) return exes[0];
            string game = null;
            int games = 0;
            foreach (string e in exes)
                if (Path.GetFileName(e).StartsWith("game", StringComparison.OrdinalIgnoreCase)) { game = e; games++; }
            return games == 1 ? game : null;
        }
    }

    // The "Recommended settings" button: looks at the graphics card (model, memory), the monitor (pixels, refresh
    // rate), the RAM, the processor's threads and Windows' GPU scheduling, and picks the lists' values for the
    // highest frame rate that keeps the picture. Measured on one PC only (RTX 4070 SUPER 12 GB, 1440p, 32 GB,
    // 16 threads): what is chosen for other hardware follows the rules below, not tests, and the window says so.
    static class Recommended
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            public short SpecVersion, DriverVersion, Size, DriverExtra;
            public int Fields, PositionX, PositionY, DisplayOrientation, DisplayFixedOutput;
            public short Color, Duplex, YResolution, TTOption, Collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
            public short LogPixels;
            public int BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency;
            public int ICMMethod, ICMIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string device, int mode, ref DevMode dm);

        // The primary monitor's mode in real pixels (whatever Windows' scaling is) and its refresh rate; zeros: not known.
        public static void Monitor(out int width, out int height, out int hz)
        {
            width = height = hz = 0;
            try
            {
                DevMode dm = new DevMode();
                dm.Size = (short)Marshal.SizeOf(typeof(DevMode));
                if (EnumDisplaySettingsW(null, -1, ref dm)) { width = dm.PelsWidth; height = dm.PelsHeight; hz = dm.DisplayFrequency; }
            }
            catch (Exception) { }
        }

        // 20, 30, 40, 50 for a GeForce RTX card of that series; 0: another card.
        static int RtxSeries(Card card)
        {
            return card.ConsumerRtxSeries;
        }

        // Windows' hardware-accelerated GPU scheduling, which DLSS Frame Generation needs: 1 on, 0 off, -1 not known.
        public static int GpuScheduling()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers"))
                {
                    object v = k == null ? null : k.GetValue("HwSchMode");
                    if (v == null) return -1;
                    int mode = Convert.ToInt32(v);
                    return mode == 2 ? 1 : mode == 1 ? 0 : -1;
                }
            }
            catch (Exception) { return -1; }
        }

        // What was found, the values to set (list key, value) in the lists' order, and what the user should know.
        public static List<KeyValuePair<string, string>> For(Store store, Card card, out string found, List<string> notes)
        {
            int width, height, hz;
            Monitor(out width, out height, out hz);
            double ram = MemoryCheck.RamGb();
            int threads = Environment.ProcessorCount;
            found = string.Format("Graphics card: {0}\nMonitor: {1}\nRAM: {2}\nProcessor: {3} threads",
                card.Gb > 0 ? string.Format("{0}, {1:0.#} GB", card.Name, card.Gb) : "not found",
                width > 0 ? string.Format("{0} x {1}{2}", width, height, hz > 1 ? ", " + hz + " Hz" : "") : "not found",
                // (Windows reports a little less than is installed: 31.2 of 32 GB.)
                ram > 0 ? string.Format("{0:0} GB", Math.Ceiling(ram)) : "not found",
                threads);
            List<KeyValuePair<string, string>> picks = new List<KeyValuePair<string, string>>();
            // The console profile and the output: by the card's memory, then by the monitor (v0.8.2 tiers; measured on a
            // 12 GB card only, the others follow from memory use: the Series X profile takes about 11.6 GB at 1440p).
            string res = store.Get("resolution", "1440");
            if (card.Gb <= 0) notes.Add("No graphics card was found: the resolution is left as it is.");
            else if (card.Gb < 10)
            {
                res = "1080";
                notes.Add(string.Format("{0:0} GB of card memory: the Series S profile (1080p inside), the lightest on memory. Close other programs that use the graphics card.", card.Gb));
            }
            else if (card.Gb >= 15.5 && height >= 2160)
            {
                res = "4k";
                notes.Add("4K monitor and 16 GB or more of card memory: 4K output. Not tested on the development PC, which has a 1440p monitor.");
            }
            else
            {
                res = "1440";
                if (height > 0 && height < 1440) notes.Add(string.Format("The monitor is {0} x {1}: the 1440p picture is scaled to it.", width, height));
                else if (height >= 2160) notes.Add("4K monitor, but under 16 GB of card memory: 1440p, scaled to the monitor.");
            }
            picks.Add(new KeyValuePair<string, string>("resolution", res));
            // DLSS: the scene's size. The processor is the limit on the tested PC, so the sharper modes cost little.
            bool usable = Settings.DlssUsable(store, card);
            int series = RtxSeries(card);
            bool generate = false;
            if (usable)
            {
                // Under 10 GB: Performance (memory); 10 to 19 GB: Balanced (4K: Performance); 20 GB and more: Quality (4K: Balanced).
                string mode = card.Gb > 0 && card.Gb < 10 ? "performance"
                    : card.Gb >= 19.5 ? (res == "4k" ? "balanced" : "quality")
                    : res == "4k" ? "performance" : "balanced";
                picks.Add(new KeyValuePair<string, string>("dlss", mode));
                // Frame Generation: left off. On the tested PC (2026-11-29) it held the title at 14 fps (the present
                // call blocked about 67 ms a frame), cost 1.4 GB of card memory and smeared the interface when
                // the picture without it was missing.
                if (series >= 40)
                    notes.Add("Frame Generation is left off: on the tested PC it dropped the game to 14 fps and smeared the interface. It can still be turned on by hand.");
                // Do not undo a user's explicitly saved MFG multiplier.
                string savedFg = store.Get("framegen", "0");
                if (card.LegacyRtx && store.Get("mfg_unlocker", "0") == "1" && Settings.IsDlssFg(savedFg))
                {
                    picks.Add(new KeyValuePair<string, string>("framegen", savedFg));
                    notes.Add("Your explicitly enabled experimental MFG multiplier is retained.");
                }
                else picks.Add(new KeyValuePair<string, string>("framegen", generate ? "1" : "0"));
            }
            else if (card.Nvidia && series >= 20 && Settings.StreamlineDir(store).Length == 0)
                notes.Add("DLSS is not set up: choose the Streamline folder above, then press this button again.");
            // 60: the title's limit lifted. On the tested PC (2026-11-30, 300 s from the bench save) gameplay went from
            // 30.0 to 38.8 fps median (never under 33.5 there), busy scenes from 30.0 to 31.7, the picture the same.
            // The two stops with 60 (issue #9) were PCs short of memory for programs: 60 only with 30 GB of RAM or
            // more and 12 processor threads or more.
            // v0.8.2 (user's choice, 2026-11-30): a steady 30 is recommended for everyone; 60 raises light scenes
            // only and makes the rate swing between them and busy ones.
            picks.Add(new KeyValuePair<string, string>("fps", "title"));
            if (ram >= 30 && threads >= 12) notes.Add("Frame rate 30, steady. 60 can be chosen by hand: more frames in light scenes (about 39 fps tested), busy city scenes stay near 20-30, so the rate swings.");
            else notes.Add("Frame rate 30, steady (60 also needs 30 GB of RAM and 12 processor threads or more).");
            picks.Add(new KeyValuePair<string, string>("vram", "auto"));
            picks.Add(new KeyValuePair<string, string>("textures", "auto"));
            picks.Add(new KeyValuePair<string, string>("ambient", "0.8"));
            // v0.8.2 fixed the water's dark blocks: its lighting is on again for everyone.
            picks.Add(new KeyValuePair<string, string>("water", "light"));
            if (card.Amd) notes.Add("AMD card: no DLSS; the game's own FidelityFX upscaling is used. AMD FSR 3 frame generation can be turned on by hand (smoother, some artefacts in rain and on edges).");
            if (generate) notes.Add("Frame rate 30 with Frame Generation: 60 frames a second are shown.");
            if (ram > 0 && ram < 30) notes.Add(string.Format("{0:0} GB of RAM: the tested PC has 32 GB, and the game uses about 48 GB of memory in all. The page file must cover the rest (Play warns when it cannot).", ram));
            if (threads < 12) notes.Add(string.Format("{0} processor threads (tested: 16): the processor is the limit in busy scenes, expect under 30 fps there.", threads));
            return picks;
        }

        // Shows what was found and what would change, and sets it if the user agrees. Whether anything was set.
        // `quiet`: nothing is shown when the settings are the recommended ones already (the first start's look).
        public static bool Ask(IWin32Window owner, Store store, Card card, bool quiet)
        {
            string found;
            List<string> notes = new List<string>();
            List<KeyValuePair<string, string>> picks = For(store, card, out found, notes);
            Opt[] options = Settings.Options(card);
            StringBuilder text = new StringBuilder();
            text.Append("Found on this PC\n").Append(found).Append("\n\nRecommended\n");
            int changes = 0;
            foreach (KeyValuePair<string, string> pick in picks)
            {
                Opt o = Array.Find(options, delegate(Opt x) { return x.Key == pick.Key; });
                if (o == null) continue;
                int to = Array.IndexOf(o.Values, pick.Value), from = Array.IndexOf(o.Values, store.Get(o.Key, o.Otherwise));
                if (to < 0) continue;
                text.Append(o.Label).Append(": ").Append(o.Names[to]);
                if (from != to) { changes++; text.Append("   (now: ").Append(from < 0 ? "?" : o.Names[from]).Append(")"); }
                text.Append("\n");
            }
            if (notes.Count > 0)
            {
                text.Append("\nNotes\n");
                foreach (string note in notes) text.Append("- ").Append(note).Append("\n");
            }
            text.Append("\nMeasured on one PC (RTX 4070 SUPER 12 GB, 1440p). For other hardware these are rules, not test results.");
            if (changes == 0)
            {
                if (quiet) return false;
                MessageBox.Show(owner, text + "\n\nThe settings are these already.", "Recommended settings", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            if (MessageBox.Show(owner, text + string.Format("\n\nSet {0}?", changes == 1 ? "this 1 setting" : "these " + changes + " settings"),
                    "Recommended settings", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return false;
            foreach (KeyValuePair<string, string> pick in picks) store.Set(pick.Key, pick.Value);
            store.Save();
            return true;
        }
    }

    // Display scaling (issue #38). The forms are laid out by hand in pixels of a 96-DPI screen, while their
    // fonts, given in points, grow with the display's scaling; at 150 % the text no longer fitted its places.
    // Each form's finished layout is scaled once by the display's DPI before it is shown (WinForms' own
    // automatic scaling is off, so nothing is scaled twice). NIGHTFOX_TEST_DPI=<dpi> lays the windows out as
    // at that DPI on any screen (fonts made bigger to match), to check them without changing Windows.
    static class Scaling
    {
        static readonly float screen = ScreenDpi();
        public static readonly float Dpi = TestDpi() > 0 ? TestDpi() : screen;

        static float ScreenDpi()
        {
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX > 0 ? g.DpiX : 96f; }
            catch (Exception) { return 96f; }
        }

        static float TestDpi()
        {
            float v;
            string t = Environment.GetEnvironmentVariable("NIGHTFOX_TEST_DPI");
            return t != null && float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 72f && v <= 480f ? v : 0f;
        }

        // A font of `points` as it looks at Dpi (the screen's own unless testing).
        public static Font Font(string name, float points)
        {
            return new Font(name, points * Dpi / screen);
        }

        public static void Fit(Form f)
        {
            float k = Dpi / 96f;
            Point at = f.Location;
            Size before = f.ClientSize;
            if (Math.Abs(k - 1f) >= 0.01f) f.Scale(new SizeF(k, k));
            f.Location = at;
            // Windows keeps a window within the screen: what does not fit is reached by scrolling.
            Size full = new Size((int)Math.Round(before.Width * k), (int)Math.Round(before.Height * k));
            Rectangle work = Screen.FromPoint(at).WorkingArea;
            int chromeW = f.Width - f.ClientSize.Width, chromeH = f.Height - f.ClientSize.Height;
            if (full.Width + chromeW > work.Width || full.Height + chromeH > work.Height)
            {
                f.Size = new Size(Math.Min(full.Width + chromeW, work.Width), Math.Min(full.Height + chromeH, work.Height));
                f.AutoScroll = true;
                f.AutoScrollMinSize = full;
            }
        }
    }

    class ScaledForm : Form
    {
        bool fitted;

        protected override void OnLoad(EventArgs e)
        {
            if (!fitted)
            {
                fitted = true;
                try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
                Scaling.Fit(this);
            }
            base.OnLoad(e);
        }
    }

    // Native WinForms controls remain keyboard accessible and use the same event handlers.
    // Custom paint changes appearance only; no graphics/rendering switches are changed.
    class NightButton : Button
    {
        readonly bool accent;
        bool hover;
        public bool Selected { get; set; }
        public bool LeftAligned { get; set; }
        public NightButton(bool accent)
        {
            this.accent = accent;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            MouseEnter += delegate { hover = true; Invalidate(); };
            MouseLeave += delegate { hover = false; Invalidate(); };
            GotFocus += delegate { Invalidate(); };
            LostFocus += delegate { Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            using (GraphicsPath path = Theme.Rounded(r, 8))
            using (LinearGradientBrush brush = new LinearGradientBrush(r,
                !Enabled ? Theme.Panel : accent ? Color.FromArgb(56, 71, 186) : Selected ? Theme.Selected : hover ? Theme.Hover : Theme.Panel,
                !Enabled ? Theme.Panel : accent ? Color.FromArgb(112, 47, 184) : Selected ? Theme.Selected : hover ? Theme.Hover : Theme.Panel,
                LinearGradientMode.Horizontal))
            using (Pen edge = new Pen(accent || Selected ? Theme.Accent : Theme.Border))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(edge, path);
            }
            int inset = Math.Min(LayoutUnits.Px(12), Math.Max(0, (ClientSize.Width - 1) / 2));
            Rectangle text = Rectangle.Inflate(ClientRectangle, -inset, 0);
            TextRenderer.DrawText(e.Graphics, Text, Font, text,
                Enabled ? Theme.Text : Theme.Dim,
                (LeftAligned ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(r, -4, -4));
        }
    }

    static class Theme
    {
        public static readonly Color Back = Color.FromArgb(14, 15, 27);
        public static readonly Color Panel = Color.FromArgb(26, 28, 45);
        public static readonly Color Hover = Color.FromArgb(39, 39, 66);
        public static readonly Color Selected = Color.FromArgb(52, 41, 83);
        public static readonly Color Border = Color.FromArgb(58, 59, 82);
        public static readonly Color Text = Color.FromArgb(245, 242, 255);
        public static readonly Color Dim = Color.FromArgb(172, 175, 206);
        public static readonly Color Accent = Color.FromArgb(181, 139, 255);
        public static readonly Color Good = Color.FromArgb(114, 226, 173);
        public static readonly Font Body = Scaling.Font("Segoe UI", 10f);
        public static readonly Font Small = Scaling.Font("Segoe UI", 9f);
        public static readonly Font Head = Scaling.Font("Segoe UI Semibold", 20f);
        public static readonly Font Section = Scaling.Font("Segoe UI Semibold", 16f);
        public static readonly Font Strong = Scaling.Font("Segoe UI Semibold", 10.5f);

        public static GraphicsPath Rounded(Rectangle r, int radius)
        {
            int d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static Button Button(string text, bool accent)
        {
            Button b = new NightButton(accent);
            b.Text = text; b.AccessibleName = text;
            b.BackColor = Panel; b.ForeColor = Text;
            b.Font = accent ? Scaling.Font("Segoe UI Semibold", 11f) : Body;
            b.Height = 34;
            return b;
        }

        public static Label Label(string text, Font font, Color color)
        {
            Label l = new Label();
            l.Text = text; l.Font = font; l.ForeColor = color; l.BackColor = Color.Transparent; l.AutoSize = true;
            return l;
        }

        public static PictureBox Mark(int size, bool wordmark = false)
        {
            PictureBox box = new PictureBox();
            box.Size = new Size(size, size);
            box.SizeMode = PictureBoxSizeMode.Zoom;
            box.BackColor = Color.Transparent;
            box.AccessibleName = "NightFox logo";
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(wordmark ? "NightFox.Logo" : "NightFox.Icon"))
                    if (stream != null)
                        using (Image image = Image.FromStream(stream)) box.Image = new Bitmap(image);
            }
            catch (Exception) { }
            box.Disposed += delegate { if (box.Image != null) box.Image.Dispose(); };
            return box;
        }

        public static void About(Form owner)
        {
            using (Form dialog = new ScaledForm())
            {
                dialog.Text = "About NightFox";
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false; dialog.MinimizeBox = false;
                dialog.BackColor = Back; dialog.ForeColor = Text;
                dialog.AutoScaleMode = AutoScaleMode.None;
                dialog.ClientSize = new Size(480, 226);
                PictureBox mark = Mark(128, true); mark.Location = new Point(18, 18);
                Label title = Label("NightFox", Head, Text); title.Location = new Point(160, 20);
                Label version = Label(Application.ProductVersion, Body, Accent); version.Location = new Point(162, 57);
                Label info = Label("Independent Foxhound fork\nMaintained by thelittlespace\nGPL-3.0-or-later\nNot affiliated with Mozilla.", Small, Dim);
                info.Location = new Point(162, 86);
                Button repo = Button("GitHub repository", false);
                repo.Location = new Point(18, 174); repo.Width = 210;
                repo.Click += delegate { try { Process.Start("https://github.com/thelittlespace/NightFox"); } catch (Exception) { } };
                Button close = Button("Close", true);
                close.Location = new Point(342, 174); close.Width = 120;
                close.Click += delegate { dialog.Close(); };
                dialog.AcceptButton = close; dialog.CancelButton = close;
                dialog.Controls.AddRange(new Control[] { mark, title, version, info, repo, close });
                dialog.ShowDialog(owner);
            }
        }

        public static Panel Banner(string title, string subtitle, string detail, int width)
        {
            Panel p = new Panel();
            p.Size = new Size(width, 92);
            p.BackColor = Panel;
            p.Paint += delegate(object sender, PaintEventArgs e)
            {
                Rectangle bounds = p.ClientRectangle;
                if (bounds.Width < 2 || bounds.Height < 2) return;
                using (LinearGradientBrush gradient = new LinearGradientBrush(bounds,
                    Color.FromArgb(21, 33, 75), Color.FromArgb(51, 24, 83), LinearGradientMode.Horizontal))
                    e.Graphics.FillRectangle(gradient, bounds);
                using (Pen line = new Pen(Border)) e.Graphics.DrawRectangle(line, 0, 0, bounds.Width - 1, bounds.Height - 1);
            };
            PictureBox mark = Mark(64); mark.Location = new Point(14, 14);
            Label head = Label(title, Head, Text); head.Location = new Point(94, 9);
            Label sub = Label(subtitle, Small, Dim); sub.Location = new Point(96, 43);
            Label info = Label(detail, Small, Accent); info.Location = new Point(96, 65);
            info.AutoSize = false; info.Size = new Size(width - 110, 22); info.AutoEllipsis = true;
            p.Controls.AddRange(new Control[] { mark, head, sub, info });
            return p;
        }
    }

    // The launcher and F1 menu use actual DPI-sized layout containers, not a
    // fixed canvas scaled after the controls have already been positioned.
    static class LayoutUnits
    {
        public static int Px(int n) { return (int)Math.Round(n * Scaling.Dpi / 96f); }
        public static Padding Pad(int n) { return new Padding(Px(n)); }

        public static Label Text(string text, Font font, Color color, int height)
        {
            Label l = Theme.Label(text, font, color);
            l.AutoSize = false;
            l.Height = Px(height);
            l.UseMnemonic = false;
            l.TextAlign = ContentAlignment.MiddleLeft;
            return l;
        }

        public static TextBox Field(bool multiline)
        {
            TextBox box = new TextBox();
            box.BackColor = Theme.Back;
            box.ForeColor = Theme.Text;
            box.BorderStyle = BorderStyle.FixedSingle;
            box.Font = Theme.Body;
            box.Multiline = multiline;
            return box;
        }

        public static Button Button(string title, bool primary, int height)
        {
            Button button = Theme.Button(title, primary);
            button.Height = Px(height);
            return button;
        }

        public static void OpenDetails(IWin32Window owner, string title, string description)
        {
            using (Form dialog = new Form())
            {
                dialog.Text = "NightFox - " + title;
                dialog.AutoScaleMode = AutoScaleMode.None;
                dialog.BackColor = Theme.Back;
                dialog.ForeColor = Theme.Text;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.Sizable;
                dialog.ShowInTaskbar = false;
                Rectangle work = Screen.FromHandle(owner.Handle).WorkingArea;
                dialog.ClientSize = new Size(Math.Max(200, Math.Min(Px(640), work.Width - Px(40))), Math.Max(160, Math.Min(Px(400), work.Height - Px(60))));
                Panel footer = new Panel(); footer.Dock = DockStyle.Bottom; footer.Height = Px(58); footer.Padding = Pad(10);
                Button done = Button("Close", true, 36); done.Dock = DockStyle.Right; done.Width = Px(120);
                done.Click += delegate { dialog.Close(); }; footer.Controls.Add(done);
                TextBox body = Field(true); body.Dock = DockStyle.Fill; body.ReadOnly = true;
                body.ScrollBars = ScrollBars.Vertical; body.Text = description.Replace("\n", "\r\n");
                body.Margin = Pad(12); body.AccessibleName = title + " details";
                Panel content = new Panel(); content.Dock = DockStyle.Fill; content.Padding = Pad(14); content.Controls.Add(body);
                dialog.Controls.Add(content); dialog.Controls.Add(footer);
                dialog.AcceptButton = done; dialog.CancelButton = done;
                dialog.ShowDialog(owner);
            }
        }
    }

    class ResponsiveForm : Form
    {
        protected ResponsiveForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
        }

        // Fit to the real working area, including at 125/150/200% DPI. Content
        // scrolls independently; neither the navigation nor action footer moves.
        protected void PreferredWindow(int width, int height, int minWidth, int minHeight)
        {
            ClientSize = new Size(LayoutUnits.Px(width), LayoutUnits.Px(height));
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            int chromeW = Width - ClientSize.Width, chromeH = Height - ClientSize.Height;
            MinimumSize = new Size(Math.Min(LayoutUnits.Px(minWidth) + chromeW, work.Width),
                Math.Min(LayoutUnits.Px(minHeight) + chromeH, work.Height));
            Size = new Size(Math.Min(Width, work.Width), Math.Min(Height, work.Height));
        }

        public void FitWindow(Rectangle work)
        {
            MinimumSize = new Size(Math.Min(MinimumSize.Width, work.Width), Math.Min(MinimumSize.Height, work.Height));
            Size = new Size(Math.Min(Width, work.Width), Math.Min(Height, work.Height));
        }
    }

    // One independently scrolling page. Keep a little width in reserve for the
    // scrollbar so showing it never makes the cards oscillate or overlap.
    class LauncherPage : FlowLayoutPanel
    {
        bool sizing;
        public LauncherPage()
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            FlowDirection = FlowDirection.TopDown;
            WrapContents = false;
            BackColor = Theme.Back;
            Padding = LayoutUnits.Pad(18);
        }

        public void AddBlock(Control block)
        {
            block.Margin = new Padding(0, 0, 0, LayoutUnits.Px(10));
            block.Width = AvailableWidth();
            Controls.Add(block);
        }

        int AvailableWidth()
        {
            return Math.Max(LayoutUnits.Px(180), ClientSize.Width - Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - LayoutUnits.Px(4));
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (sizing || Controls == null) return;
            sizing = true;
            SuspendLayout();
            try { foreach (Control c in Controls) c.Width = AvailableWidth(); }
            finally { ResumeLayout(true); sizing = false; }
        }

        public void Heading(string title, string subtitle)
        {
            Label heading = LayoutUnits.Text(title, Theme.Section, Theme.Text, 30);
            AddBlock(heading);
            Label desc = LayoutUnits.Text(subtitle, Theme.Body, Theme.Dim, 44);
            AddBlock(desc);
        }

        public Label Note(string message)
        {
            Label note = LayoutUnits.Text(message, Theme.Small, Theme.Accent, 64);
            note.BackColor = Theme.Panel; note.Padding = LayoutUnits.Pad(10);
            AddBlock(note);
            return note;
        }
    }

    // A card with two columns at normal widths and a vertical layout on small
    // displays. The native combo retains keyboard access and dropdown behavior.
    class OptionCard : Panel
    {
        readonly Label title, description;
        readonly LinkLabel details;
        public readonly ComboBox Choice;
        bool layingOut;

        public OptionCard(Opt o, string note, bool inGame, string[] choices, Action showDetails)
        {
            BackColor = Theme.Panel;
            title = LayoutUnits.Text(o.Label, Theme.Strong, Theme.Text, 25);
            description = LayoutUnits.Text(note + (inGame ? (o.Live ? "  |  Live" : "  |  Restart required") : ""), Theme.Small, Theme.Dim, 38);
            description.TextAlign = ContentAlignment.TopLeft;
            Choice = new ComboBox();
            Choice.DropDownStyle = ComboBoxStyle.DropDownList;
            Choice.FlatStyle = FlatStyle.Flat;
            Choice.Font = Theme.Body;
            Choice.BackColor = Theme.Back;
            Choice.ForeColor = Theme.Text;
            Choice.AccessibleName = o.Label;
            Choice.MaxDropDownItems = 12;
            Choice.Items.AddRange(choices);
            Choice.Tag = o;
            Choice.DropDown += delegate
            {
                int width = Choice.Width;
                foreach (string text in choices) width = Math.Max(width, TextRenderer.MeasureText(text, Choice.Font).Width + LayoutUnits.Px(38));
                Choice.DropDownWidth = width;
            };
            details = new LinkLabel();
            details.Text = "Details";
            details.AccessibleName = "Details for " + o.Label;
            details.Font = Theme.Small; details.LinkColor = Theme.Accent; details.ActiveLinkColor = Theme.Text; details.VisitedLinkColor = Theme.Accent;
            details.AutoSize = false;
            details.TextAlign = ContentAlignment.MiddleRight;
            details.LinkClicked += delegate { showDetails(); };
            Controls.AddRange(new Control[] { title, description, Choice, details });
            Height = LayoutUnits.Px(94);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (title == null || layingOut) return;
            layingOut = true;
            try
            {
                int pad = LayoutUnits.Px(13), usable = Math.Max(1, ClientSize.Width - 2 * pad);
                bool stacked = usable < LayoutUnits.Px(460);
                int left = stacked ? usable : (int)(usable * 0.53);
                int rightX = stacked ? pad : pad + left + LayoutUnits.Px(12);
                int rightW = stacked ? usable : Math.Max(1, ClientSize.Width - pad - rightX);
                title.SetBounds(pad, LayoutUnits.Px(9), left, LayoutUnits.Px(25));
                description.SetBounds(pad, LayoutUnits.Px(37), left, LayoutUnits.Px(stacked ? 42 : 46));
                Choice.Location = new Point(rightX, LayoutUnits.Px(stacked ? 81 : 18));
                Choice.Width = rightW;
                details.SetBounds(rightX, Choice.Bottom + LayoutUnits.Px(4), rightW, LayoutUnits.Px(25));
                Height = Math.Max(LayoutUnits.Px(stacked ? 146 : 94), details.Bottom + LayoutUnits.Px(7));
            }
            finally { layingOut = false; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(Theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        }
    }

    // A header, navigation rail, content area and fixed action bar. Docking is
    // handled by a table, so the shell is resizable without rebuilding settings.
    class LauncherShell : TableLayoutPanel
    {
        readonly FlowLayoutPanel navigation;
        readonly List<NightButton> navButtons = new List<NightButton>();
        readonly List<int> navIds = new List<int>();
        public readonly Panel Workspace = new Panel();
        public readonly TableLayoutPanel Footer = new TableLayoutPanel();
        readonly int rail;
        public event Action<int> Navigate;

        public LauncherShell(string title, string subtitle, bool inGame)
        {
            rail = LayoutUnits.Px(inGame ? 190 : 206);
            Dock = DockStyle.Fill; Margin = new Padding(0); Padding = new Padding(0);
            BackColor = Theme.Back;
            ColumnCount = 2; RowCount = 3;
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, rail));
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            RowStyles.Add(new RowStyle(SizeType.Absolute, LayoutUnits.Px(78)));
            RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            RowStyles.Add(new RowStyle(SizeType.Absolute, LayoutUnits.Px(inGame ? 110 : 84)));

            Panel header = new Panel(); header.Dock = DockStyle.Fill; header.Margin = new Padding(0); header.BackColor = Color.FromArgb(19, 20, 38);
            PictureBox logo = Theme.Mark(LayoutUnits.Px(48)); logo.Location = new Point(LayoutUnits.Px(16), LayoutUnits.Px(15));
            Label name = LayoutUnits.Text(title, Theme.Head, Theme.Text, 32); name.Location = new Point(LayoutUnits.Px(76), LayoutUnits.Px(7));
            Label sub = LayoutUnits.Text(subtitle, Theme.Small, Theme.Dim, 23); sub.Location = new Point(LayoutUnits.Px(78), LayoutUnits.Px(43)); sub.AutoEllipsis = true;
            header.Controls.AddRange(new Control[] { logo, name, sub });
            header.Resize += delegate { int w = Math.Max(1, header.ClientSize.Width - LayoutUnits.Px(92)); name.Width = w; sub.Width = w; };
            name.Width = sub.Width = LayoutUnits.Px(500);
            Controls.Add(header, 0, 0); SetColumnSpan(header, 2);

            navigation = new FlowLayoutPanel();
            navigation.Dock = DockStyle.Fill; navigation.Margin = new Padding(0);
            navigation.BackColor = Color.FromArgb(20, 22, 38);
            navigation.FlowDirection = FlowDirection.TopDown; navigation.WrapContents = false; navigation.AutoScroll = true;
            navigation.Padding = LayoutUnits.Pad(10);
            Controls.Add(navigation, 0, 1);
            Workspace.Dock = DockStyle.Fill; Workspace.Margin = new Padding(0); Workspace.BackColor = Theme.Back;
            Controls.Add(Workspace, 1, 1);

            Footer.Dock = DockStyle.Fill; Footer.Margin = new Padding(0); Footer.Padding = LayoutUnits.Pad(12);
            Footer.BackColor = Color.FromArgb(19, 20, 38);
            Controls.Add(Footer, 0, 2); SetColumnSpan(Footer, 2);
            SizeChanged += delegate
            {
                ColumnStyles[0].Width = Math.Min(rail, Math.Max(LayoutUnits.Px(112), ClientSize.Width / 3));
                ResizeNav();
            };
            navigation.SizeChanged += delegate { ResizeNav(); };
        }

        int NavWidth()
        {
            return Math.Max(LayoutUnits.Px(76), navigation.ClientSize.Width - navigation.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
        }

        void ResizeNav()
        {
            if (navigation == null) return;
            foreach (Control c in navigation.Controls) c.Width = NavWidth();
        }

        public void Caption(string label)
        {
            Label l = LayoutUnits.Text(label, Theme.Small, Theme.Dim, 27);
            l.Padding = new Padding(LayoutUnits.Px(10), 0, 0, 0);
            l.Width = NavWidth(); l.Margin = new Padding(0, LayoutUnits.Px(5), 0, 0);
            navigation.Controls.Add(l);
        }

        public void Page(int id, string name)
        {
            NightButton b = (NightButton)LayoutUnits.Button(name, false, 40);
            b.LeftAligned = true;
            b.Width = NavWidth(); b.Margin = new Padding(0, 0, 0, LayoutUnits.Px(5));
            b.Click += delegate { if (Navigate != null) Navigate(id); };
            navButtons.Add(b); navIds.Add(id); navigation.Controls.Add(b);
        }

        public void AddTool(string name, Action action)
        {
            NightButton b = (NightButton)LayoutUnits.Button(name, false, 35);
            b.LeftAligned = true; b.Width = NavWidth(); b.Margin = new Padding(0, 0, 0, LayoutUnits.Px(5));
            b.Click += delegate { action(); };
            navigation.Controls.Add(b);
        }

        public void Select(int id)
        {
            for (int i = 0; i < navButtons.Count; i++)
            {
                navButtons[i].Selected = navIds[i] == id;
                navButtons[i].AccessibleDescription = navButtons[i].Selected ? "Current page" : "Open page";
                navButtons[i].Invalidate();
            }
        }
    }

    // Shared graphics options; the existing values and save handlers stay unchanged.
    class OptionsPanel : Panel
    {
        readonly Store store;
        readonly Card card;
        readonly Opt[] options;
        readonly Dictionary<string, ComboBox> boxes = new Dictionary<string, ComboBox>();
        readonly Dictionary<string, string> atStart = new Dictionary<string, string>();
        bool filling;
        readonly LauncherPage[] pages = new LauncherPage[4];
        Label fgReadiness, dlssReadiness;
        public event Action<Opt> Changed;
        public event Action Refreshed;

        public const int Graphics = 0, FrameGeneration = 1, Performance = 2, System = 3;
        public static readonly string[] Titles = { "Graphics", "Frame generation", "Performance", "System" };
        static readonly string[] Subtitles = {
            "Choose the output resolution, display mode and DLSS upscaling.",
            "Set the generated-frame multiplier and optional legacy RTX unlocker.",
            "Balance rendering speed, video memory and image quality.",
            "Select a player profile, process priority and diagnostic logging."
        };

        // Keep the entire inherited option set. Only presentation/order changes.
        public static int SectionOf(string key)
        {
            switch (key)
            {
                case "resolution": case "display": case "dlss": return Graphics;
                case "mfg_unlocker": case "mfg_loader": case "mfg_game_unlock": case "framegen": return FrameGeneration;
                case "fps": case "vram": case "textures": case "water": case "ambient": return Performance;
                default: return System;
            }
        }

        static string Note(string key)
        {
            switch (key)
            {
                case "resolution": return "Output size and console profile.";
                case "display": return "Fullscreen, borderless or windowed.";
                case "dlss": return "Upscale a smaller render on NVIDIA RTX.";
                case "mfg_unlocker": return "Optional third-party mod for GeForce RTX 20/30.";
                case "mfg_loader": return "Choose the WinMM proxy or the previous direct loader.";
                case "mfg_game_unlock": return "Prepare the mod's game-facing FG compatibility switch before launch.";
                case "framegen": return "Select DLSS MFG, FSR 3 or Lossless Scaling.";
                case "fps": return "Base rendering rate, before generated frames.";
                case "vram": return "Video memory budget.";
                case "textures": return "Texture detail and memory use.";
                case "water": return "Water lighting and performance trade-off.";
                case "ambient": return "Brightness of indirect lighting.";
                case "profile": return "Separate saves and game settings.";
                case "priority": return "Windows process scheduling.";
                case "build": return "Release or optional diagnostics engine.";
                case "log": return "Amount of diagnostic information written.";
                default: return "";
            }
        }

        public static string ChoiceName(Opt o, int i)
        {
            string v = o.Values[i];
            if (o.Key == "framegen")
            {
                if (v == "0") return "Off";
                if (v == "1") return o.Names[i].IndexOf("MFG Unlocker", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "2x - MFG Unlocker" : "2x - DLSS (RTX 40+)";
                if (v == "fsr") return "2x - AMD FSR 3";
                if (v == "lossless") return "Lossless Scaling (external)";
                return v + "x - MFG (experimental)";
            }
            if (o.Key == "mfg_unlocker") return v == "1" ? "On" : "Off";
            if (o.Key == "resolution")
            {
                if (v == "1080") return "1080p - Series S";
                if (v == "1440") return "1440p - Series X";
                if (v == "3440") return "3440 x 1440 - Ultrawide";
                if (v == "4k") return "4K - Series X";
            }
            if (o.Key == "vram" && v == "auto") return "Auto (Windows budget)";
            if (o.Key == "fps") return v == "title" ? "30 FPS (native)" : v + " FPS (experimental)";
            return o.Names[i];
        }

        public OptionsPanel(Store store, Card card, bool menu)
        {
            this.store = store; this.card = card;
            options = Settings.Options(card);
            Dock = DockStyle.Fill;
            BackColor = Theme.Back;
            for (int i = 0; i < pages.Length; i++)
            {
                LauncherPage page = new LauncherPage();
                page.Heading(Titles[i], Subtitles[i]);
                if (i == Graphics) dlssReadiness = page.Note("");
                if (i == FrameGeneration)
                {
                    fgReadiness = page.Note("");
                    if (card.LegacyRtx)
                        page.Note("MFG Unlocker is experimental. Use Backspace in the game and select Follow game. HAGS must be enabled.");
                }
                pages[i] = page;
                Controls.Add(page);
            }
            // Render in a deliberate order, independent of the inherited array.
            string[] order = { "resolution", "display", "dlss", "mfg_unlocker", "mfg_loader", "mfg_game_unlock", "framegen", "fps", "vram", "textures", "water", "ambient", "profile", "priority", "build", "log" };
            HashSet<string> added = new HashSet<string>();
            foreach (string key in order)
                foreach (Opt o in options)
                    if (o.Key == key && added.Add(o.Key)) AddOption(o, menu);
            foreach (Opt o in options)
                if (added.Add(o.Key)) AddOption(o, menu);
            Fill();
            foreach (Opt o in options) atStart[o.Key] = store.Get(o.Key, o.Otherwise);
            ShowSection(Graphics);
        }

        void AddOption(Opt o, bool menu)
        {
            string[] labels = new string[o.Values.Length];
            for (int i = 0; i < labels.Length; i++) labels[i] = ChoiceName(o, i);
            OptionCard row = new OptionCard(o, Note(o.Key), menu, labels,
                delegate { LayoutUnits.OpenDetails(FindForm(), o.Label, Details(o)); });
            row.Choice.SelectedIndexChanged += OnPick;
            boxes[o.Key] = row.Choice;
            pages[SectionOf(o.Key)].AddBlock(row);
        }

        public void ShowSection(int section)
        {
            if (section < 0 || section >= pages.Length) return;
            for (int i = 0; i < pages.Length; i++) pages[i].Visible = i == section;
            pages[section].BringToFront();
        }

        public bool CanChoose(string key)
        {
            ComboBox c;
            return boxes.TryGetValue(key, out c) && c.Enabled;
        }

        public bool HasOpenDropdown()
        {
            foreach (ComboBox c in boxes.Values) if (c.DroppedDown) return true;
            return false;
        }

        // Selections from the store; lists that cannot apply are greyed.
        public void Fill()
        {
            filling = true;
            foreach (Opt o in options)
            {
                ComboBox c = boxes[o.Key];
                int at = Array.IndexOf(o.Values, store.Get(o.Key, o.Otherwise));
                c.SelectedIndex = at < 0 ? Array.IndexOf(o.Values, o.Otherwise) : at;
            }
            bool dlss = Settings.DlssUsable(store, card);
            boxes["dlss"].Enabled = dlss;
            boxes["mfg_unlocker"].Enabled = card.LegacyRtx;
            boxes["mfg_loader"].Enabled = card.LegacyRtx && store.Get("mfg_unlocker", "0") == "1";
            boxes["mfg_game_unlock"].Enabled = boxes["mfg_loader"].Enabled && store.Get("mfg_loader", "winmm") == "winmm";
            // (Lossless Scaling needs no DLSS: the choice stays open on every card.)
            boxes["framegen"].Enabled = true;
            boxes["build"].Enabled = Settings.DiagThere();
            dlssReadiness.Text = dlss ? "Streamline found. DLSS is available to configure." :
                "DLSS unavailable: select the NVIDIA Streamline SDK in Overview & setup, or check GPU compatibility.";
            dlssReadiness.ForeColor = dlss ? Theme.Good : Theme.Accent;
            if (card.LegacyRtx)
            {
                string fg = store.Get("framegen", "0");
                bool mod = store.Get("mfg_unlocker", "0") == "1";
                if (!dlss || store.Get("dlss", "balanced") == "off")
                    fgReadiness.Text = "Before enabling DLSS frame generation: configure Streamline and turn on DLSS under Graphics.";
                else if (!mod)
                    fgReadiness.Text = "MFG Unlocker is off. Enable it for DLSS frame generation on this RTX 20/30 GPU.";
                else if (!Settings.IsDlssFg(fg))
                    fgReadiness.Text = "Unlocker enabled in settings. Select a DLSS frame generation multiplier (2x-6x) to use it.";
                else
                    fgReadiness.Text = "Saved MFG request: " + (fg == "1" ? "2" : fg) + "x via " +
                        (store.Get("mfg_loader", "winmm") == "winmm" ? "WinMM proxy" : "direct loading") + ". Applied output depends on the runtime.";
            }
            else fgReadiness.Text = "Available choices depend on your GPU. Multipliers are requests, not a guarantee of generated output.";
            filling = false;
            if (Refreshed != null) Refreshed();
        }

        // The options changed since this panel was made that need a restart.
        public int WaitingForRestart()
        {
            int n = 0;
            foreach (Opt o in options)
                if (!o.Live && atStart[o.Key] != store.Get(o.Key, o.Otherwise)) n++;
            return n;
        }

        string Details(Opt o)
        {
            string more = "";
            if (o.Key == "dlss" && !Settings.DlssUsable(store, card) || o.Key == "framegen" && !Settings.DlssUsable(store, card) && store.Get("framegen", "0") != "lossless")
                more = !card.Nvidia && card.Gb > 0 ? " (No NVIDIA card found.)" : " (Set the Streamline folder in Overview & setup first.)";
            return o.Hint + more;
        }

        void OnPick(object sender, EventArgs e)
        {
            if (filling) return;
            ComboBox c = (ComboBox)sender;
            Opt o = (Opt)c.Tag;
            if (c.SelectedIndex < 0) return;
            ApplyChoice(o.Key, o.Values[c.SelectedIndex]);
        }

        // All frontends use the same validated option path, including confirmation
        // for the third-party mod. No independent web UI setting semantics.
        public bool ApplyChoice(string key, string choice)
        {
            Opt o = Array.Find(options, delegate(Opt item) { return item.Key == key; });
            if (o == null || Array.IndexOf(o.Values, choice) < 0 || !boxes[key].Enabled)
                return false;
            bool dlssFg = o.Key == "framegen" && Settings.IsDlssFg(choice);
            bool legacyFg = card.LegacyRtx && dlssFg;
            if (dlssFg && (!Settings.DlssUsable(store, card) || store.Get("dlss", "balanced") == "off"))
            {
                MessageBox.Show(this, "Wähle den Streamline-Ordner und aktiviere DLSS vor der DLSS Frame Generation.", "NightFox", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Fill();
                return false;
            }
            if (legacyFg && store.Get("mfg_unlocker", "0") != "1")
            {
                if (MessageBox.Show(this, "DLSS Frame Generation auf RTX 20/30 benötigt den experimentellen MFG Unlocker. Verifizierte Mod beim nächsten Start laden? Im WinMM-Modus wird die Spiel-FG-Kompatibilität vorbereitet; das Spiel kann dadurch eine RTX-4090-Kennung sehen. NVIDIA unterstützt dies nicht.", "MFG Unlocker", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    Fill();
                return false;
                }
                store.Set("mfg_unlocker", "1");
            }
            // Enabling the unlocker directly is also an explicit opt-in, not
            // merely selecting the multiplier. Do not consent on the user's behalf.
            if (o.Key == "mfg_unlocker" && choice == "1" && store.Get("mfg_unlocker", "0") != "1")
            {
                if (MessageBox.Show(this, "Experimentellen MFG Unlocker aktivieren? NightFox lädt die verifizierte Mod beim Start, aktiviert bei Bedarf DLSS Balanced und wählt 2x, wenn kein DLSS-FG-Modus eingestellt ist. Der WinMM-Kompatibilitätsschalter kann dem Spiel eine RTX-4090-Kennung zeigen. Das ändert die echte GPU nicht. NVIDIA unterstützt diese Mod nicht.", "MFG Unlocker", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    Fill();
                    return false;
                }
                Settings.ConfigureMfgProfile(store, card, false);
            }
            if (o.Key == "dlss" && choice == "off" && Settings.IsDlssFg(store.Get("framegen", "0")))
            {
                if (MessageBox.Show(this, "DLSS ausschalten und den gewählten DLSS-Frame-Generation-Modus auf Aus setzen?", "NightFox",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    Fill();
                    return false;
                }
                store.Set("framegen", "0");
            }
            store.Set(o.Key, choice);
            if (o.Key == "mfg_unlocker" && choice == "0")
            {
                string fg = store.Get("framegen", "0");
                if (card.LegacyRtx && Settings.IsDlssFg(fg)) store.Set("framegen", "0");
            }
            // Frame generation of AMD's or Lossless Scaling's with DLSS Quality froze the development PC; with Balanced not.
            string fgNow = store.Get("framegen", "0"), dlssNow = store.Get("dlss", "balanced");
            if (o.Key == "framegen" && (fgNow == "fsr" || fgNow == "lossless") && (dlssNow == "quality" || dlssNow == "dlaa")) store.Set("dlss", "balanced");
            store.Save();
            Fill();
            if (Changed != null) Changed(o);
            return true;
        }
    }

    // Shared Windows animation preference for both startup and preparation.
    static class MotionPreference
    {
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SystemParametersInfo(uint action, uint param, out int value, uint flags);
        public static bool Enabled
        {
            get
            {
                try { int value; return !SystemParametersInfo(0x1042, 0, out value, 0) || value != 0; }
                catch (Exception) { return true; }
            }
        }
    }

    // Brand-colored determinate progress, with an animated segment only when
    // the total is unknown. The number never pretends to be a time estimate.
    class LaunchProgress : Control
    {
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly bool motion = MotionPreference.Enabled;
        bool released;
        int completed = -1, total;
        public LaunchProgress()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Back;
            AccessibleName = "Preparation progress";
            timer.Interval = 33;
            timer.Tick += delegate { Invalidate(); };
            VisibleChanged += delegate { UpdateTimer(); };
        }

        public void SetProgress(int done, int count)
        {
            total = Math.Max(0, count);
            completed = done < 0 || total == 0 ? -1 : Math.Min(done, total);
            AccessibleDescription = completed < 0 ? "Progress not yet measurable" : completed + " of " + total;
            UpdateTimer();
            Invalidate();
        }

        void UpdateTimer()
        {
            if (released) return;
            if (Visible && motion && completed < 0) timer.Start(); else timer.Stop();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = ClientSize.Width, h = Math.Max(2, Math.Min(ClientSize.Height, LayoutUnits.Px(10)));
            if (w < 2 || ClientSize.Height < 2) return;
            Rectangle area = new Rectangle(0, (ClientSize.Height - h) / 2, w - 1, h - 1);
            using (GraphicsPath track = Theme.Rounded(area, 5))
            using (SolidBrush bg = new SolidBrush(Theme.Panel))
            {
                g.FillPath(bg, track);
                int filled = completed < 0 ? Math.Max(2, w / 4) : (int)((long)w * completed / Math.Max(1, total));
                if (filled <= 0) return;
                int x = completed >= 0 ? 0 : motion ? (int)((w - filled) * (.5 - .5 * Math.Cos(clock.Elapsed.TotalSeconds * 2.8))) : (w - filled) / 2;
                GraphicsState saved = g.Save();
                g.SetClip(track);
                Rectangle part = new Rectangle(x, area.Y, filled, h);
                using (LinearGradientBrush gradient = new LinearGradientBrush(part, Color.FromArgb(95, 98, 221), Theme.Accent, LinearGradientMode.Horizontal))
                    g.FillRectangle(gradient, part);
                g.Restore(saved);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !released) { released = true; timer.Stop(); timer.Dispose(); }
            base.Dispose(disposing);
        }
    }

    class LoadingForm : ResponsiveForm
    {
        readonly Label stage, count;
        readonly TextBox detail;
        readonly LaunchProgress bar;
        readonly Button skip, cancel;
        bool cancellationSent;
        public event Action Cancelled, Skipped;

        public LoadingForm()
        {
            Text = "NightFox - Spielstart";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ControlBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill; root.Padding = LayoutUnits.Pad(18);
            root.ColumnCount = 1; root.RowCount = 6;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new int[] { 70, 32, 24, 23 })
                root.RowStyles.Add(new RowStyle(SizeType.Absolute, LayoutUnits.Px(height)));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, LayoutUnits.Px(54)));
            Controls.Add(root);

            Panel header = new Panel(); header.Dock = DockStyle.Fill;
            PictureBox mark = Theme.Mark(LayoutUnits.Px(51));
            mark.Location = new Point(LayoutUnits.Px(3), LayoutUnits.Px(5));
            Label name = LayoutUnits.Text("NightFox", Theme.Head, Theme.Text, 32);
            Label caption = LayoutUnits.Text("RUNTIME  /  SPIELSTART", Theme.Small, Theme.Accent, 24);
            name.Location = new Point(LayoutUnits.Px(66), 0);
            caption.Location = new Point(LayoutUnits.Px(68), LayoutUnits.Px(35));
            header.Controls.AddRange(new Control[] { mark, name, caption });
            header.Resize += delegate { name.Width = caption.Width = Math.Max(1, header.Width - LayoutUnits.Px(76)); };
            root.Controls.Add(header, 0, 0);

            stage = LayoutUnits.Text("Vorbereitung ...", Theme.Strong, Theme.Text, 32);
            stage.Dock = DockStyle.Fill; stage.AutoEllipsis = true;
            root.Controls.Add(stage, 0, 1);
            bar = new LaunchProgress(); bar.Dock = DockStyle.Fill;
            root.Controls.Add(bar, 0, 2);
            count = LayoutUnits.Text("Initialisierung", Theme.Small, Theme.Dim, 23);
            count.Dock = DockStyle.Fill;
            root.Controls.Add(count, 0, 3);

            // Full status is selectable and scrollable instead of being clipped
            // inside a fixed-height label.
            detail = LayoutUnits.Field(true);
            detail.Dock = DockStyle.Fill; detail.ReadOnly = true; detail.ScrollBars = ScrollBars.Vertical;
            detail.Font = Theme.Small; detail.AccessibleName = "Preparation details";
            root.Controls.Add(detail, 0, 4);

            TableLayoutPanel footer = new TableLayoutPanel();
            footer.Dock = DockStyle.Fill; footer.ColumnCount = 2; footer.RowCount = 1;
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LayoutUnits.Px(132)));
            footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            skip = LayoutUnits.Button("Pipelines im Spiel kompilieren", false, 40);
            skip.Dock = DockStyle.Fill; skip.Visible = false;
            skip.Click += delegate { skip.Enabled = false; if (Skipped != null) Skipped(); };
            cancel = LayoutUnits.Button("Abbrechen", false, 40);
            cancel.Dock = DockStyle.Fill;
            cancel.Click += delegate
            {
                if (cancellationSent) return;
                cancellationSent = true; cancel.Enabled = false; skip.Enabled = false;
                stage.Text = "Abbruch läuft ..."; count.Text = "Vorgang wird beendet";
                if (Cancelled != null) Cancelled();
            };
            footer.Controls.Add(skip, 0, 0); footer.Controls.Add(cancel, 1, 0);
            root.Controls.Add(footer, 0, 5);
            PreferredWindow(620, 365, 470, 320);
            bar.SetProgress(-1, 0);
        }

        public void CanSkip(bool can) { skip.Visible = can && !cancellationSent; skip.Enabled = can && !cancellationSent; }

        public void Show_(string stageText, string detailText, int done, int total)
        {
            if (cancellationSent) return;
            stage.Text = stageText;
            if (detail.Text != detailText) detail.Text = detailText;
            bar.SetProgress(done, total);
            count.Text = total > 0 && done >= 0
                ? Math.Min(done, total) + " / " + total + "  ·  " + (int)(100L * Math.Min(done, total) / total) + "%"
                : "Wird vorbereitet ...";
        }
    }

    // The settings while playing (F1).
    // The keyboard and mouse controls: %LOCALAPPDATA%\NightFox\controls.txt. The game reads it
    // (VICTORY_CONTROLS_FILE) when it starts and again within half a second of every change.
    // Lines "<function> <key> <key>" (virtual keys in hex, 0 for none), "mouse 0|1",
    // "sensitivity <x>", "invert_y 0|1", "deadzone <x>". A gamepad works beside them.
    class ControlSet
    {
        public static readonly string FilePath = Path.Combine(Store.Dir, "controls.txt");
        public static readonly string[] Names = {
            "menu", "view", "a", "b", "x", "y", "up", "down", "left", "right", "lb", "rb",
            "ls", "rs", "lt", "rt", "move_up", "move_down", "move_left", "move_right",
            "look_up", "look_down", "look_left", "look_right",
        };
        public static readonly string[] Labels = {
            "Menu (Start)", "View (Back)", "A", "B", "X", "Y", "D-pad up", "D-pad down", "D-pad left", "D-pad right",
            "Left bumper (LB)", "Right bumper (RB)", "Left stick click (LS)", "Right stick click (RS)",
            "Left trigger (LT)", "Right trigger (RT)", "Move forward", "Move back", "Move left", "Move right",
            "Look up", "Look down", "Look left", "Look right",
        };
        // The same as the game's own defaults (gameinput.rs, FUNCTIONS).
        static readonly int[] Defaults = {
            0x1B, 0, 0x09, 0, 0x0D, 0x20, 0x08, 0, 0x58, 0, 0x59, 0, 0x26, 0, 0x28, 0, 0x25, 0, 0x27, 0,
            0x51, 0, 0x45, 0, 0x46, 0x10, 0x48, 0x04, 0x5A, 0x02, 0x43, 0x01,
            0x57, 0, 0x53, 0, 0x41, 0, 0x44, 0, 0x49, 0, 0x4B, 0, 0x4A, 0, 0x4C, 0,
        };
        public readonly int[] Keys = new int[48];
        public bool Mouse = true;
        public double Sensitivity = 1.0;
        public bool InvertY;
        public double Deadzone = 0.2;

        public ControlSet() { Reset(); }

        public void Reset()
        {
            Array.Copy(Defaults, Keys, Keys.Length);
            Mouse = true; Sensitivity = 1.0; InvertY = false; Deadzone = 0.2;
        }

        public static ControlSet Load()
        {
            ControlSet c = new ControlSet();
            string source = Store.ReadPath("controls.txt");
            if (!File.Exists(source)) return c;
            try
            {
                foreach (string line in File.ReadAllLines(source))
                {
                    string[] w = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (w.Length < 2) continue;
                    double v;
                    if (w[0] == "mouse") c.Mouse = w[1] != "0";
                    else if (w[0] == "invert_y") c.InvertY = w[1] == "1";
                    else if (w[0] == "sensitivity" && double.TryParse(w[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) c.Sensitivity = v;
                    else if (w[0] == "deadzone" && double.TryParse(w[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) c.Deadzone = v;
                    else
                    {
                        int i = Array.IndexOf(Names, w[0]);
                        if (i < 0) continue;
                        for (int k = 0; k < 2; k++)
                        {
                            int key = 0;
                            if (k + 1 < w.Length) int.TryParse(w[k + 1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out key);
                            c.Keys[2 * i + k] = key & 0xFF;
                        }
                    }
                }
            }
            catch (IOException) { }
            return c;
        }

        public void Save()
        {
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < Names.Length; i++)
                b.AppendFormat(CultureInfo.InvariantCulture, "{0} {1:X2} {2:X2}\n", Names[i], Keys[2 * i], Keys[2 * i + 1]);
            b.AppendFormat(CultureInfo.InvariantCulture, "mouse {0}\nsensitivity {1:0.##}\ninvert_y {2}\ndeadzone {3:0.##}\n",
                Mouse ? 1 : 0, Sensitivity, InvertY ? 1 : 0, Deadzone);
            try { Directory.CreateDirectory(Store.Dir); File.WriteAllText(FilePath, b.ToString()); }
            catch (IOException) { }
        }

        public static string KeyName(int vk)
        {
            switch (vk)
            {
                case 0: return "-";
                case 0x01: return "Mouse left";
                case 0x02: return "Mouse right";
                case 0x04: return "Mouse middle";
                case 0x05: return "Mouse side 1";
                case 0x06: return "Mouse side 2";
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x10: return "Shift";
                case 0x11: return "Ctrl";
                case 0x12: return "Alt";
                case 0x14: return "Caps Lock";
                case 0x1B: return "Esc";
                case 0x20: return "Space";
                case 0x21: return "Page Up";
                case 0x22: return "Page Down";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
            }
            if ((vk >= 0x30 && vk <= 0x39) || (vk >= 0x41 && vk <= 0x5A)) return ((char)vk).ToString();
            if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            return ((Keys)vk).ToString();
        }
    }

    // Keys and mouse buttons for each pad function, and the mouse's camera settings. Each change
    // is saved at once (a running game takes it within half a second).
    class ControlsForm : ScaledForm
    {
        readonly ControlSet set = ControlSet.Load();
        readonly Button[] cells = new Button[48];
        readonly Label hint;
        readonly CheckBox mouse, invert;
        readonly NumericUpDown sensitivity;
        Button listening;
        bool justBound;
        bool filling;   // (setting the boxes saves nothing)

        public ControlsForm(bool overGame)
        {
            Text = "NightFox controls";
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            ShowInTaskbar = false; TopMost = overGame; KeyPreview = true;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Back; ForeColor = Theme.Text; Font = Theme.Body;
            AutoScaleMode = AutoScaleMode.None;
            Label head = Theme.Label("Controls: keyboard and mouse", Theme.Head, Theme.Text);
            head.Location = new Point(24, 16);
            hint = Theme.Label("Click a key, then press a key or a mouse button for it. Delete clears it. A gamepad works beside these.", Theme.Small, Theme.Dim);
            hint.Location = new Point(26, 54);
            Controls.AddRange(new Control[] { head, hint });
            for (int i = 0; i < 24; i++)
            {
                int col = i / 12, row = i % 12;
                int x = 24 + col * 440, y = 84 + row * 32;
                Label l = Theme.Label(ControlSet.Labels[i], Theme.Body, Theme.Text);
                l.Location = new Point(x, y + 6);
                Controls.Add(l);
                for (int k = 0; k < 2; k++)
                {
                    Button b = Theme.Button("", false);
                    b.Height = 28; b.Width = 118;
                    b.Location = new Point(x + 170 + k * 126, y);
                    b.Tag = 2 * i + k;
                    b.Click += delegate(object sender, EventArgs e) { Clicked((Button)sender); };
                    b.MouseDown += delegate(object sender, MouseEventArgs e) { Pressed((Button)sender, e); };
                    cells[2 * i + k] = b;
                    Controls.Add(b);
                }
            }
            int my = 84 + 12 * 32 + 14;
            mouse = new CheckBox(); mouse.Text = "The mouse turns the camera (the cursor is hidden over the game)";
            mouse.AutoSize = true; mouse.ForeColor = Theme.Text; mouse.Location = new Point(26, my);
            mouse.CheckedChanged += delegate { if (filling) return; set.Mouse = mouse.Checked; set.Save(); };
            Label sl = Theme.Label("Sensitivity", Theme.Body, Theme.Text);
            sl.Location = new Point(26, my + 34);
            sensitivity = new NumericUpDown();
            sensitivity.DecimalPlaces = 1; sensitivity.Increment = 0.1m; sensitivity.Minimum = 0.1m; sensitivity.Maximum = 5m;
            sensitivity.Width = 70; sensitivity.Location = new Point(110, my + 31);
            sensitivity.ValueChanged += delegate { if (filling) return; set.Sensitivity = (double)sensitivity.Value; set.Save(); };
            invert = new CheckBox(); invert.Text = "Invert vertical"; invert.AutoSize = true; invert.ForeColor = Theme.Text;
            invert.Location = new Point(210, my + 33);
            invert.CheckedChanged += delegate { if (filling) return; set.InvertY = invert.Checked; set.Save(); };
            Button defaults = Theme.Button("Defaults", false);
            defaults.Width = 120; defaults.Location = new Point(24 + 880 - 254, my + 26);
            defaults.Click += delegate { set.Reset(); set.Save(); Fill(); };
            Button done = Theme.Button("Done", true);
            done.Width = 120; done.Location = new Point(24 + 880 - 120, my + 26);
            done.Click += delegate { Close(); };
            Controls.AddRange(new Control[] { mouse, sl, sensitivity, invert, defaults, done });
            ClientSize = new Size(24 + 880 + 24, my + 26 + 34 + 20);
            Fill();
        }

        void Fill()
        {
            filling = true;
            for (int n = 0; n < 48; n++) cells[n].Text = ControlSet.KeyName(set.Keys[n]);
            mouse.Checked = set.Mouse;
            sensitivity.Value = Math.Max(sensitivity.Minimum, Math.Min(sensitivity.Maximum, (decimal)set.Sensitivity));
            invert.Checked = set.InvertY;
            filling = false;
        }

        void Clicked(Button b)
        {
            if (justBound) { justBound = false; return; }
            if (listening != null) listening.Text = ControlSet.KeyName(set.Keys[(int)listening.Tag]);
            listening = b;
            b.Text = "press a key...";
        }

        // While a key is being chosen, a mouse button pressed over it is the choice.
        void Pressed(Button b, MouseEventArgs e)
        {
            if (listening == null) return;
            int vk = e.Button == MouseButtons.Left ? 0x01 : e.Button == MouseButtons.Right ? 0x02 : e.Button == MouseButtons.Middle ? 0x04
                : e.Button == MouseButtons.XButton1 ? 0x05 : e.Button == MouseButtons.XButton2 ? 0x06 : 0;
            if (vk == 0) return;
            justBound = e.Button == MouseButtons.Left;
            Bind(vk);
        }

        void Bind(int vk)
        {
            int n = (int)listening.Tag;
            set.Keys[n] = vk;
            set.Save();
            listening.Text = ControlSet.KeyName(vk);
            listening = null;
            string also = "";
            for (int m = 0; m < 48; m++)
                if (vk != 0 && m != n && set.Keys[m] == vk) also += (also.Length > 0 ? ", " : "") + ControlSet.Labels[m / 2];
            hint.Text = also.Length > 0 ? ControlSet.KeyName(vk) + " is also: " + also + "." : "Saved.";
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (listening != null)
            {
                Keys k = keyData & System.Windows.Forms.Keys.KeyCode;
                if (k == System.Windows.Forms.Keys.F1 || k == System.Windows.Forms.Keys.F2)
                {
                    hint.Text = "F1 and F2 belong to the launcher (settings, frame capture).";
                    return true;
                }
                Bind(k == System.Windows.Forms.Keys.Delete ? 0 : (int)k & 0xFF);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    class MenuForm : ResponsiveForm
    {
        readonly OptionsPanel panel;
        readonly Label waiting;
        public event Action Back, Restart, Quit;
        public event Action<Opt> Changed;

        public MenuForm(Store store, Card card)
        {
            Text = "NightFox settings";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false; TopMost = true; KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            LauncherShell shell = new LauncherShell("NightFox settings", "F1 or Esc to return to the game", true);
            Controls.Add(shell);
            panel = new OptionsPanel(store, card, true);
            shell.Workspace.Controls.Add(panel);
            shell.Caption("SETTINGS");
            for (int i = 0; i < OptionsPanel.Titles.Length; i++) shell.Page(i, OptionsPanel.Titles[i]);
            shell.Navigate += delegate(int index) { panel.ShowSection(index); shell.Select(index); };
            shell.Select(OptionsPanel.Graphics);
            shell.Caption("TOOLS");
            shell.AddTool("Controls", delegate { using (ControlsForm f = new ControlsForm(true)) f.ShowDialog(this); });
            panel.Changed += delegate(Opt o) { Count(); if (Changed != null) Changed(o); };

            TableLayoutPanel footer = shell.Footer;
            footer.ColumnCount = 3; footer.RowCount = 2;
            footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            footer.RowStyles.Add(new RowStyle(SizeType.Absolute, LayoutUnits.Px(43)));
            for (int i = 0; i < 3; i++) footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3f));
            waiting = LayoutUnits.Text("", Theme.Small, Theme.Accent, 34);
            waiting.Dock = DockStyle.Fill; waiting.AutoEllipsis = true;
            footer.Controls.Add(waiting, 0, 0); footer.SetColumnSpan(waiting, 3);
            Button back = LayoutUnits.Button("Return to game", true, 40);
            back.Dock = DockStyle.Fill; back.Click += delegate { if (Back != null) Back(); };
            Button restart = LayoutUnits.Button("Restart game", false, 40);
            restart.Dock = DockStyle.Fill;
            restart.Click += delegate
            {
                if (Ask("Restart the game now?\n\nSettings marked \"Restart required\" take effect. Progress since the title's last save is lost.") && Restart != null) Restart();
            };
            Button quit = LayoutUnits.Button("Quit game", false, 40);
            quit.Dock = DockStyle.Fill;
            quit.Click += delegate
            {
                if (Ask("Quit the game?\n\nProgress since the title's last save is lost.") && Quit != null) Quit();
            };
            footer.Controls.Add(back, 0, 1); footer.Controls.Add(restart, 1, 1); footer.Controls.Add(quit, 2, 1);
            PreferredWindow(850, 610, 540, 390);
            Count();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((keyData == Keys.F1 || (keyData == Keys.Escape && !panel.HasOpenDropdown())) && Back != null)
            { Back(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        bool Ask(string text)
        {
            return MessageBox.Show(this, text, "NightFox", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        void Count()
        {
            int n = panel.WaitingForRestart();
            waiting.Text = n == 0 ? "Settings saved. No restart pending." : n == 1 ? "1 changed setting needs a game restart." : n + " changed settings need a game restart.";
        }

        public void Refill() { panel.Fill(); Count(); }
    }

    // The community WinMM installation is deliberately isolated from the
    // normal executable directory. Only a selected MFG gameplay run uses it.
    // The mod is downloaded/verified by the existing get-mfg command.
    // Machine-readable interpretation of the existing strict engine report.
    // A successful exit alone is not enough to present an affirmative UI result.
    sealed class MfgProbeReport
    {
        public int Requested { get; private set; }
        public int Accepted { get; private set; }
        public long Matched { get; private set; }
        public uint Status { get; private set; }
        public bool Evidence { get { return Requested >= 2 && Requested <= 6 && Requested == Accepted && Matched >= 30 && Status == 0; } }

        public static MfgProbeReport Parse(string log)
        {
            MatchCollection matches = Regex.Matches(log ?? "",
                @"^MFG verification: requested (\d+)x, accepted (\d+)x, (\d+) presents reported exactly (\d+) frames with status 0; final status 0x([0-9a-fA-F]+); minimum 30 matching samples\r?$",
                RegexOptions.Multiline | RegexOptions.CultureInvariant);
            if (matches.Count == 0) return null;
            Match m = matches[matches.Count - 1];
            int requested, accepted, exactly;
            long matched;
            uint status;
            if (!int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out requested) ||
                !int.TryParse(m.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out accepted) ||
                !long.TryParse(m.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out matched) ||
                !int.TryParse(m.Groups[4].Value, NumberStyles.None, CultureInfo.InvariantCulture, out exactly) ||
                !uint.TryParse(m.Groups[5].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out status) ||
                exactly != requested) return null;
            return new MfgProbeReport { Requested = requested, Accepted = accepted, Matched = matched, Status = status };
        }
    }

    // Observations from the most recent bounded gameplay log excerpt, not
    // the requested settings or the synthetic MFG probe. No FPS estimate.
    sealed class GameGraphicsReport
    {
        public long? DlssEvaluations { get; private set; }
        public long? FgPresents { get; private set; }
        public long? FgShown { get; private set; }
        public int? RequestedOutput { get; private set; }
        public string Status { get; private set; }
        public bool MoreFramesObserved { get; private set; }

        public static GameGraphicsReport Parse(string log)
        {
            var report = new GameGraphicsReport();
            log = log ?? "";
            MatchCollection dlss = Regex.Matches(log, @"DLSS per frame:[^\r\n]*\((\d+) by DLSS so far\)", RegexOptions.CultureInvariant);
            long count;
            if (dlss.Count > 0 && long.TryParse(dlss[dlss.Count - 1].Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out count))
                report.DlssEvaluations = count;
            MatchCollection fg = Regex.Matches(log, @"DLSS Frame Generation: (\d+) presents with it on, \d+ off, (\d+) frames shown by it \(status 0x([0-9a-fA-F]+), (\d+) generated a frame asked\)[^\r\n]*", RegexOptions.CultureInvariant);
            if (fg.Count > 0)
            {
                Match last = fg[fg.Count - 1];
                long on, shown; uint status; int generated;
                if (long.TryParse(last.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out on) &&
                    long.TryParse(last.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out shown) &&
                    uint.TryParse(last.Groups[3].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out status) &&
                    int.TryParse(last.Groups[4].Value, NumberStyles.None, CultureInfo.InvariantCulture, out generated) && generated >= 0 && generated <= 5)
                {
                    report.FgPresents = on; report.FgShown = shown;
                    report.RequestedOutput = generated + 1;
                    report.Status = "0x" + status.ToString("x", CultureInfo.InvariantCulture);
                    report.MoreFramesObserved = status == 0 && on > 0 && shown > on && !last.Value.Contains("not running");
                }
            }
            return report;
        }
    }

    static class MfgProxy
    {
        public const string Digest = "A9B1C01727FA72763BEF8F604E44EC165CE1C98272DE00719572B766A11CF28F";
        public static readonly string CachedDll = Path.Combine(Store.Dir, "mfg-unlocker", "v1.7.2", "MFGUnlocker.dll");

        public static bool Installed()
        {
            try { return File.Exists(CachedDll) && string.Equals(Sha256(CachedDll), Digest, StringComparison.OrdinalIgnoreCase); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // A managed cache is not allowed to redirect writes outside its root.
        internal static void RejectLink(string path)
        {
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Refusing reparse point in managed MFG runtime: " + path);
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }

        internal static void CheckRuntimeDirectory(string dir, string engineName, bool agility)
        {
            RejectLink(dir);
            if (!Directory.Exists(dir)) return;
            foreach (string file in Directory.GetFiles(dir))
            {
                RejectLink(file);
                string name = Path.GetFileName(file);
                string ext = Path.GetExtension(file);
                if (string.Equals(name, engineName, StringComparison.OrdinalIgnoreCase) && !agility) continue;
                if (!agility && string.Equals(name, "winmm.dll", StringComparison.OrdinalIgnoreCase)) continue;
                if (agility && (string.Equals(name, "D3D12Core.dll", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "d3d12SDKLayers.dll", StringComparison.OrdinalIgnoreCase))) continue;
                if (string.Equals(ext, ".dll", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ext, ".asi", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, ".ocx", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Unexpected executable file in managed MFG runtime: " + file);
            }
            if (!agility)
            {
                string sdk = Path.Combine(dir, "D3D12");
                CheckRuntimeDirectory(sdk, engineName, true);
            }
        }
        public static readonly string Root = Path.Combine(Store.Dir, "mfg-proxy", "v1.7.2");

        public static bool Use(Store store, Dictionary<string, string> env)
        {
            return Settings.NeedsMfg(env) && store.Get("mfg_loader", "winmm") == "winmm";
        }

        public static string Sha256(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        // Refuse to overwrite any existing file with different contents.
        // Publish only a fully copied and verified file on the same volume.
        public static void CopyVerified(string source, string destination, string expected)
        {
            RejectLink(destination);
            if (File.Exists(destination))
            {
                if (!string.Equals(Sha256(destination), expected, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Unexpected file in MFG proxy runtime: " + destination + ". No file was overwritten.");
                return;
            }
            string temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(source, temp, false);
                if (!string.Equals(Sha256(temp), expected, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("MFG proxy runtime copy failed SHA-256: " + source);
                File.Move(temp, destination);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern bool WritePrivateProfileStringW(string section, string key, string value, string file);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint GetPrivateProfileIntW(string section, string key, int fallback, string file);

        // Update only the documented key, preserving unrelated UI settings.
        // Work on a private temporary copy and atomically replace the pathname;
        // never modify an unrelated hard-linked file in place.
        internal static void WriteGameUnlock(string dir, bool enabled)
        {
            RejectLink(dir);
            string ini = Path.Combine(dir, "RTX40MFG-UI.ini");
            RejectLink(ini);
            string temporary = Path.Combine(dir, ".nightfox-" + Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                if (File.Exists(ini))
                {
                    if (new FileInfo(ini).Length > 262144) throw new IOException("Unexpectedly large MFG UI settings file.");
                    File.Copy(ini, temporary, false);
                }
                else File.WriteAllText(temporary, "", Encoding.Unicode);
                if (!WritePrivateProfileStringW("Compatibility", "GpuNameOverride", enabled ? "1" : "0", temporary) ||
                    GetPrivateProfileIntW("Compatibility", "GpuNameOverride", -1, temporary) != (enabled ? 1u : 0u))
                    throw new IOException("MFG Game FG option could not be saved.");
                WritePrivateProfileStringW(null, null, null, temporary);
                RejectLink(ini);
                if (File.Exists(ini)) File.Replace(temporary, ini, null);
                else File.Move(temporary, ini);
                WritePrivateProfileStringW(null, null, null, ini);
                if (GetPrivateProfileIntW("Compatibility", "GpuNameOverride", -1, ini) != (enabled ? 1u : 0u))
                    throw new IOException("MFG Game FG option could not be verified.");
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        // Use the mod's v1.7.2 documented config-path transport. Our private
        // JSON is regenerated each launch; the mod's ordinary config is not
        // replaced. Follow game prevents stale fixed/Dynamic selections.
        internal static string WriteControl(string dir, int multiplier, bool compatibility, bool proxy)
        {
            if (multiplier < 2 || multiplier > 6) throw new ArgumentOutOfRangeException("multiplier");
            RejectLink(dir);
            if (proxy) WriteGameUnlock(dir, compatibility);
            string config = Path.Combine(dir, "nightfox-mfg-control.json");
            RejectLink(config);
            Store.WriteSettingsAtomic(config, new string[] {
                "{\"followGame\":true,\"mode\":\"follow\",\"multiplier\":" + multiplier.ToString(CultureInfo.InvariantCulture) +
                ",\"xemfgStandalone\":0,\"generatedOnlyDebug\":false}"
            });
            return config;
        }

        // Shared by real gameplay and the strict synthetic test. Do not write
        // compatibility INIs beside ordinary engines, games or system DLLs.
        public static void ConfigureLaunch(Store store, Card card, Dictionary<string, string> env, string engine, bool proxy, string logFile)
        {
            if (!Settings.NeedsMfg(env) || !card.LegacyRtx || store.Get("mfg_unlocker", "0") != "1")
                throw new InvalidOperationException("MFG configuration requires the explicitly enabled legacy RTX profile.");
            foreach (string name in new string[] { "nightfox-engine", "nightfox-engine-diag" })
            {
                Process[] processes = Process.GetProcessesByName(name);
                try { if (processes.Length != 0) throw new IOException("Close the other NightFox engine before preparing MFG settings."); }
                finally { foreach (Process p in processes) p.Dispose(); }
            }
            string text;
            int multiplier = 2;
            if (env.TryGetValue("VICTORY_FRAMEGEN_FRAMES", out text) &&
                (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out multiplier) || multiplier < 2 || multiplier > 6))
                throw new IOException("Invalid MFG multiplier.");
            RejectLink(Store.Dir);
            RejectLink(Path.Combine(Store.Dir, "mfg-proxy"));
            RejectLink(Root);
            string dir = proxy ? Path.GetDirectoryName(engine) : Path.Combine(Root, "direct-control");
            if (proxy && !string.Equals(Path.GetDirectoryName(dir), Root, StringComparison.OrdinalIgnoreCase))
                throw new IOException("MFG settings target is outside the managed WinMM runtime.");
            RejectLink(dir);
            Directory.CreateDirectory(dir);
            bool unlock = proxy && Settings.GameFgUnlock(store, card);
            string config = WriteControl(dir, multiplier, unlock, proxy);
            env["RTX_MFG_CONFIG_PATH"] = config;
            string statusPath = Path.Combine(dir, "nightfox-mfg-status.json");
            RejectLink(statusPath);
            env["RTX_MFG_STATUS_PATH"] = statusPath;
            File.AppendAllText(logFile, "\r\nNightFox MFG prelaunch: Follow game; " + multiplier + "x; " +
                (proxy ? "WinMM Game FG option: " + (unlock ? "Unlock" : "Off") : "Direct (no GPU-name override managed)") +
                "\r\nControl: " + config + "\r\n");
        }

        public static string Prepare(string engine, string originalDirectory)
        {
            string dll = CachedDll;
            RejectLink(Store.Dir);
            RejectLink(Path.Combine(Store.Dir, "mfg-proxy"));
            RejectLink(Root);
            RejectLink(Path.Combine(Store.Dir, "mfg-unlocker"));
            RejectLink(Path.GetDirectoryName(dll));
            RejectLink(dll);
            if (!File.Exists(dll) || !string.Equals(Sha256(dll), Digest, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Verified MFG Unlocker is missing or changed; run get-mfg again.");
            string engineHash = Sha256(engine);
            string d3d12 = Path.Combine(originalDirectory, "D3D12");
            string[] names = { "D3D12Core.dll", "d3d12SDKLayers.dll" };
            string[] hashes = new string[names.Length];
            // Distinct immutable runtime per engine and optional Agility SDK version.
            string identity = engineHash + "|" + Path.GetFullPath(originalDirectory);
            for (int i = 0; i < names.Length; i++)
            {
                string source = Path.Combine(d3d12, names[i]);
                hashes[i] = File.Exists(source) ? Sha256(source) : "";
                identity += "|" + hashes[i];
            }
            string key;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                key = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-", "");
            string dir = Path.Combine(Root, key.Substring(0, 32));
            CheckRuntimeDirectory(dir, Path.GetFileName(engine), false);
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, Path.GetFileName(engine));
            CopyVerified(engine, target, engineHash);
            for (int i = 0; i < names.Length; i++)
            {
                if (hashes[i].Length == 0) continue;
                string dest = Path.Combine(dir, "D3D12");
                RejectLink(dest);
                Directory.CreateDirectory(dest);
                CopyVerified(Path.Combine(d3d12, names[i]), Path.Combine(dest, names[i]), hashes[i]);
            }
            CopyVerified(dll, Path.Combine(dir, "winmm.dll"), Digest);
            CheckRuntimeDirectory(dir, Path.GetFileName(engine), false);
            return target;
        }
    }

    partial class MainForm : ResponsiveForm
    {
        readonly Store store = Store.Load();
        readonly Card card = Card.Detect();
        readonly string here = Path.GetDirectoryName(Application.ExecutablePath);
        readonly TextBox gameBox, streamlineBox, cacheBox, extraBox;
        readonly TextBox status;
        readonly Label summary;
        readonly OptionsPanel panel;
        readonly LauncherShell shell;
        readonly LauncherPage setupPage, advancedPage;
        const int Setup = 10, Advanced = 11;
        readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer();

        LoadingForm loading;
        MenuForm menu;
        Process game;          // the running title
        volatile bool cancelled, skipWarm;
        StreamWriter log;
        string logPath = "";
        IntPtr window = IntPtr.Zero;
        bool quitting;

        string Victory { get { return Path.Combine(here, Settings.Diag(store) ? "nightfox-engine-diag.exe" : "nightfox-engine.exe"); } }

        readonly bool playAtOnce;
        readonly bool prepareOnly;
        readonly bool nativeOnly;

        // Arguments: --game <folder or executable> sets the game folder; --play starts at once
        // with the saved settings (for a shortcut that skips this window); --prepare translates the
        // shaders and compiles the pipelines with the saved settings, then closes without starting
        // the game.
        public MainForm(string[] args)
        {
            for (int n = 0; n < args.Length; n++)
            {
                if (args[n] == "--native") nativeOnly = true;
                else if (args[n] == "--play") playAtOnce = true;
                else if (args[n] == "--prepare") { playAtOnce = true; prepareOnly = true; }
                else if (args[n] == "--game" && n + 1 < args.Length)
                {
                    string given = args[++n];
                    string exe = File.Exists(given) ? given : Directory.Exists(given) ? Settings.FindExecutable(given) : null;
                    if (exe != null) { store.Set("game_exe", Path.GetFullPath(exe)); store.Save(); }
                }
            }
            Text = "NightFox";
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            string gpu = string.IsNullOrEmpty(card.Name) ? "GPU not detected" : card.Name + (card.Gb > 0 ? string.Format("  |  {0:0.#} GB VRAM", card.Gb) : "");
            shell = new LauncherShell("NightFox", gpu + "  |  " + Application.ProductVersion, false);
#if NIGHTFOX_WEBVIEW
            // Never show the native recovery UI on an ordinary desktop start.
            shell.Visible = nativeOnly || playAtOnce;
#endif
            Controls.Add(shell);

            if (!store.Has("resolution") && card.Gb > 0 && card.Gb < 11) store.Set("resolution", "1080");
            if (!store.Has("dlss") && Settings.StreamlineDir(store).Length == 0) FindStreamline();

            setupPage = new LauncherPage();
            setupPage.Heading("Overview & setup", "Your game, graphics SDK and current launch configuration.");
            summary = LayoutUnits.Text("", Theme.Strong, Theme.Text, 104);
            summary.BackColor = Theme.Panel; summary.Padding = LayoutUnits.Pad(13);
            setupPage.AddBlock(summary);
            gameBox = PathRow(setupPage, "Game folder", "Select the folder containing your own copy of the title.", PickGame);
            streamlineBox = PathRow(setupPage, "NVIDIA Streamline", "Select the SDK folder for DLSS and MFG.", PickStreamline);
            cacheBox = PathRow(setupPage, "Cache folder", "Storage for translated shaders and pipelines.", PickCache);
            Button recommend = LayoutUnits.Button("Use recommended settings...", false, 40);
            recommend.Click += delegate
            {
                if (Recommended.Ask(this, store, card, false)) { panel.Fill(); status.Text = "The recommended settings are set."; }
            };
            setupPage.AddBlock(recommend);

            panel = new OptionsPanel(store, card, false);
            panel.Refreshed += RefreshOverview;
#if NIGHTFOX_WEBVIEW
            panel.Refreshed += PublishModern;
#endif

            advancedPage = new LauncherPage();
            advancedPage.Heading("Advanced", "Optional engine switches for experienced users. Leave empty to use NightFox defaults.");
            advancedPage.Note("One NAME=value per line. NIGHTFOX_ and legacy VICTORY_ prefixes are accepted. These switches override the graphical settings.");
            extraBox = LayoutUnits.Field(true);
            extraBox.ScrollBars = ScrollBars.Both; extraBox.WordWrap = false;
            extraBox.Font = Scaling.Font("Consolas", 10f);
            extraBox.Height = LayoutUnits.Px(220);
            extraBox.AccessibleName = "Advanced engine switches";
            extraBox.Text = store.Get("extra", "").Replace("\n", "\r\n");
            extraBox.Leave += delegate { store.Set("extra", extraBox.Text.Replace("\r", "")); store.Save(); RefreshOverview(); };
            advancedPage.AddBlock(extraBox);
            Button saveSwitches = LayoutUnits.Button("Save switches", false, 40);
            saveSwitches.Click += delegate { store.Set("extra", extraBox.Text.Replace("\r", "")); store.Save(); RefreshOverview(); status.Text = "Advanced switches saved."; };
            advancedPage.AddBlock(saveSwitches);

            shell.Workspace.Controls.Add(panel);
            shell.Workspace.Controls.Add(setupPage);
            shell.Workspace.Controls.Add(advancedPage);
            shell.Caption("PLAY");
            shell.Page(Setup, "Overview & setup");
            shell.Caption("SETTINGS");
            for (int i = 0; i < OptionsPanel.Titles.Length; i++) shell.Page(i, OptionsPanel.Titles[i]);
            shell.Page(Advanced, "Advanced");
            shell.Caption("TOOLS");
            shell.AddTool("Controls", delegate { using (ControlsForm f = new ControlsForm(false)) f.ShowDialog(this); });
            shell.AddTool("Open logs", delegate
            {
                try { Directory.CreateDirectory(Store.LogDir); Process.Start("explorer.exe", "\"" + Store.LogDir + "\""); }
                catch (Exception ex) { status.Text = "Could not open logs: " + ex.Message; }
            });
            shell.AddTool("MFG proxy logs", delegate
            {
                try { Directory.CreateDirectory(MfgProxy.Root); Process.Start("explorer.exe", "\"" + MfgProxy.Root + "\""); }
                catch (Exception ex) { status.Text = "Could not open MFG proxy folder: " + ex.Message; }
            });
            shell.AddTool("Desktop shortcut", delegate { status.Text = MakeShortcut() ? "A shortcut to this launcher is on the desktop." : "The shortcut could not be made."; });
            shell.AddTool("About NightFox", delegate { Theme.About(this); });
            shell.Navigate += SelectPage;

            TableLayoutPanel footer = shell.Footer;
            footer.ColumnCount = 2; footer.RowCount = 1;
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LayoutUnits.Px(168)));
            footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            status = LayoutUnits.Field(true);
            status.ReadOnly = true; status.ScrollBars = ScrollBars.Vertical; status.Dock = DockStyle.Fill;
            status.BorderStyle = BorderStyle.None; status.BackColor = footer.BackColor; status.ForeColor = Theme.Dim; status.Font = Theme.Small;
            status.AccessibleName = "Launcher status and errors";
            status.Text = "Ready. Choose your game and settings, then press Play.";
#if NIGHTFOX_WEBVIEW
            status.TextChanged += delegate { PublishModern(); };
#endif
            Button play = LayoutUnits.Button("Play", true, 48);
            play.Dock = DockStyle.Fill; play.Margin = new Padding(LayoutUnits.Px(10), LayoutUnits.Px(3), 0, LayoutUnits.Px(3));
            play.Click += delegate { Play(); };
            footer.Controls.Add(status, 0, 0); footer.Controls.Add(play, 1, 0);
            // Do not assign Play as AcceptButton: Enter in a settings control
            // should not launch the game unexpectedly.
            PreferredWindow(1030, 730, 690, 480);
            SelectPage(Setup);
            watch.Interval = 40;
            watch.Tick += delegate { Watch(); };
            Shown += delegate {
#if NIGHTFOX_WEBVIEW
                if (!nativeOnly && !playAtOnce)
                {
                    // Let the native animation paint before initialization.
                    BeginInvoke(new Action(OpenModern));
                    return;
                }
#endif
                FirstStart();
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
#if NIGHTFOX_WEBVIEW
                if (cleanerBusy) { e.Cancel = true; status.Text = "Speicherbereinigung zuerst abschließen."; PublishModern(); return; }
                if (diagnosticBusy) { e.Cancel = true; status.Text = "Cancel the diagnostic before closing NightFox."; return; }
#endif
                store.Set("extra", extraBox.Text.Replace("\r", ""));
                store.Save();
                if (game != null && !quitting) { e.Cancel = true; Hide(); }
            };
            ShowPaths();
            panel.Fill();
#if NIGHTFOX_WEBVIEW
            if (!nativeOnly && !playAtOnce) PrepareStartupSurface();
#endif
        }

        void SelectPage(int index)
        {
            setupPage.Visible = index == Setup;
            advancedPage.Visible = index == Advanced;
            panel.Visible = index != Setup && index != Advanced;
            if (index == Setup) { RefreshOverview(); setupPage.BringToFront(); }
            else if (index == Advanced) advancedPage.BringToFront();
            else { panel.ShowSection(index); panel.BringToFront(); }
            shell.Select(index);
        }

        void RefreshOverview()
        {
            if (summary == null) return;
            string fg = store.Get("framegen", "0");
            string framegen = fg == "0" ? "Off" : fg == "1" ? "2x DLSS" : fg == "fsr" ? "2x FSR 3" : fg == "lossless" ? "Lossless Scaling" : fg + "x MFG";
            string res = store.Get("resolution", "1440");
            string resolution = res == "1080" ? "1080p" : res == "1440" ? "1440p" : res == "3440" ? "3440 x 1440" : res == "4k" ? "4K" : res;
            string extra = string.IsNullOrWhiteSpace(store.Get("extra", "")) ? "" : "\nAdvanced overrides present.";
            summary.Text = "SAVED CONFIGURATION\n" + resolution + "  |  DLSS: " + store.Get("dlss", "balanced") +
                "\nFrame generation: " + framegen + "  |  MFG: " + (store.Get("mfg_unlocker", "0") == "1" ? "On" : "Off") + extra;
        }

        TextBox PathRow(LauncherPage page, string label, string description, Action pick)
        {
            Panel cardPanel = new Panel(); cardPanel.BackColor = Theme.Panel; cardPanel.Height = LayoutUnits.Px(104);
            Label title = LayoutUnits.Text(label, Theme.Strong, Theme.Text, 24);
            Label note = LayoutUnits.Text(description, Theme.Small, Theme.Dim, 31);
            TextBox t = LayoutUnits.Field(false); t.ReadOnly = true; t.AccessibleName = label;
            Button b = LayoutUnits.Button("Browse...", false, 34); b.AccessibleName = "Browse " + label;
            b.Click += delegate { pick(); };
            cardPanel.Controls.AddRange(new Control[] { title, note, t, b });
            Action arrange = delegate
            {
                int pad = LayoutUnits.Px(13), button = LayoutUnits.Px(95), width = Math.Max(1, cardPanel.ClientSize.Width - 2 * pad);
                title.SetBounds(pad, LayoutUnits.Px(8), width, LayoutUnits.Px(24));
                note.SetBounds(pad, LayoutUnits.Px(33), width, LayoutUnits.Px(31));
                t.Location = new Point(pad, LayoutUnits.Px(65)); t.Width = Math.Max(1, width - button - LayoutUnits.Px(8));
                b.SetBounds(cardPanel.ClientSize.Width - pad - button, LayoutUnits.Px(61), button, LayoutUnits.Px(34));
            };
            cardPanel.Resize += delegate { arrange(); };
            page.AddBlock(cardPanel); arrange();
            return t;
        }

        void ShowPaths()
        {
            string exe = store.Get("game_exe", "");
            gameBox.Text = exe.Length > 0 ? Path.GetDirectoryName(exe) : "(not set)";
            string sl = Settings.StreamlineDir(store);
            streamlineBox.Text = sl.Length > 0 ? sl : "(not set: no DLSS)";
            string cache = Settings.CacheDir(store);
            cacheBox.Text = cache.Length > 0 ? cache : "(default: " + Settings.DefaultCacheDir + ")";
            RefreshOverview();
        }

        void FirstStart()
        {
            if (!File.Exists(Victory))
            {
                status.Text = "nightfox-engine.exe is not beside this launcher. Keep the files of the release together.";
                return;
            }
            string exe = store.Get("game_exe", "");
            if (exe.Length == 0 || !File.Exists(exe))
            {
                MessageBox.Show(this, "Welcome.\n\nChoose the folder that holds your own copy of the title (the folder with its .exe). It is asked once.", "NightFox", MessageBoxButtons.OK, MessageBoxIcon.Information);
                PickGame();
            }
            if (store.Get("shortcut_made", "0") != "1" && File.Exists(store.Get("game_exe", "")))
            {
                if (MakeShortcut()) status.Text = "A shortcut to this launcher was put on the desktop.";
                store.Set("shortcut_made", "1");
                store.Save();
            }
            // Once, at the first start that has a game folder: this PC is looked at and settings are proposed
            // (not when a shortcut starts the game at once).
            if (!playAtOnce && store.Get("recommended_asked", "0") != "1" && File.Exists(store.Get("game_exe", "")))
            {
                store.Set("recommended_asked", "1");
                store.Save();
                if (Recommended.Ask(this, store, card, true)) { panel.Fill(); status.Text = "The recommended settings are set."; }
            }
            if (playAtOnce && File.Exists(store.Get("game_exe", ""))) Play();
        }

        void PickGame()
        {
            while (true)
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.Description = "The folder that holds your own copy of the title (the folder with its .exe).";
                    d.ShowNewFolderButton = false;
                    string now = store.Get("game_exe", "");
                    if (now.Length > 0) d.SelectedPath = Path.GetDirectoryName(now);
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    string exe = Settings.FindExecutable(d.SelectedPath);
                    if (exe != null)
                    {
                        store.Set("game_exe", exe);
                        store.Save();
                        ShowPaths();
                        status.Text = "";
                        return;
                    }
                    if (MessageBox.Show(this, "The title's executable was not found in\n" + d.SelectedPath + "\n(nor one folder below). Choose another folder?", "NightFox", MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry) return;
                }
            }
        }

        // The folder of sl.interposer.dll: the folder given, or below it (an SDK's bin\x64).
        static string InterposerFolder(string folder, int depth)
        {
            try
            {
                if (File.Exists(Path.Combine(folder, "sl.interposer.dll"))) return folder;
                if (depth == 0) return null;
                foreach (string sub in Directory.GetDirectories(folder))
                {
                    string name = Path.GetFileName(sub).ToLowerInvariant();
                    if (name == "development" || name == "arm64" || name == "x86") continue;   // unsigned or other builds
                    string found = InterposerFolder(sub, depth - 1);
                    if (found != null) return found;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        void FindStreamline()
        {
            foreach (string guess in new string[] { Environment.GetEnvironmentVariable("NIGHTFOX_STREAMLINE_DIR"), Environment.GetEnvironmentVariable("VICTORY_STREAMLINE_DIR"), Path.Combine(here, "streamline") })
            {
                if (string.IsNullOrEmpty(guess) || !Directory.Exists(guess)) continue;
                string found = InterposerFolder(guess, 3);
                if (found != null) { store.Set("streamline_dir", found); return; }
            }
            if (!store.Has("dlss")) store.Set("dlss", "off");
        }

        // The folder of the translated shaders and pipelines (several GB): another drive when C: is full.
        void PickCache()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "A folder for NightFox's caches (translated shaders, pipelines: several GB). They are made again there on the next start (once). The old folder (" + Settings.DefaultCacheDir + " unless changed before) can then be deleted by hand. Choose the default folder to go back.";
                d.ShowNewFolderButton = true;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string chosen = Path.GetFullPath(d.SelectedPath);
                bool isDefault = string.Equals(chosen.TrimEnd(Path.DirectorySeparatorChar), Settings.DefaultCacheDir.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
                store.Set("cache_dir", isDefault ? "" : chosen);
                store.Save();
                ShowPaths();
            }
        }

        void PickStreamline()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "The folder of NVIDIA's Streamline SDK (the one you downloaded from NVIDIA and unpacked; its bin\\x64 holds sl.interposer.dll).";
                d.ShowNewFolderButton = false;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string found = InterposerFolder(d.SelectedPath, 3);
                if (found == null)
                {
                    MessageBox.Show(this, "No sl.interposer.dll in that folder or below it.", "NightFox", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                store.Set("streamline_dir", found);
                if (store.Get("dlss", "off") == "off") store.Set("dlss", "balanced");
                store.Save();
                ShowPaths();
                panel.Fill();
            }
        }

        bool MakeShortcut()
        {
            try
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "NightFox.lnk");
                IShellLinkW link = (IShellLinkW)new ShellLinkObject();
                link.SetPath(Application.ExecutablePath);
                link.SetWorkingDirectory(here);
                link.SetDescription("NightFox launcher");
                link.SetIconLocation(Application.ExecutablePath, 0);
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Save(path, false);
                return true;
            }
            catch (Exception) { return false; }
        }

        // ---- preparing and starting ----

        void Play()
        {
            if (game != null || loading != null) return;
#if NIGHTFOX_WEBVIEW
            if (diagnosticBusy || cleanerBusy) return;
#endif
            store.Set("extra", extraBox.Text.Replace("\r", ""));
            store.Save();
            if (store.LastSaveError != null) { status.Text = "Settings could not be saved: " + store.LastSaveError; return; }
            if (!File.Exists(Victory)) { status.Text = "nightfox-engine.exe is not beside this launcher."; return; }
            if (File.Exists(Path.Combine(here, "winmm.dll")))
            {
                MessageBox.Show(this, "A winmm.dll is already beside the normal NightFox engine. Close NightFox and move that manually installed proxy to a backup before using the managed MFG options. NightFox will not remove or overwrite it.", "MFG Unlocker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string exe = store.Get("game_exe", "");
            if (exe.Length == 0 || !File.Exists(exe)) { PickGame(); exe = store.Get("game_exe", ""); if (exe.Length == 0 || !File.Exists(exe)) return; }
            string memory = MemoryCheck.Warning();
            if (memory != null && MessageBox.Show(this, memory, "NightFox", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            bool fetchD3d12 = D3d12Check.Missing(here);
            if (fetchD3d12 && MessageBox.Show(this, D3d12Check.Question, "NightFox", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                status.Text = "On Windows 10 the game needs Microsoft's Direct3D 12 runtime beside nightfox-engine.exe.";
                return;
            }
            Dictionary<string, string> env = Settings.Environment_(store, card);
            string fgProblem = prepareOnly ? null : Settings.FrameGenerationProblem(store, card, env);
            if (!prepareOnly && fgProblem == null && Settings.On(env, "VICTORY_DLSS"))
            {
                string missingDlss = Settings.MissingDlssPlugin(env);
                if (missingDlss != null) fgProblem = "DLSS SDK unvollständig: " + missingDlss;
            }
            if (fgProblem != null)
            {
                status.Text = fgProblem;
                MessageBox.Show(this, fgProblem, "NightFox - Frame Generation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!prepareOnly && Settings.NeedsMfg(env))
            {
                string missing = Settings.MissingMfgPlugin(env);
                if (missing != null)
                {
                    MessageBox.Show(this, "MFG needs a complete NVIDIA Streamline SDK. Missing: " + missing + ". Set the correct Streamline folder, or turn off DLSS Frame Generation.", "MFG Unlocker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (Recommended.GpuScheduling() == 0 &&
                    MessageBox.Show(this, "Windows reports hardware-accelerated GPU scheduling is off. MFG requires HAGS: enable it under Windows Settings > System > Display > Graphics and restart Windows. Continue anyway?", "MFG Unlocker", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            }
            env["VICTORY_GAME_DIR"] = Path.GetDirectoryName(exe);
            string console = Settings.SeriesS(store) ? "series-s" : "series-x";
            cancelled = false;
            skipWarm = false;
            loading = new LoadingForm();
            loading.Skipped += delegate { skipWarm = true; };
            loading.Cancelled += delegate
            {
                cancelled = true;
                // The worker observes cancellation even before its next tool
                // starts. Only the already-started game needs a separate stop.
                Process running = game;
                if (running != null) ThreadPool.QueueUserWorkItem(delegate { EndProcess(running); });
            };
            loading.Show();
            Hide();
            Thread t = new Thread(delegate() { Prepare(exe, console, env, fetchD3d12); });
            t.IsBackground = true;
            t.Start();
        }

        void Ui(Action a)
        {
            try { if (IsHandleCreated) BeginInvoke(a); }
            catch (InvalidOperationException) { }
        }

        void Stage(string stage, string detail, int done, int total)
        {
            Ui(delegate { if (loading != null) loading.Show_(stage, detail, done, total); });
        }

        // (Worker thread.) Shaders, pipelines, then the title.
        void Prepare(string exe, string console, Dictionary<string, string> env, bool fetchD3d12)
        {
            try
            {
                Directory.CreateDirectory(Store.LogDir);
                if (fetchD3d12)
                {
                    Stage("Fetching Microsoft's Direct3D 12 runtime", "Windows 10 needs it: about 20 MB from nuget.org, once.", -1, 0);
                    int got = RunTool("get-d3d12", env, Path.Combine(Store.LogDir, "get-d3d12.log"), delegate(string line) { }, null, 240000, delegate { return cancelled; });
                    if (cancelled) { Ui(delegate { BackToLauncher("Cancelled."); }); return; }
                    if (got != 0 || D3d12Check.Missing(here)) { Ui(delegate { BackToLauncher("Microsoft's Direct3D 12 runtime could not be fetched (see get-d3d12.log under Logs)."); }); return; }
                }
                if (!prepareOnly && Settings.NeedsMfg(env))
                {
                    Stage("Checking MFG Unlocker", "Optional third-party mod from GitHub; download once, SHA-256 checked.", -1, 0);
                    int got = RunTool("get-mfg", env, Path.Combine(Store.LogDir, "get-mfg.log"), delegate(string line) { }, null, 360000, delegate { return cancelled; });
                    if (cancelled) { Ui(delegate { BackToLauncher("Cancelled."); }); return; }
                    if (got != 0) { Ui(delegate { BackToLauncher("MFG Unlocker could not be verified/downloaded (Logs: get-mfg.log). Turn MFG off, or select FSR 3, and try again."); }); return; }
#if NIGHTFOX_WEBVIEW
                    Ui(delegate { RememberVerifiedCache(true); });
#endif
                }
                Dictionary<string, string> toolEnv = new Dictionary<string, string>(env, StringComparer.OrdinalIgnoreCase);
                toolEnv.Remove("VICTORY_MFG_WINMM_PROXY");
                // The tools cannot ask the card as a run does: NVIDIA and Intel cards run waves of
                // 32 lanes, AMD cards the console's 64.
                if (!card.Amd) toolEnv["VICTORY_HOST_WAVE"] = "32";
                FileInfo layer = new FileInfo(Victory);
                List<string> parts = new List<string>();
                foreach (KeyValuePair<string, string> p in toolEnv)
                    if (Array.IndexOf(Settings.NotOfShaders, p.Key.ToUpperInvariant()) < 0) parts.Add(p.Key + "=" + p.Value);
                parts.Sort(StringComparer.Ordinal);
                string stamp = layer.Length + " " + layer.LastWriteTimeUtc.Ticks + " " + Path.GetDirectoryName(exe) + " " + string.Join(" ", parts.ToArray());
                string stampFile = Path.Combine(Store.Dir, "prepared.txt");
                string before = File.Exists(stampFile) ? File.ReadAllText(stampFile) : "";
                string prepLog = Path.Combine(Store.LogDir, "prepare.log");
                File.WriteAllText(prepLog, "");
                DateTime began = DateTime.Now;
                if (before != stamp)
                {
                    int total = 0;
                    int.TryParse(store.Get("shader_total", "0"), out total);
                    // The supported build has 25,758 (before a first pass has counted them here).
                    if (total == 0) total = 25758;
                    int last = 0;
                    Stage("Translating the title's shaders", "Once per version of NightFox and set of switches: a few minutes.", -1, 0);
                    int code = RunTool("shaders \"" + Path.GetDirectoryName(exe) + "\"", toolEnv, prepLog, delegate(string line)
                    {
                        Match m = Regex.Match(line, @"^(\d+) shaders in the cache");
                        if (!m.Success) return;
                        last = int.Parse(m.Groups[1].Value);
                        Stage("Translating the title's shaders", string.Format("{0:N0} shaders done, {1:0} s. Once per version of NightFox and set of switches.", last, (DateTime.Now - began).TotalSeconds), last, total);
                    }, null, 0, delegate { return cancelled; });
                    if (cancelled) { Ui(delegate { BackToLauncher("Cancelled."); }); return; }
                    if (code != 0) { Ui(delegate { BackToLauncher("The shaders could not be translated (see prepare.log under Logs). Is the game folder right?"); }); return; }
                    File.WriteAllText(stampFile, stamp);
                    if (last > 0) { int t = last; Ui(delegate { store.Set("shader_total", t.ToString()); store.Save(); }); }
                }
                began = DateTime.Now;
                Stage("Compiling pipelines", "Those earlier runs asked for. Seconds; much longer after an update of NightFox or of the graphics driver.", -1, 0);
                int known = -1;
                Ui(delegate { if (loading != null) loading.CanSkip(!prepareOnly); });
                int warmCode = RunTool("warm", toolEnv, prepLog, delegate(string line)
                {
                    Match k = Regex.Match(line, @"^(\d+) pipelines known");
                    if (k.Success) known = int.Parse(k.Groups[1].Value);
                    Match m = Regex.Match(line, @"^(\d+) of (\d+), ");
                    if (!m.Success) return;
                    int done = int.Parse(m.Groups[1].Value), all = int.Parse(m.Groups[2].Value);
                    double spent = (DateTime.Now - began).TotalSeconds;
                    double left = done > 0 ? spent * (all - done) / done : 0;
                    string rest = left >= 90 ? string.Format("about {0:0} minutes left", left / 60) : string.Format("about {0:0} s left", left);
                    string slow = left >= 600 ? " The graphics driver is compiling them anew (after an update, or the first time from this folder). Skip starts the game now; they are then compiled as scenes need them, with a slow picture at first." : "";
                    Stage("Compiling pipelines", string.Format("{0:N0} of {1:N0}, {2}.", done, all, rest) + slow, done, all);
                }, null, 0, delegate { return cancelled || skipWarm; });
                Ui(delegate { if (loading != null) loading.CanSkip(false); });
                if (cancelled) { Ui(delegate { BackToLauncher("Cancelled."); }); return; }
                if (warmCode != 0)
                    File.AppendAllText(prepLog, "\r\n# Pipeline preparation " + (skipWarm ? "skipped by user" : "ended with code " + warmCode) + ".\r\n");
                if (prepareOnly)
                {
                    Ui(delegate {
                        if (loading != null) { loading.Close(); loading = null; }
                        Environment.ExitCode = warmCode == 0 ? 0 : 1;
                        Application.Exit();
                    });
                    return;
                }
                Stage("Starting the title", known == 0
                    ? "First run on this PC: every scene compiles its pipelines the first time it is shown. The first scene keeps the loading picture while they are made (up to two minutes); later ones can be slow and miss objects for about a minute. This is remembered; the next start compiles them here, ahead. F1 while playing: settings."
                    : "The window appears in about half a minute. F1 while playing: settings, restart, quit.", -1, 0);
                string engine = Victory;
                Dictionary<string, string> launchEnv = new Dictionary<string, string>(env, StringComparer.OrdinalIgnoreCase);
                // Only the actual game process, never get-mfg, shaders or warm,
                // runs from the proxy directory. Retain the original working
                // directory for existing config files and relative user paths.
                launchEnv.Remove("VICTORY_MFG_WINMM_PROXY");
                bool proxy = MfgProxy.Use(store, launchEnv);
                if (proxy)
                {
                    Stage("Preparing WinMM MFG proxy", "Verifying the optional DLL and isolated NightFox engine.", -1, 0);
                    engine = MfgProxy.Prepare(engine, here);
                    launchEnv["VICTORY_MFG_WINMM_PROXY"] = "1";
                    File.AppendAllText(Path.Combine(Store.LogDir, "get-mfg.log"), "\r\nWinMM proxy runtime: " + Path.GetDirectoryName(engine) + "\r\n");
                }
                if (cancelled) { Ui(delegate { BackToLauncher("Cancelled."); }); return; }
                if (Settings.NeedsMfg(launchEnv))
                {
                    Stage("MFG-Einstellungen vorbereiten", "Follow game und Spiel-FG-Freigabe werden vor dem Prozessstart gesetzt.", -1, 0);
                    MfgProxy.ConfigureLaunch(store, card, launchEnv, engine, proxy, Path.Combine(Store.LogDir, "get-mfg.log"));
                }
                if (cancelled) { Ui(delegate { BackToLauncher("Cancelled."); }); return; }
                Ui(delegate { Start(exe, console, launchEnv, engine); });
            }
            catch (Exception e)
            {
                string text = e.Message;
                Ui(delegate { BackToLauncher("Could not prepare: " + text); });
            }
        }

        static ProcessStartInfo Info(string exe, string arguments, string folder, Dictionary<string, string> env)
        {
            ProcessStartInfo i = new ProcessStartInfo(exe, arguments);
            i.UseShellExecute = false; i.CreateNoWindow = true;
            i.RedirectStandardOutput = true; i.RedirectStandardError = true;
            i.StandardOutputEncoding = Encoding.UTF8; i.StandardErrorEncoding = Encoding.UTF8;
            i.WorkingDirectory = folder;
            // Switches left over in this session do not reach the run.
            List<string> old = new List<string>();
            foreach (System.Collections.DictionaryEntry e in i.EnvironmentVariables)
                if (e.Key.ToString().StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase) || e.Key.ToString().StartsWith("NIGHTFOX_", StringComparison.OrdinalIgnoreCase) || e.Key.ToString().StartsWith("RTX_MFG_", StringComparison.OrdinalIgnoreCase)) old.Add(e.Key.ToString());
            foreach (string k in old) i.EnvironmentVariables.Remove(k);
            foreach (KeyValuePair<string, string> p in env) i.EnvironmentVariables[p.Key] = p.Value;
            return i;
        }

        int RunTool(string arguments, Dictionary<string, string> env, string logFile, Action<string> line,
            string engineOverride = null, int timeoutMilliseconds = 0, Func<bool> stopRequested = null)
        {
            if (stopRequested != null && stopRequested()) return -2;
            object gate = new object();
            using (StreamWriter w = new StreamWriter(logFile, true, new UTF8Encoding(false)))
            using (Process p = new Process())
            {
                w.AutoFlush = true;
                p.StartInfo = Info(engineOverride ?? Victory, arguments, here, env);
                int ended = 0;
                bool accepting = true, started = false;
                string outputError = null;
                DataReceivedEventHandler on = delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null) { Interlocked.Increment(ref ended); return; }
                    lock (gate)
                    {
                        if (!accepting) return;
                        try { w.WriteLine(e.Data); line(e.Data); }
                        catch (Exception ex) { outputError = ex.Message; }
                    }
                };
                p.OutputDataReceived += on;
                p.ErrorDataReceived += on;
                w.WriteLine("> " + (engineOverride ?? Victory) + " " + arguments);
                try
                {
                    if (stopRequested != null && stopRequested()) return -2;
                    started = p.Start();
                    if (!started) return -1;
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    Stopwatch elapsed = Stopwatch.StartNew();
                    while (!p.WaitForExit(150))
                    {
                        if (stopRequested != null && stopRequested())
                        {
                            EndProcess(p);
                            lock (gate) { w.WriteLine("Operation cancelled."); }
                            return -2;
                        }
                        if (timeoutMilliseconds > 0 && elapsed.ElapsedMilliseconds >= timeoutMilliseconds)
                        {
                            EndProcess(p);
                            lock (gate) { w.WriteLine("Error: process timed out."); }
                            return -1;
                        }
                    }
                    // Process.WaitForExit() without a timeout also waits for
                    // redirected pipes, which a child downloader can keep open.
                    // Give both readers a bounded drain and fail closed if the
                    // output cannot be fully captured (especially for MFG).
                    Stopwatch drain = Stopwatch.StartNew();
                    while (Interlocked.CompareExchange(ref ended, 0, 0) < 2 && drain.ElapsedMilliseconds < 5000)
                    {
                        if (stopRequested != null && stopRequested()) return -2;
                        Thread.Sleep(20);
                    }
                    lock (gate)
                    {
                        if (outputError != null)
                            throw new IOException("Unable to capture complete process output: " + outputError);
                        if (Interlocked.CompareExchange(ref ended, 0, 0) < 2)
                        {
                            w.WriteLine("Error: child process output did not close in time.");
                            return -1;
                        }
                    }
                    return p.ExitCode;
                }
                catch
                {
                    if (started) EndProcess(p);
                    throw;
                }
                finally
                {
                    lock (gate) { accepting = false; }
                    try { p.CancelOutputRead(); p.CancelErrorRead(); } catch (InvalidOperationException) { }
                    p.OutputDataReceived -= on; p.ErrorDataReceived -= on;
                }
            }
        }

        // Ends a tool or the game. The processes `victory warm` starts end by themselves at their
        // next line once the one that started them is gone.
        static void EndProcess(Process p)
        {
            if (p == null) return;
            try
            {
                if (p.HasExited) return;
                p.Kill();
                p.WaitForExit(5000);
            }
            catch (Exception) { }
        }

        void Start(string exe, string console, Dictionary<string, string> env, string engine)
        {
            if (cancelled) { BackToLauncher("Cancelled."); return; }
            try
            {
                // Retain session logs. The explicit scoped cleaner protects
                // the newest eight and requires confirmation for older files.
                // A capture trigger left by an earlier run (the layer watches the file and does not remove it) would
                // capture this run's first frame, and a run takes one capture: F2 then did nothing (2026-11-29).
                try { File.Delete(Path.Combine(Settings.CaptureDir, "go")); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                logPath = Path.Combine(Store.LogDir, "nightfox-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".log");
                log = new StreamWriter(logPath, false, new UTF8Encoding(false));
                log.AutoFlush = true;
                List<string> parts = new List<string>();
                foreach (KeyValuePair<string, string> p in env) if (p.Key != "VICTORY_GAME_DIR") parts.Add(p.Key + "=" + p.Value);
                parts.Sort(StringComparer.Ordinal);
                log.WriteLine("# launcher " + Application.ProductVersion + "; card: " + card.Name + string.Format(" {0:0.#} GB", card.Gb) + "; console=" + console + "; display=" + store.Get("display", "fullscreen") + "; switches: " + string.Join(" ", parts.ToArray()));
                Process p2 = new Process();
                log.WriteLine("# engine: " + engine);
                p2.StartInfo = Info(engine, "run \"" + exe + "\" --console " + console + " --execute", here, env);
                StreamWriter w = log;
                DataReceivedEventHandler on = delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    if (e.Data.StartsWith("victory-key ", StringComparison.Ordinal))
                    {
                        string key = e.Data.Substring(12).Trim();
                        Ui(delegate { GameKey(key); });
                    }
                    lock (w) { try { w.WriteLine(e.Data); } catch (ObjectDisposedException) { } }
                };
                p2.OutputDataReceived += on;
                p2.ErrorDataReceived += on;
                try
                {
                    if (!p2.Start()) throw new IOException("NightFox engine process did not start.");
                    game = p2;
                    p2.BeginOutputReadLine(); p2.BeginErrorReadLine();
                }
                catch
                {
                    if (game == p2) { EndProcess(p2); game = null; }
                    p2.Dispose();
                    throw;
                }
                SetPriority();
                window = IntPtr.Zero;
                watch.Start();
            }
            catch (Exception e)
            {
                BackToLauncher("The title could not be started: " + e.Message);
            }
        }

        void BackToLauncher(string text)
        {
            watch.Stop();
            if (loading != null) { loading.Close(); loading = null; }
            if (menu != null) { menu.Close(); menu = null; }
            if (game != null) { try { game.Dispose(); } catch (Exception) { } game = null; }
            if (log != null) { lock (log) { log.Dispose(); } log = null; }
            window = IntPtr.Zero;
            status.Text = text;
            panel.Fill();
            Show();
            Activate();
        }

        // The last "Error: ..." line the game wrote, with a space in front; "" if none.
        string LastError()
        {
            try
            {
                // Never wait on redirected child pipes on the UI thread.
                // Inspect only the recent portion of the current log.
                string found = "";
                using (FileStream f = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader r = new StreamReader(f))
                {
                    if (f.Length > 65536) { f.Seek(-65536, SeekOrigin.End); r.ReadLine(); }
                    string line;
                    while ((line = r.ReadLine()) != null)
                        if (line.StartsWith("Error: ", StringComparison.Ordinal)) found = line.Substring(7);
                }
                return found.Length > 0 ? "\n\n" + found + "\n\n" : "";
            }
            catch (Exception) { return ""; }
        }

        // ---- while the title runs (every 40 ms) ----

        void Watch()
        {
            if (game == null) return;
            if (game.HasExited)
            {
                int code = 0;
                try { code = game.ExitCode; } catch (InvalidOperationException) { }
                if (quitting) { Application.Exit(); return; }
                BackToLauncher(window == IntPtr.Zero
                    ? "The title ended before its window appeared (code " + code + ")." + LastError() + " The rest is at the end of the newest log (Logs)."
                    : "The title ended (code " + code + "). Log: " + Path.GetFileName(logPath));
                return;
            }
            if (window == IntPtr.Zero)
            {
                game.Refresh();
                IntPtr h = game.MainWindowHandle;
                if (h == IntPtr.Zero) return;
                window = h;
                if (loading != null) { loading.Close(); loading = null; }
            }
        }

        // A key the game's window was given (its line "victory-key F1" on standard output).
        void GameKey(string key)
        {
            if (game == null) return;
            if (key == "F1")
            {
                if (menu != null && menu.Visible) CloseMenu();
                else OpenMenu();
            }
            // F2 (diagnostics build): the frame being drawn is saved.
            else if (key == "F2" && Settings.Diag(store))
            {
                try
                {
                    Directory.CreateDirectory(Settings.CaptureDir);
                    File.WriteAllText(Path.Combine(Settings.CaptureDir, "go"), "go");
                    File.AppendAllText(Path.Combine(Settings.CaptureDir, "notes.txt"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " F2, log " + Path.GetFileName(logPath) + "\r\n");
                }
                catch (IOException) { }
            }
        }

        void SetPriority()
        {
            if (game == null) return;
            try
            {
                string p = store.Get("priority", "normal");
                game.PriorityClass = p == "high" ? ProcessPriorityClass.High : p == "above" ? ProcessPriorityClass.AboveNormal : ProcessPriorityClass.Normal;
            }
            catch (Exception) { }
        }

        void OpenMenu()
        {
            if (menu == null)
            {
                menu = new MenuForm(store, card);
                menu.Back += CloseMenu;
                menu.Changed += delegate(Opt o)
                {
                    if (o.Key == "priority") SetPriority();
                };
                menu.Restart += delegate { RestartGame(); };
                menu.Quit += delegate { quitting = true; EndGame(); };
            }
            menu.Refill();
            PlaceMenu();
            menu.Show();
            menu.Activate();
        }

        void PlaceMenu()
        {
            Rectangle m = window != IntPtr.Zero ? Screen.FromHandle(window).WorkingArea : Screen.PrimaryScreen.WorkingArea;
            menu.FitWindow(m);
            menu.Location = new Point(m.Left + (m.Width - menu.Width) / 2, m.Top + (m.Height - menu.Height) / 2);
        }

        void CloseMenu()
        {
            if (menu != null) menu.Hide();
            if (window != IntPtr.Zero) Native.SetForegroundWindow(window);
        }

        // Asks the window to close, then ends the process (the title has no way out of its own).
        void EndGame()
        {
            if (menu != null) menu.Hide();
            Process p = game;
            if (p == null) return;
            try
            {
                if (!p.HasExited) { p.CloseMainWindow(); if (!p.WaitForExit(2500)) EndProcess(p); p.WaitForExit(5000); }
            }
            catch (Exception) { }
        }

        void RestartGame()
        {
            EndGame();
            BackToLauncher("");
            Play();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool first;
            using (Mutex one = new Mutex(true, "NightFoxLauncher-7c1e", out first))
            {
                if (!first)
                {
                    MessageBox.Show("NightFox is running already (press F1 in the game for its settings).", "NightFox", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.Run(new MainForm(args));
            }
        }
    }
}

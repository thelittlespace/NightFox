// NightFox scoped storage cleaner, adapted from the VIP-Manager cleaner's
// scan/select/revalidate model (app/cleanup.go, ui/cleaner.js).
// No arbitrary paths, recursive deletion, cache eviction or RAM/VRAM trimming.
// C# 5 / .NET Framework 4.8; local Windows files only.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace NightFox
{
    internal sealed class StorageCleaner
    {
        const int Limit = 200, EntryLimit = 2000, KeepLogs = 8;
        const long HashBudget = 512L * 1024 * 1024, FileLimit = 128L * 1024 * 1024;
        const uint DirectoryFlag = 0x10, Reparse = 0x400, ReadOnly = 1, SystemFlag = 4;
        const uint ReadAccess = 0x80000000, DeleteAccess = 0x00010000, AttributesAccess = 0x80;
        const uint OpenExisting = 3, OpenReparse = 0x00200000, BackupSemantics = 0x02000000;
        static readonly Regex LogName = new Regex(@"^nightfox-\d{8}-\d{6}(?:-\d{3})?\.log$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex StageName = new Regex(@"^\.mfg-[0-9a-f]{32}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        readonly string home, logs, mfg, partName, cache;
        readonly string[] protectedPaths;
        readonly Func<bool> engineRunning;

        [StructLayout(LayoutKind.Sequential)]
        struct NativeTime { public uint low, high; public long Ticks { get { return (long)(((ulong)high << 32) | low); } } }
        [StructLayout(LayoutKind.Sequential)]
        struct FileInfoNative
        {
            public uint attributes;
            public NativeTime created, accessed, written;
            public uint volume, sizeHigh, sizeLow, links, indexHigh, indexLow;
            public long Size { get { return (long)(((ulong)sizeHigh << 32) | sizeLow); } }
            public string Identity { get { return volume + ":" + indexHigh + ":" + indexLow; } }
            public string Stamp { get { return Identity + ":" + attributes + ":" + links + ":" + Size + ":" + created.Ticks + ":" + written.Ticks; } }
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfoNative info);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle file, int infoClass, ref byte info, uint size);

        static SafeFileHandle Open(string path, uint access, uint share, uint flags)
        {
            SafeFileHandle h = CreateFileW(path, access, share, IntPtr.Zero, OpenExisting, flags | OpenReparse, IntPtr.Zero);
            if (h.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                h.Dispose();
                throw new IOException("Datei oder Ordner nicht sicher zu öffnen: " + path + " (" + new Win32Exception(error).Message + ")");
            }
            return h;
        }

        static FileInfoNative Info(SafeFileHandle h)
        {
            FileInfoNative result;
            if (!GetFileInformationByHandle(h, out result))
                throw new IOException(new Win32Exception(Marshal.GetLastWin32Error()).Message);
            return result;
        }

        // Pin every ancestor without FILE_SHARE_DELETE. Open reparse points
        // themselves and reject them, rather than following junctions/symlinks.
        // This also prevents a checked parent from being renamed during deletion.
        sealed class PinnedDirectory : IDisposable
        {
            readonly List<SafeFileHandle> handles = new List<SafeFileHandle>();
            public string Identity { get; private set; }
            public PinnedDirectory(string path)
            {
                path = Path.GetFullPath(path);
                string root = Path.GetPathRoot(path);
                if (root == null || root.Length != 3 || root[1] != ':')
                    throw new IOException("Nur lokale Laufwerkspfade werden bereinigt.");
                DriveInfo drive = new DriveInfo(root);
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady || !string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Sichere Bereinigung ist nur auf lokalen NTFS-Festplatten möglich.");
                var ids = new List<string>();
                try
                {
                    string current = root;
                    Pin(current, ids);
                    foreach (string component in path.Substring(root.Length).Split(new char[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        current = Path.Combine(current, component);
                        Pin(current, ids);
                    }
                    Identity = string.Join("/", ids.ToArray());
                }
                catch { Dispose(); throw; }
            }
            void Pin(string path, List<string> ids)
            {
                SafeFileHandle h = Open(path, AttributesAccess, 3, BackupSemantics);
                handles.Add(h);
                FileInfoNative info = Info(h);
                if ((info.attributes & (DirectoryFlag | Reparse)) != DirectoryFlag)
                    throw new IOException("Verknüpfter oder nicht regulärer Ordner bleibt geschützt: " + path);
                ids.Add(info.Identity);
            }
            public void Dispose()
            {
                for (int i = handles.Count - 1; i >= 0; i--) handles[i].Dispose();
                handles.Clear();
            }
        }

        sealed class HeldFile : IDisposable
        {
            readonly PinnedDirectory parent;
            readonly SafeFileHandle handle;
            public readonly FileStream stream;
            public readonly FileInfoNative info;
            public string ParentIdentity { get { return parent.Identity; } }

            public HeldFile(string path, bool deleting)
            {
                parent = new PinnedDirectory(Path.GetDirectoryName(path));
                try
                {
                    handle = Open(path, ReadAccess | (deleting ? DeleteAccess : 0), 0, 0);
                    info = Info(handle);
                    if ((info.attributes & (DirectoryFlag | Reparse | ReadOnly | SystemFlag | 0x1000)) != 0 || info.links != 1)
                        throw new IOException("Verknüpfte, geschützte oder mehrfach verlinkte Datei.");
                    stream = new FileStream(handle, FileAccess.Read);
                }
                catch { Dispose(); throw; }
            }

            public string Digest()
            {
                stream.Position = 0;
                using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream));
            }

            public bool IsSessionLog()
            {
                byte[] prefix = new byte[128];
                stream.Position = 0;
                int n = stream.Read(prefix, 0, prefix.Length);
                return Encoding.UTF8.GetString(prefix, 0, n).TrimStart('\uFEFF').StartsWith("# launcher ", StringComparison.Ordinal);
            }

            public void Delete()
            {
                // Delete the exact previously checked open handle, not a path
                // that could have been replaced between validation and deletion.
                byte yes = 1;
                if (!SetFileInformationByHandle(handle, 4, ref yes, 1))
                    throw new IOException(new Win32Exception(Marshal.GetLastWin32Error()).Message);
            }

            public void Dispose()
            {
                if (stream != null) stream.Dispose();
                if (handle != null) handle.Dispose();
                parent.Dispose();
            }
        }

        public sealed class Item
        {
            public string id, path, category, modified, reason;
            public long bytes;
            internal string stamp, digest, parents;
        }
        public sealed class Volume
        {
            public string path, drive;
            public long total, available;
            public bool known;
        }
        public sealed class CacheUsage
        {
            public bool known, complete;
            public long bytes;
            public int files;
            public string notice;
        }
        public sealed class Scan
        {
            public string scanId, scannedAt, expiresAt, notice;
            public bool complete;
            public List<Item> items = new List<Item>();
            public List<Volume> volumes = new List<Volume>();
            public CacheUsage cacheUsage;
            internal DateTime started, expires;
        }
        public sealed class Result
        {
            public bool ok;
            public string auditPath;
            public int removedFiles;
            public long removedBytes;
            public List<Item> removed = new List<Item>();
            public List<string> errors = new List<string>();
            public List<Volume> before, after;
            public CacheUsage cacheUsage;
        }

        public StorageCleaner(string home, string mfgVersionDirectory, string cachePath, IEnumerable<string> protect, Func<bool> running)
        {
            this.home = Path.GetFullPath(home);
            logs = Path.GetFullPath(Path.Combine(this.home, "logs"));
            mfg = Path.GetFullPath(mfgVersionDirectory);
            string version = Path.GetFileName(mfg);
            if (!Regex.IsMatch(version, @"^v\d+\.\d+\.\d+$")) throw new IOException("Unbekannter MFG-Cache.");
            partName = "MFGUnlocker-" + version + ".zip.part";
            cache = Path.GetFullPath(cachePath);
            var paths = new List<string>();
            paths.Add(cache);
            foreach (string p in protect) if (!string.IsNullOrWhiteSpace(p)) paths.Add(Path.GetFullPath(p));
            protectedPaths = paths.ToArray();
            engineRunning = running;
        }

        bool Protected(string path)
        {
            foreach (string p in protectedPaths)
            {
                string prefix = p.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                if (string.Equals(p, path, StringComparison.OrdinalIgnoreCase) || path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
        void Idle()
        {
            if (engineRunning != null && engineRunning()) throw new InvalidOperationException("Eine NightFox-Engine läuft. Beende sie vor der Speicherbereinigung.");
        }

        public static bool EngineRunning()
        {
            foreach (string name in new string[] { "nightfox-engine", "nightfox-engine-diag" })
            {
                Process[] processes = Process.GetProcessesByName(name);
                try { if (processes.Length != 0) return true; }
                finally { foreach (Process p in processes) p.Dispose(); }
            }
            return false;
        }

        public List<Volume> Volumes()
        {
            var result = new List<Volume>();
            foreach (string path in new string[] { logs, cache, mfg })
            {
                var volume = new Volume { path = path, drive = Path.GetPathRoot(path) };
                try
                {
                    DriveInfo drive = new DriveInfo(volume.drive);
                    if (drive.IsReady) { volume.total = drive.TotalSize; volume.available = drive.AvailableFreeSpace; volume.known = true; }
                }
                catch (Exception) { }
                result.Add(volume);
            }
            return result;
        }

        // Cache accounting is intentionally read-only and separate from
        // candidates. Bound traversal; report a partial lower bound instead
        // of claiming exact usage on large or inaccessible cache trees.
        CacheUsage InspectCache()
        {
            var usage = new CacheUsage { complete = true, notice = "" };
            if (!Directory.Exists(cache)) { usage.complete = false; usage.notice = "Cache nicht gefunden oder nicht lesbar."; return usage; }
            var queue = new Queue<string>();
            queue.Enqueue(cache);
            Stopwatch timer = Stopwatch.StartNew();
            int remaining = 12000;
            try
            {
                using (var rootPin = new PinnedDirectory(cache))
                {
                    usage.known = true;
                    while (queue.Count > 0)
                    {
                        if (remaining <= 0 || timer.ElapsedMilliseconds >= 2500)
                        {
                            usage.complete = false;
                            break;
                        }
                        string dir = queue.Dequeue();
                        try
                        {
                            using (var pin = new PinnedDirectory(dir))
                            {
                                foreach (string entry in Directory.EnumerateFileSystemEntries(dir))
                                {
                                    if (--remaining < 0 || timer.ElapsedMilliseconds >= 2500)
                                    {
                                        usage.complete = false;
                                        break;
                                    }
                                    try
                                    {
                                        FileAttributes attrs = File.GetAttributes(entry);
                                        if ((attrs & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                                        {
                                            usage.complete = false;
                                            continue;
                                        }
                                        if ((attrs & FileAttributes.Directory) != 0) { queue.Enqueue(entry); continue; }
                                        // No file content is opened or hashed for cache
                                        // accounting. The handle is metadata-only.
                                        using (SafeFileHandle handle = Open(entry, AttributesAccess, 7, 0))
                                        {
                                            FileInfoNative info = Info(handle);
                                            if ((info.attributes & (DirectoryFlag | Reparse | 0x1000)) != 0 || info.Size < 0)
                                            { usage.complete = false; continue; }
                                            usage.bytes = checked(usage.bytes + info.Size);
                                            usage.files++;
                                        }
                                    }
                                    catch (IOException) { usage.complete = false; }
                                    catch (UnauthorizedAccessException) { usage.complete = false; }
                                    catch (OverflowException) { usage.complete = false; return usage; }
                                }
                            }
                        }
                        catch (IOException) { usage.complete = false; }
                        catch (UnauthorizedAccessException) { usage.complete = false; }
                    }
                }
            }
            catch (Exception) { usage.complete = false; }
            usage.notice = usage.complete
                ? "Logische Größen regulärer Cache-Dateien. Der Cache bleibt geschützt."
                : "Teilprüfung: Zeit-/Dateigrenze oder nicht lesbare bzw. verknüpfte Einträge. Nur erfasste Dateigrößen.";
            return usage;
        }

        static List<string> Entries(string dir, ref int remaining)
        {
            var result = new List<string>();
            foreach (string path in Directory.EnumerateFileSystemEntries(dir))
            {
                if (--remaining < 0) throw new IOException("Zu viele Dateien für eine vollständige sichere Prüfung. Keine Auswahl freigegeben.");
                result.Add(path);
            }
            return result;
        }

        static bool OldEnough(FileInfoNative info, DateTime now, int days)
        {
            long cutoff = now.AddDays(-days).ToFileTimeUtc();
            return info.written.Ticks > 0 && info.created.Ticks > 0 && info.written.Ticks <= cutoff && info.created.Ticks <= cutoff;
        }

        // The installer uses this same lock, exclusively, throughout its work.
        // A missing, linked or busy lock protects the entire MFG category.
        static SafeFileHandle TryInstallerLock(string dir)
        {
            SafeFileHandle h = null;
            try
            {
                h = Open(Path.Combine(dir, ".install.lock"), ReadAccess, 0, 0);
                FileInfoNative info = Info(h);
                if ((info.attributes & (DirectoryFlag | Reparse)) != 0 || info.links != 1) { h.Dispose(); return null; }
                return h;
            }
            catch (IOException) { if (h != null) h.Dispose(); return null; }
        }

        sealed class Collection : IDisposable
        {
            public Scan scan = new Scan();
            public readonly Dictionary<string, HeldFile> held = new Dictionary<string, HeldFile>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, Item> byPath = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
            public PinnedDirectory mfgPin;
            public SafeFileHandle mfgLock;
            public int remaining = EntryLimit, skipped;
            public long budget = HashBudget;
            public void Dispose()
            {
                foreach (HeldFile h in held.Values) h.Dispose();
                held.Clear();
                if (mfgLock != null) mfgLock.Dispose();
                if (mfgPin != null) mfgPin.Dispose();
            }
        }

        void Inspect(Collection c, string path, string category, DateTime now, HashSet<string> wanted, ref int validLogs)
        {
            Idle();
            if (Protected(path)) { c.skipped++; return; }
            HeldFile h = null;
            bool retained = false;
            try
            {
                h = new HeldFile(path, wanted != null && wanted.Contains(path));
                if (category == "logs")
                {
                    if (!h.IsSessionLog()) { c.skipped++; return; }
                    if (++validLogs <= KeepLogs) return;
                }
                if (!OldEnough(h.info, now, category == "logs" ? 30 : 7)) return;
                if (h.info.Size < 0 || h.info.Size > FileLimit) { c.skipped++; return; }
                if (c.scan.items.Count >= Limit || h.info.Size > c.budget)
                    throw new InvalidOperationException("Prüfgrenze erreicht. Keine unvollständige Auswahl freigegeben.");
                c.budget -= h.info.Size;
                var item = new Item {
                    id = Guid.NewGuid().ToString("N"), path = path, category = category,
                    bytes = h.info.Size, modified = DateTime.FromFileTimeUtc(h.info.written.Ticks).ToString("o"),
                    reason = category == "logs" ? "Abgeschlossene Sitzung, mindestens 30 Tage alt" : "Verwaister MFG-ZIP-Download, mindestens 7 Tage alt",
                    stamp = h.info.Stamp, parents = h.ParentIdentity, digest = h.Digest()
                };
                c.scan.items.Add(item);
                c.byPath.Add(path, item);
                if (wanted != null && wanted.Contains(path)) { c.held.Add(path, h); retained = true; }
            }
            catch (IOException) { c.skipped++; }
            catch (UnauthorizedAccessException) { c.skipped++; }
            finally { if (h != null && !retained) h.Dispose(); }
        }

        Collection Collect(DateTime now, HashSet<string> wanted)
        {
            Idle();
            var c = new Collection();
            try
            {
                c.scan.started = now;
                c.scan.expires = now.AddMinutes(5);
                c.scan.scannedAt = now.ToString("o");
                c.scan.expiresAt = c.scan.expires.ToString("o");
                c.scan.scanId = Guid.NewGuid().ToString("N");
                c.scan.volumes = Volumes();
                if (wanted == null) c.scan.cacheUsage = InspectCache();
                int validLogs = 0;
                if (Directory.Exists(logs))
                {
                    using (var pin = new PinnedDirectory(logs))
                    {
                        var entries = Entries(logs, ref c.remaining);
                        entries.Sort(delegate(string a, string b) { return StringComparer.OrdinalIgnoreCase.Compare(b, a); });
                        foreach (string path in entries)
                            if (LogName.IsMatch(Path.GetFileName(path))) Inspect(c, path, "logs", now, wanted, ref validLogs);
                    }
                }
                string note = "";
                if (Directory.Exists(mfg))
                {
                    c.mfgPin = new PinnedDirectory(mfg);
                    c.mfgLock = TryInstallerLock(mfg);
                    if (c.mfgLock == null) note = "MFG-Ordner nicht freigegeben (Installationssperre fehlt oder ist aktiv). ";
                    else
                    {
                        foreach (string stage in Entries(mfg, ref c.remaining))
                        {
                            if (!StageName.IsMatch(Path.GetFileName(stage)) || !Directory.Exists(stage)) continue;
                            try
                            {
                                using (var stagePin = new PinnedDirectory(stage))
                                {
                                    string path = Path.Combine(stage, partName);
                                    if (File.Exists(path)) Inspect(c, path, "downloads", now, wanted, ref validLogs);
                                }
                            }
                            catch (IOException) { c.skipped++; }
                            catch (UnauthorizedAccessException) { c.skipped++; }
                        }
                    }
                }
                Idle();
                c.scan.notice = note + (c.skipped > 0 ? c.skipped + " nicht eindeutig sichere, geschützte, zu große oder belegte Dateien/Ordner ausgelassen." : "Nur eindeutig zugeordnete Dateien geprüft.");
                c.scan.complete = true;
                return c;
            }
            catch { c.Dispose(); throw; }
        }

        public Scan ScanFiles(DateTime now)
        {
            using (Collection c = Collect(now, null)) return c.scan;
        }

        public Result DeleteSelection(Scan scan, string scanId, string[] ids, DateTime now)
        {
            if (scan == null || !scan.complete || scan.scanId != scanId || now < scan.started || now >= scan.expires)
                throw new InvalidOperationException("Scan fehlt, ist abgelaufen oder die Systemzeit wurde geändert. Bitte neu scannen.");
            if (ids == null || ids.Length == 0 || ids.Length > Limit) throw new InvalidOperationException("Keine gültige Auswahl.");
            var requested = new HashSet<string>(ids, StringComparer.Ordinal);
            var originals = new List<Item>();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Item item in scan.items) if (requested.Remove(item.id)) { originals.Add(item); paths.Add(item.path); }
            if (requested.Count != 0 || originals.Count != ids.Length) throw new InvalidOperationException("Unbekannte oder doppelte Dateiauswahl.");
            using (Collection c = Collect(now, paths))
            {
                // Check the whole selection before touching any file. All
                // selected handles (and parents) remain exclusively pinned.
                foreach (Item original in originals)
                {
                    Item fresh;
                    if (!c.byPath.TryGetValue(original.path, out fresh) || !c.held.ContainsKey(original.path) ||
                        fresh.stamp != original.stamp || fresh.digest != original.digest || fresh.parents != original.parents)
                        throw new InvalidOperationException("Auswahl hat sich geändert oder ist geschützt. Keine Datei gelöscht; bitte neu scannen.");
                }
                Idle();
                if (DateTime.UtcNow < scan.started || DateTime.UtcNow >= scan.expires)
                    throw new InvalidOperationException("Scan ist während der erneuten Prüfung abgelaufen. Keine Datei gelöscht.");
                var result = new Result { before = Volumes(), cacheUsage = scan.cacheUsage };
                // A new audit file is created only after the full preflight.
                // Flush intent before each irreversible action, even if the
                // launcher crashes before it can display the result.
                using (var auditPin = new PinnedDirectory(home))
                {
                    result.auditPath = Path.Combine(home, "cleaner-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") + ".log");
                    using (var auditFile = new FileStream(result.auditPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                    using (var audit = new StreamWriter(auditFile, new UTF8Encoding(false), 4096, true))
                    {
                        audit.WriteLine("# NightFox storage cleanup " + DateTime.UtcNow.ToString("o"));
                        audit.WriteLine("scan " + scanId);
                        foreach (Item original in originals) audit.WriteLine("planned " + original.bytes + " " + original.path);
                        audit.Flush(); auditFile.Flush(true);
                        foreach (Item original in originals)
                        {
                            try
                            {
                                Idle();
                                audit.WriteLine("attempt " + original.path);
                                audit.Flush(); auditFile.Flush(true);
                                HeldFile held = c.held[original.path];
                                held.Delete();
                                held.Dispose();
                                c.held.Remove(original.path);
                                result.removed.Add(original);
                                result.removedFiles++;
                                result.removedBytes += original.bytes;
                                audit.WriteLine("removed " + original.bytes + " " + original.path);
                                audit.Flush(); auditFile.Flush(true);
                            }
                            catch (Exception ex)
                            {
                                result.errors.Add(Path.GetFileName(original.path) + ": " + ex.Message);
                                break;
                            }
                        }
                        try
                        {
                            foreach (string error in result.errors) audit.WriteLine("error " + error);
                            audit.WriteLine("finished " + result.removedFiles + " files, " + result.removedBytes + " logical bytes");
                            audit.Flush(); auditFile.Flush(true);
                        }
                        catch (Exception ex) { result.errors.Add("Bereinigungsbericht: " + ex.Message); }
                    }
                }
                result.ok = result.errors.Count == 0 && result.removedFiles == originals.Count;
                result.after = Volumes();
                return result;
            }
        }
    }
}

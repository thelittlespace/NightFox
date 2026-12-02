// Windows-only, synthetic files under a unique temporary directory.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace NightFox
{
    static class StorageCleanerTests
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern bool CreateHardLinkW(string newName, string existingName, IntPtr reserved);
        static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
        static void Fail(Action a) { bool failed = false; try { a(); } catch (Exception) { failed = true; } Assert(failed, "Expected rejection"); }
        static void Old(string file, string content, DateTime now, int days)
        {
            File.WriteAllText(file, content);
            File.SetCreationTimeUtc(file, now.AddDays(-days));
            File.SetLastWriteTimeUtc(file, now.AddDays(-days));
        }
        static int Main()
        {
            string root = Path.Combine(Path.GetTempPath(), "nightfox-cleaner-test-" + Guid.NewGuid().ToString("N"));
            string logs = Path.Combine(root, "logs"), mfg = Path.Combine(root, "mfg-unlocker", "v1.7.2"), cache = Path.Combine(root, "cache");
            string stage = Path.Combine(mfg, ".mfg-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(logs); Directory.CreateDirectory(stage); Directory.CreateDirectory(cache);
            try
            {
                DateTime now = DateTime.UtcNow;
                bool running = false;
                var cleaner = new StorageCleaner(root, mfg, cache, new string[0], delegate { return running; });
                var oldLogs = new List<string>();
                for (int i = 0; i < 10; i++)
                {
                    string file = Path.Combine(logs, "nightfox-" + now.AddDays(-50 + i).ToString("yyyyMMdd") + "-120000.log");
                    Old(file, "# launcher test\nsession " + i, now, 45);
                    oldLogs.Add(file);
                }
                string recent = Path.Combine(logs, "nightfox-" + now.ToString("yyyyMMdd") + "-120000.log");
                Old(recent, "# launcher test\nrecent", now, 1);
                string unknown = Path.Combine(logs, "unknown.log"), fixedLog = Path.Combine(logs, "mfg-test.log");
                string dll = Path.Combine(mfg, "MFGUnlocker.dll"), part = Path.Combine(stage, "MFGUnlocker-v1.7.2.zip.part");
                Old(unknown, "unknown", now, 90); Old(fixedLog, "current diagnostic", now, 90);
                Old(dll, "protected fixture", now, 90); Old(part, "incomplete download", now, 10);
                File.WriteAllText(Path.Combine(mfg, ".install.lock"), "");
                File.WriteAllText(Path.Combine(cache, "shader.bin"), "protected");
                StorageCleaner.Scan scan = cleaner.ScanFiles(now);
                Assert(scan.complete && scan.items.Count == 4, "Expected three old logs and one partial download");
                Assert(scan.cacheUsage != null && scan.cacheUsage.known && scan.cacheUsage.complete &&
                    scan.cacheUsage.files == 1 && scan.cacheUsage.bytes == new FileInfo(Path.Combine(cache, "shader.bin")).Length, "Read-only cache accounting failed");
                Assert(scan.items.All(x => x.path != unknown && x.path != fixedLog && x.path != dll && x.path != recent), "Protected file was selectable");
                Assert(scan.items.Count(x => x.category == "downloads") == 1, "MFG category wrong");
                string[] all = scan.items.Select(x => x.id).ToArray();
                Fail(delegate { cleaner.DeleteSelection(scan, "wrong", all, now); });
                Fail(delegate { cleaner.DeleteSelection(scan, scan.scanId, all, now.AddMinutes(6)); });
                Fail(delegate { cleaner.DeleteSelection(scan, scan.scanId, new string[] { "unknown" }, now); });
                Fail(delegate { cleaner.DeleteSelection(scan, scan.scanId, new string[] { all[0], all[0] }, now); });
                running = true;
                Fail(delegate { cleaner.ScanFiles(now); });
                Fail(delegate { cleaner.DeleteSelection(scan, scan.scanId, all, now); });
                running = false;
                StorageCleaner.Item changed = scan.items.First(x => x.category == "logs");
                File.AppendAllText(changed.path, "changed");
                File.SetLastWriteTimeUtc(changed.path, now.AddDays(-45));
                Fail(delegate { cleaner.DeleteSelection(scan, scan.scanId, all, now); });
                Assert(File.Exists(part) && File.Exists(oldLogs[0]), "Stale selection removed a different file");
                using (FileStream held = File.Open(Path.Combine(mfg, ".install.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Assert(cleaner.ScanFiles(now).items.All(x => x.category != "downloads"), "Busy installer not protected");
                var protectedCleaner = new StorageCleaner(root, mfg, cache, new string[] { logs }, delegate { return false; });
                Assert(protectedCleaner.ScanFiles(now).items.All(x => x.category != "logs"), "Custom path overlap not protected");
                scan = cleaner.ScanFiles(now);
                StorageCleaner.Item linked = scan.items.First(x => x.category == "logs");
                string hardlink = Path.Combine(root, "hardlink-fixture.txt");
                Assert(CreateHardLinkW(hardlink, linked.path, IntPtr.Zero), "Hardlink test fixture failed");
                Fail(delegate { cleaner.DeleteSelection(scan, scan.scanId, scan.items.Select(x => x.id).ToArray(), now); });
                Assert(File.Exists(hardlink) && File.Exists(part), "Linked or unrelated file was removed");
                Assert(cleaner.ScanFiles(now).items.All(x => x.path != linked.path), "Hardlink selectable");
                File.Delete(hardlink);
                scan = cleaner.ScanFiles(now);
                StorageCleaner.Item locked = scan.items.First(x => x.category == "logs");
                using (FileStream held = File.Open(locked.path, FileMode.Open, FileAccess.Read, FileShare.None))
                    Fail(delegate { cleaner.DeleteSelection(scan, scan.scanId, scan.items.Select(x => x.id).ToArray(), now); });
                Assert(File.Exists(part), "Locked selection removed other item");
                scan = cleaner.ScanFiles(now);
                string moved = Path.Combine(root, "previous-logs");
                Directory.Move(logs, moved);
                Directory.CreateDirectory(logs);
                foreach (string file in Directory.GetFiles(moved)) File.Move(file, Path.Combine(logs, Path.GetFileName(file)));
                Fail(delegate { cleaner.DeleteSelection(scan, scan.scanId, scan.items.Select(x => x.id).ToArray(), now); });
                Assert(File.Exists(part), "Parent replacement removed another item");
                scan = cleaner.ScanFiles(now);
                StorageCleaner.Item selected = scan.items.First(x => x.category == "downloads");
                StorageCleaner.Result result = cleaner.DeleteSelection(scan, scan.scanId, new string[] { selected.id }, now);
                Assert(result.ok && result.removedFiles == 1 && !File.Exists(part), "Selected part was not removed");
                Assert(File.Exists(dll) && File.Exists(fixedLog) && File.Exists(unknown) && File.Exists(recent) && File.Exists(Path.Combine(cache, "shader.bin")), "Protected data lost");
                Assert(oldLogs.All(File.Exists), "Unselected session log removed");
                Assert(File.Exists(result.auditPath) && File.ReadAllText(result.auditPath).Contains("finished 1 files"), "Audit report missing");
                scan = cleaner.ScanFiles(now);
                StorageCleaner.Item oldLog = scan.items.First(x => x.category == "logs");
                result = cleaner.DeleteSelection(scan, scan.scanId, new string[] { oldLog.id }, now);
                Assert(result.ok && !File.Exists(oldLog.path) && oldLogs.Count(File.Exists) == 9, "Individual session log deletion failed");
                Console.WriteLine("NightFox storage cleaner tests passed.");
                return 0;
            }
            finally { Directory.Delete(root, true); }
        }
    }
}

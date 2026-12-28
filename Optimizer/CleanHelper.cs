using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Optimizer {
    internal static class CleanHelper {
        [DllImport("Shell32.dll")]
        static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, RecycleFlag dwFlags);

        // SYSTEM FOLDERS
        internal static readonly string System32Folder = Environment.GetFolderPath(Environment.SpecialFolder.System);
        internal static readonly string TempFolder = Path.GetTempPath();
        internal static readonly string ProfileAppDataRoaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        internal static readonly string ProgramData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        internal static readonly string ProfileAppDataLocal = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        //internal static readonly string ProfileAppDataLocalLow = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + "Low";
        //internal static readonly string OSDrive = System32Folder.Substring(0, 3);
        internal static readonly string OSDriveWindows = Environment.GetEnvironmentVariable("WINDIR", EnvironmentVariableTarget.Machine);

        // INTERNET EXPLORER CACHE
        static string[] ieCache =
        {
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Windows\\INetCache\\IE"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Windows\\WebCache.old")
        };

        // CHROME FOLDERS
        static string chromeFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData\\Local\\Google\\Chrome\\User Data");
        static string[] chromeUserDataCacheDirs = { "Default\\Cache", "Default\\Code Cache\\", "Default\\GPUCache\\", "ShaderCache", "Default\\Service Worker\\CacheStorage\\", "Default\\Service Worker\\ScriptCache\\", "GrShaderCache\\GPUCache\\", "Default\\File System\\", "Default\\JumpListIconsMostVisited\\", "Default\\JumpListIconsRecentClosed\\", "Default\\Service Worker\\Database" };
        static string chromePasswordsDir = Path.Combine(ProfileAppDataLocal, "Google\\Chrome\\User Data\\Default\\Login Data");
        static string[] chromeSessionDirs =
        {
            Path.Combine(ProfileAppDataLocal, "Google\\Chrome\\User Data\\Default\\Sessions"),
            Path.Combine(ProfileAppDataLocal, "Google\\Chrome\\User Data\\Default\\Session Storage"),
            Path.Combine(ProfileAppDataLocal, "Google\\Chrome\\User Data\\Default\\Extension State"),
        };
        static string[] chromeCookiesDirs =
        {
            Path.Combine(ProfileAppDataLocal, "Google\\Chrome\\User Data\\Default\\IndexedDB"),
            Path.Combine(ProfileAppDataLocal, "Google\\Chrome\\User Data\\Default\\Cookies"),
            Path.Combine(ProfileAppDataLocal, "Google\\Chrome\\User Data\\Default\\Cookies-journal")
        };
        static string[] chromeHistoryDirs =
        {
            Path.Combine(ProfileAppDataLocal, "Google\\Chrome\\User Data\\Default\\History"),
            Path.Combine(ProfileAppDataLocal, "Google\\Chrome\\User Data\\Default\\History Provider Cache"),
            Path.Combine(ProfileAppDataLocal, "Google\\Chrome\\User Data\\Default\\History-journal")
        };

        // FIREFOX FOLDERS
        static string firefoxRoaming = Path.Combine(ProfileAppDataRoaming, "Mozilla\\Firefox\\Profiles");
        static string firefoxLocal = Path.Combine(ProfileAppDataLocal, "Mozilla\\Firefox\\Profiles");

        // EDGE FOLDERS
        static string edgeHistory = Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\History");
        static string[] edgeCookies =
        {
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\Cookies"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\IndexedDB"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\Local Storage")
        };
        static string[] edgeSession =
        {
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\Sessions"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\Session Storage"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\Extension State"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\Local Extension Settings"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\Local Storage")
        };
        static string[] edgeCache =
        {
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\Cache"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\Code Cache"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\GPUCache"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\ShaderCache"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\Service Worker\\CacheStorage"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\Service Worker\\ScriptCache"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\GrShaderCache\\GPUCache"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\Service Worker\\Database"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\Service Worker"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\LocalCache"),
            Path.Combine(ProfileAppDataLocal, "Microsoft\\Edge\\User Data\\Default\\#!001\\Cache")
        };

        // BRAVE FOLDERS
        static string braveFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData\\Local\\BraveSoftware\\Brave-Browser\\User Data");
        static string[] braveUserDataCacheDirs = { "Default\\Cache", "Default\\Code Cache\\", "Default\\GPUCache\\", "ShaderCache", "Default\\Service Worker\\CacheStorage\\", "Default\\Service Worker\\ScriptCache\\", "GrShaderCache\\GPUCache\\", "Default\\File System\\", "Default\\JumpListIconsMostVisited\\", "Default\\JumpListIconsRecentClosed\\", "Default\\Service Worker\\Database" };
        static string bravePasswordsDir = Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\Login Data");
        static string[] braveSessionDirs =
        {
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\Sessions"),
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\Session Storage"),
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\Extension State"),
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\Local Storage"),
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\IndexedDB"),
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\Service Worker")
        };
        static string[] braveCookiesDirs =
        {
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\IndexedDB"),
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\Cookies"),
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\Cookies-journal"),
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\Local Storage")
        };
        static string[] braveHistoryDirs =
        {
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\History"),
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\History Provider Cache"),
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\History-journal"),
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\Top Sites"),
            Path.Combine(ProfileAppDataLocal, "BraveSoftware\\Brave-Browser\\User Data\\Default\\Visited Links")
        };


        internal static readonly object SyncRoot = new object();
        internal static readonly List<string> PreviewCleanList = new List<string>();

        static readonly HashSet<string> _previewPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> _previewFailureLocations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly List<string> _previewFailureDetails = new List<string>();
        const int MaxPreviewFailureDetails = 20;
        const int MaxCleanFailureDetails = 20;

        internal sealed class CleanOperationResult {
            internal readonly List<string> DeletedPaths = new List<string>();
            internal readonly List<string> Failures = new List<string>();
            internal int FailureCount { get; private set; }
            internal int AlreadyMissing;

            internal bool AddFailure(string details)
            {
                FailureCount++;
                if (Failures.Count >= MaxCleanFailureDetails) return false;
                Failures.Add(details);
                return true;
            }
        }

        struct CleanTarget {
            internal string Path;
            internal FileAttributes Attributes;
            internal int Depth;
        }

        internal static int PreviewFailureCount
        {
            get { lock (SyncRoot) return _previewFailureLocations.Count; }
        }

        internal static string[] GetPreviewFailureDetails()
        {
            lock (SyncRoot) return _previewFailureDetails.ToArray();
        }

        internal static void ResetPreviewState()
        {
            lock (SyncRoot)
            {
                PreviewCleanList.Clear();
                _previewPaths.Clear();
                _previewFailureLocations.Clear();
                _previewFailureDetails.Clear();
            }
        }

        static void AddPreviewPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            lock (SyncRoot)
            {
                if (_previewPaths.Add(path)) PreviewCleanList.Add(path);
            }
        }

        internal static void RecordPreviewFailure(string location, Exception ex)
        {
            string key = string.IsNullOrWhiteSpace(location) ? "<unknown>" : location;
            string details = key + ": " + (ex == null ? "The location could not be inspected." : ex.GetType().Name + ": " + ex.Message);
            lock (SyncRoot)
            {
                if (!_previewFailureLocations.Add(key)) return;
                if (_previewFailureDetails.Count < MaxPreviewFailureDetails)
                {
                    _previewFailureDetails.Add(details);
                }
            }
        }

        internal static void TryPreview(string scope, Action preview)
        {
            try
            {
                preview();
            }
            catch (Exception ex)
            {
                RecordPreviewFailure(scope, ex);
            }
        }

        internal static void PreviewFolder(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                RecordPreviewFailure("<empty path>", new ArgumentException("The cleanup path is empty."));
                return;
            }

            FileAttributes rootAttributes;
            try
            {
                rootAttributes = File.GetAttributes(path);
            }
            catch (FileNotFoundException) { return; }
            catch (DirectoryNotFoundException) { return; }
            catch (Exception ex)
            {
                RecordPreviewFailure(path, ex);
                return;
            }

            if ((rootAttributes & FileAttributes.ReparsePoint) != 0)
            {
                RecordPreviewFailure(path, new IOException("Skipped a reparse-point target to avoid traversing outside the selected location."));
                return;
            }

            if ((rootAttributes & FileAttributes.Directory) == 0)
            {
                AddPreviewPath(path);
                return;
            }

            // Stream each directory rather than materializing every FileInfo/DirectoryInfo at once.
            // This keeps memory use bounded for large temporary folders and avoids following junctions.
            Stack<string> pending = new Stack<string>();
            pending.Push(path);
            while (pending.Count > 0)
            {
                string current = pending.Pop();

                try
                {
                    foreach (string file in Directory.EnumerateFiles(current, "*", SearchOption.TopDirectoryOnly))
                    {
                        AddPreviewPath(file);
                    }
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                catch (Exception ex)
                {
                    RecordPreviewFailure(current, ex);
                }

                try
                {
                    foreach (string directory in Directory.EnumerateDirectories(current, "*", SearchOption.TopDirectoryOnly))
                    {
                        FileAttributes attributes;
                        try
                        {
                            attributes = File.GetAttributes(directory);
                        }
                        catch (FileNotFoundException) { continue; }
                        catch (DirectoryNotFoundException) { continue; }
                        catch (Exception ex)
                        {
                            RecordPreviewFailure(directory, ex);
                            continue;
                        }

                        if ((attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            RecordPreviewFailure(directory, new IOException("Skipped a reparse-point directory to avoid traversing outside the selected location."));
                            continue;
                        }

                        AddPreviewPath(directory);
                        pending.Push(directory);
                    }
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                catch (Exception ex)
                {
                    RecordPreviewFailure(current, ex);
                }
            }
        }

        internal static CleanOperationResult Clean()
        {
            string[] targets;
            lock (SyncRoot) targets = PreviewCleanList.ToArray();
            return Clean(targets);
        }

        internal static CleanOperationResult Clean(IEnumerable<string> paths)
        {
            string[] targetSnapshot = paths == null
                ? new string[0]
                : paths.Where(path => !string.IsNullOrWhiteSpace(path))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            if (targetSnapshot.Length == 0) return new CleanOperationResult();

            ActivityLogScope activity = ActivityLogService.BeginGroup(
                "cleaner.delete", "Clean selected files",
                "Processed " + targetSnapshot.Length + " selected Cleaner targets.",
                "Cleaner", ActivityLogService.IsRecording ? "Programmatic" : "Manual");
            Exception failure = null;
            try
            {
                ActivityLogService.MarkNonRestorable("Permanent file deletion", "Selected Cleaner targets",
                    "Files and directories are permanently deleted. No file-content recovery snapshot is captured. Selected targets: " + targetSnapshot.Length + ".");
                CleanOperationResult result = CleanCore(targetSnapshot);
                if (result.FailureCount > 0)
                {
                    failure = new InvalidOperationException("One or more Cleaner targets could not be removed.");
                    ActivityLogService.MarkFailure("Clean selected files", failure.Message +
                        " Deleted: " + result.DeletedPaths.Count + "; failed: " + result.FailureCount +
                        "; already missing: " + result.AlreadyMissing + ".");
                }
                return result;
            }
            catch (Exception ex)
            {
                failure = ex;
                ActivityLogService.MarkFailure("Clean selected files", ex.Message);
                throw;
            }
            finally
            {
                if (activity != null) activity.Complete(failure);
            }
        }

        static CleanOperationResult CleanCore(IEnumerable<string> paths)
        {
            CleanOperationResult result = new CleanOperationResult();
            if (paths == null) return result;

            string[] pathSnapshot;
            try
            {
                pathSnapshot = paths
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }
            catch (Exception ex)
            {
                AddCleanFailure(result, "<cleanup targets>", ex);
                return result;
            }

            // Work from an immutable snapshot. The shared preview lock must not be held while
            // inspecting or deleting files, otherwise a long cleanup blocks unrelated preview work.
            List<CleanTarget> targets = new List<CleanTarget>();
            foreach (string path in pathSnapshot)
            {
                FileAttributes attributes;
                try
                {
                    attributes = File.GetAttributes(path);
                }
                catch (FileNotFoundException) { result.AlreadyMissing++; continue; }
                catch (DirectoryNotFoundException) { result.AlreadyMissing++; continue; }
                catch (Exception ex)
                {
                    AddCleanFailure(result, path, ex);
                    continue;
                }

                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    AddCleanFailure(result, path, new IOException("Refusing to delete a reparse-point target."));
                    continue;
                }

                targets.Add(new CleanTarget
                {
                    Path = path,
                    Attributes = attributes,
                    Depth = GetPathDepth(path)
                });
            }

            // Delete files before directories, then remove child directories before their parents.
            // Keep this ordering in the shared helper so UI and silent/profile cleanup behave alike.
            foreach (CleanTarget target in targets
                .OrderBy(x => (x.Attributes & FileAttributes.Directory) != 0 ? 1 : 0)
                .ThenByDescending(x => (x.Attributes & FileAttributes.Directory) != 0 ? x.Depth : 0)
                .ThenBy(x => x.Path, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if ((target.Attributes & FileAttributes.Directory) != 0) Directory.Delete(target.Path);
                    else File.Delete(target.Path);
                }
                catch (FileNotFoundException) { result.AlreadyMissing++; continue; }
                catch (DirectoryNotFoundException) { result.AlreadyMissing++; continue; }
                catch (Exception ex)
                {
                    AddCleanFailure(result, target.Path, ex);
                    continue;
                }

                try
                {
                    File.GetAttributes(target.Path);
                    AddCleanFailure(result, target.Path, new IOException("The target still exists after the delete operation."));
                }
                catch (FileNotFoundException) { result.DeletedPaths.Add(target.Path); }
                catch (DirectoryNotFoundException) { result.DeletedPaths.Add(target.Path); }
                catch (Exception ex)
                {
                    AddCleanFailure(result, target.Path, new IOException("Could not verify whether the target was removed: " + ex.Message, ex));
                }
            }

            if (result.FailureCount > result.Failures.Count)
            {
                Logger.LogError("CleanHelper.Clean", string.Format("Additional cleanup failures not shown: {0}.", result.FailureCount - result.Failures.Count), string.Empty);
            }
            return result;
        }

        static int GetPathDepth(string path)
        {
            int depth = 0;
            foreach (char character in path)
            {
                if (character == '\\' || character == '/') depth++;
            }
            return depth;
        }

        static void AddCleanFailure(CleanOperationResult result, string path, Exception ex)
        {
            string details = path + ": " + (ex == null ? "The item could not be removed." : ex.Message);
            if (result.AddFailure(details))
            {
                Logger.LogError("CleanHelper.Clean", details, ex == null ? string.Empty : ex.StackTrace);
            }
        }

        internal static void EmptyRecycleBin()
        {
            ActivityLogScope activity = ActivityLogService.BeginGroup(
                "cleaner.recycle-bin", "Empty Recycle Bin",
                "Permanently removed items from the Windows Recycle Bin.",
                "Cleaner", ActivityLogService.IsRecording ? "Programmatic" : "Manual");
            Exception failure = null;
            try
            {
                ActivityLogService.MarkNonRestorable("Recycle Bin deletion", "Windows Recycle Bin",
                    "Emptying the Recycle Bin permanently deletes its contents. Optimizer does not retain file recovery data.");
                int result = SHEmptyRecycleBin(IntPtr.Zero, null, RecycleFlag.SHERB_NOSOUND | RecycleFlag.SHERB_NOCONFIRMATION);
                if (result < 0) Marshal.ThrowExceptionForHR(result);
            }
            catch (Exception ex)
            {
                failure = ex;
                ActivityLogService.MarkFailure("Empty Recycle Bin", ex.Message);
                throw;
            }
            finally
            {
                if (activity != null) activity.Complete(failure);
            }
        }

        internal static void PreviewTemp()
        {
            PreviewFolder(TempFolder);
        }

        internal static void PreviewMinidumps()
        {
            PreviewFolder(Path.Combine(OSDriveWindows, "Minidump"));
        }

        internal static void PreviewErrorReports()
        {
            PreviewFolder(Path.Combine(ProfileAppDataLocal, "Microsoft\\Windows\\WER\\ReportArchive"));
            PreviewFolder(Path.Combine(ProfileAppDataLocal, "Microsoft\\Windows\\WER\\ReportQueue"));
            PreviewFolder(Path.Combine(ProfileAppDataLocal, "Microsoft\\Windows\\WER\\Temp"));
            PreviewFolder(Path.Combine(ProfileAppDataLocal, "Microsoft\\Windows\\WER\\ERC"));
            PreviewFolder(Path.Combine(ProgramData, "Microsoft\\Windows\\WER\\ReportArchive"));
            PreviewFolder(Path.Combine(ProgramData, "Microsoft\\Windows\\WER\\ReportQueue"));
            PreviewFolder(Path.Combine(ProgramData, "Microsoft\\Windows\\WER\\Temp"));
            PreviewFolder(Path.Combine(ProgramData, "Microsoft\\Windows\\WER\\ERC"));
        }

        internal static void PreviewEdgeClean(bool cache, bool cookies, bool seachHistory, bool session)
        {
            if (cache)
            {
                foreach (string x in edgeCache)
                {
                    PreviewFolder(x);
                }
            }

            if (cookies)
            {
                foreach (string x in edgeCookies)
                {
                    PreviewFolder(x);
                }
            }

            if (seachHistory)
            {
                PreviewFolder(edgeHistory);
            }

            if (session)
            {
                foreach (string x in edgeSession)
                {
                    PreviewFolder(x);
                }
            }
        }

        internal static void PreviewInternetExplorerCache()
        {
            foreach (string x in ieCache)
            {
                PreviewFolder(x);
            }
        }

        static string[] GetSubdirectoriesIfPresent(string path)
        {
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(path);
            }
            catch (FileNotFoundException) { return new string[0]; }
            catch (DirectoryNotFoundException) { return new string[0]; }
            catch (Exception ex)
            {
                RecordPreviewFailure(path, ex);
                return new string[0];
            }

            if ((attributes & FileAttributes.Directory) == 0)
            {
                RecordPreviewFailure(path, new IOException("Expected a directory while inspecting browser profiles."));
                return new string[0];
            }

            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                RecordPreviewFailure(path, new IOException("Skipped a reparse-point directory to avoid traversing outside the selected location."));
                return new string[0];
            }

            List<string> directories = new List<string>();
            try
            {
                foreach (string directory in Directory.EnumerateDirectories(path, "*", SearchOption.TopDirectoryOnly))
                {
                    try
                    {
                        FileAttributes childAttributes = File.GetAttributes(directory);
                        if ((childAttributes & FileAttributes.ReparsePoint) != 0)
                        {
                            RecordPreviewFailure(directory, new IOException("Skipped a reparse-point browser profile directory."));
                            continue;
                        }
                        directories.Add(directory);
                    }
                    catch (FileNotFoundException) { }
                    catch (DirectoryNotFoundException) { }
                    catch (Exception ex)
                    {
                        RecordPreviewFailure(directory, ex);
                    }
                }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception ex)
            {
                RecordPreviewFailure(path, ex);
            }

            return directories.ToArray();
        }

        internal static void PreviewFireFoxClean(bool cache, bool cookies, bool searchHistory)
        {
            foreach (string x in GetSubdirectoriesIfPresent(firefoxRoaming))
            {
                if (x.IndexOf("release", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (cookies) PreviewFolder(Path.Combine(x, "cookies.sqlite"));
                    if (searchHistory) PreviewFolder(Path.Combine(x, "places.sqlite"));
                    if (cache) PreviewFolder(Path.Combine(x, "shader-cache"));
                }
            }

            if (cache)
            {
                foreach (string x in GetSubdirectoriesIfPresent(firefoxLocal))
                {
                    if (x.IndexOf("release", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        PreviewFolder(Path.Combine(x, "cache2"));
                    }
                }
            }
        }

        internal static void PreviewBraveClean(bool cache, bool cookies, bool searchHistory, bool session, bool passwords)
        {
            if (cache)
            {
                foreach (string x in braveUserDataCacheDirs)
                {
                    PreviewFolder(Path.Combine(braveFolder, x));
                }
            }

            if (session)
            {
                foreach (string x in braveSessionDirs)
                {
                    PreviewFolder(x);
                }
            }

            if (cookies)
            {
                foreach (string x in braveCookiesDirs)
                {
                    PreviewFolder(x);
                }
            }

            if (searchHistory)
            {
                foreach (string x in braveHistoryDirs)
                {
                    PreviewFolder(x);
                }
            }

            if (passwords)
            {
                PreviewFolder(bravePasswordsDir);
            }
        }

        internal static void PreviewChromeClean(bool cache, bool cookies, bool searchHistory, bool session, bool passwords)
        {
            if (cache)
            {
                foreach (string x in chromeUserDataCacheDirs)
                {
                    PreviewFolder(Path.Combine(chromeFolder, x));
                }
            }

            if (session)
            {
                foreach (string x in chromeSessionDirs)
                {
                    PreviewFolder(x);
                }
            }

            if (cookies)
            {
                foreach (string x in chromeCookiesDirs)
                {
                    PreviewFolder(x);
                }
            }

            if (searchHistory)
            {
                foreach (string x in chromeHistoryDirs)
                {
                    PreviewFolder(x);
                }
            }

            if (passwords)
            {
                PreviewFolder(chromePasswordsDir);
            }
        }
    }
}

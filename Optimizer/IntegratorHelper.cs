using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace Optimizer {
    public static class IntegratorHelper {
        internal static string FolderDefaultIcon = @"%systemroot%\system32\imageres.dll,-112";

        private const string GeneratedShortcutPathValue = "OptimizerShortcutPath";
        private const string GeneratedIconPathValue = "OptimizerIconPath";
        private const uint ShellChangeAssociationChanged = 0x08000000;
        private const uint ShellChangeNotifyIdList = 0x0000;

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr iconHandle);

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLinkCoClass
        {
        }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int maximumPath, IntPtr findData, uint flags);
            void GetIDList(out IntPtr itemIdList);
            void SetIDList(IntPtr itemIdList);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder description, int maximumName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string description);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder directory, int maximumPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int maximumPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
            void GetHotkey(out short hotkey);
            void SetHotkey(short hotkey);
            void GetShowCmd(out int showCommand);
            void SetShowCmd(int showCommand);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder iconPath, int maximumPath, out int iconIndex);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iconIndex);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pathRelative, uint reserved);
            void Resolve(IntPtr windowHandle, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        [ComImport, Guid("0000010B-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPersistFile
        {
            void GetClassID(out Guid classId);
            void IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string fileName, uint mode);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string fileName, [MarshalAs(UnmanagedType.Bool)] bool remember);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string fileName);
            void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string fileName);
        }

        private const string AppPathsRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\App Paths";

        internal static void CreateCustomCommand(string file, string keyword)
        {
            if (string.IsNullOrWhiteSpace(file) || string.IsNullOrWhiteSpace(keyword))
                throw new ArgumentException("An executable path and keyword are required.");

            string fullPath = Path.GetFullPath(file.Trim().Trim('"'));
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("The selected executable could not be found.", fullPath);

            keyword = keyword.Trim();
            if (keyword.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || keyword.IndexOf('\\') >= 0 || keyword.IndexOf('/') >= 0)
                throw new ArgumentException("The Run Dialog keyword is invalid.", "keyword");

            if (!keyword.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                keyword += ".exe";

            // App Paths supports per-user registration. Prefer HKCU so creating a Run
            // keyword does not require Optimizer to run elevated.
            using (RegistryKey rootKey = ActivityRegistry.CreateSubKey(Registry.CurrentUser, AppPathsRegistryPath, RegistryKeyPermissionCheck.ReadWriteSubTree))
            using (RegistryKey key = rootKey == null ? null : ActivityRegistry.CreateSubKey(rootKey, keyword, RegistryKeyPermissionCheck.ReadWriteSubTree))
            {
                if (key == null)
                    throw new UnauthorizedAccessException("Windows did not allow creation of the Run Dialog command.");

                ActivityRegistry.SetValue(key, "Path", Path.GetDirectoryName(fullPath) ?? string.Empty, RegistryValueKind.String);
                ActivityRegistry.SetValue(key, string.Empty, fullPath, RegistryValueKind.String);
            }
        }

        internal static List<string> GetCustomCommands()
        {
            HashSet<string> commands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ReadCustomCommands(Registry.CurrentUser, commands);
            ReadCustomCommands(Registry.LocalMachine, commands);

            List<string> items = new List<string>(commands);
            items.Sort(StringComparer.OrdinalIgnoreCase);
            return items;
        }

        private static void ReadCustomCommands(RegistryKey hive, HashSet<string> commands)
        {
            try
            {
                using (RegistryKey key = hive.OpenSubKey(AppPathsRegistryPath, false))
                {
                    if (key == null) return;

                    foreach (string command in key.GetSubKeyNames())
                        commands.Add(command);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Integrator.ReadCustomCommands", ex.Message, ex.StackTrace);
            }
        }

        internal static void DeleteCustomCommand(string command)
        {
            if (string.IsNullOrWhiteSpace(command) || command.IndexOf('\\') >= 0 || command.IndexOf('/') >= 0)
                throw new ArgumentException("The Run Dialog keyword is invalid.", "command");

            // Remove legacy machine-wide entries and current per-user entries. A machine
            // entry may require elevation; surface that failure to the Integrator UI.
            ActivityRegistry.DeleteSubKeyTree(Registry.CurrentUser, AppPathsRegistryPath + "\\" + command.Trim(), false);
            ActivityRegistry.DeleteSubKeyTree(Registry.LocalMachine, AppPathsRegistryPath + "\\" + command.Trim(), false);
        }

        internal static List<string> GetDesktopItems()
        {
            List<string> items = new List<string>();

            using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(@"DesktopBackground\Shell", false))
            {
                if (key == null) return items;

                foreach (string item in key.GetSubKeyNames())
                {
                    // Filter built-in Windows items from the Integrator list.
                    if (item.Contains("Gadgets")) continue;
                    if (item.Contains("Display")) continue;
                    if (item.Contains("Personalize")) continue;

                    items.Add(item);
                }
            }

            return items;
        }

        internal static void RemoveItem(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;

            string generatedShortcut = null;
            string generatedIcon = null;
            bool removed = false;

            try
            {
                using (RegistryKey shellKey = Registry.ClassesRoot.OpenSubKey(@"DesktopBackground\Shell", true))
                {
                    if (shellKey == null) return;

                    using (RegistryKey itemKey = shellKey.OpenSubKey(name, false))
                    {
                        if (itemKey != null)
                        {
                            generatedShortcut = Convert.ToString(itemKey.GetValue(GeneratedShortcutPathValue, string.Empty));
                            generatedIcon = Convert.ToString(itemKey.GetValue(GeneratedIconPathValue, string.Empty));
                        }
                    }

                    ActivityRegistry.DeleteSubKeyTree(shellKey, name, false);
                    removed = true;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Integrator.RemoveItem", ex.Message, ex.StackTrace);
            }

            if (removed)
            {
                TryDeleteGeneratedShortcut(generatedShortcut);
                TryDeleteGeneratedIcon(generatedIcon);
                NotifyShellOfContextMenuChange();
            }
        }

        internal static bool DesktopItemExists(string name)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(name)) return false;

                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(@"DesktopBackground\Shell\" + name, false))
                {
                    return key != null;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Integrator.ItemExists", ex.Message, ex.StackTrace);
                return false;
            }
        }

        internal static bool TakeOwnershipExists()
        {
            try
            {
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(@"*\shell\runas", false))
                {
                    return key != null && key.GetValue("").ToString() == "Take Ownership";
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Integrator.TakeOwnershipExists", ex.Message, ex.StackTrace);
                return false;
            }
        }

        internal static bool OpenWithCMDExists()
        {
            try
            {
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(@"Directory\shell\OpenWithCMD", false))
                {
                    return key != null;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Integrator.OpenWithCMDExists", ex.Message, ex.StackTrace);
                return false;
            }
        }

        internal static void RemoveAllItems(List<string> items)
        {
            if (items == null) return;

            foreach (string item in items)
                RemoveItem(item);
        }

        internal static string ExtractIconFromExecutable(string itemName, string fileName)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName)) return string.Empty;

                using (Icon icon = Icon.ExtractAssociatedIcon(fileName))
                {
                    if (icon == null) return string.Empty;

                    Directory.CreateDirectory(CoreHelper.ExtractedIconsFolder);
                    string iconPath = Path.Combine(CoreHelper.ExtractedIconsFolder, GetStableFileName(itemName) + ".ico");
                    using (FileStream stream = new FileStream(iconPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        icon.Save(stream);

                    return iconPath;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Integrator.ExtractIconFromExecutable", ex.Message, ex.StackTrace);
                return string.Empty;
            }
        }

        internal static string DownloadFavicon(string link, string name)
        {
            try
            {
                Uri sourceUri;
                if (!Uri.TryCreate(link, UriKind.Absolute, out sourceUri) ||
                    (sourceUri.Scheme != Uri.UriSchemeHttp && sourceUri.Scheme != Uri.UriSchemeHttps) ||
                    sourceUri.HostNameType != UriHostNameType.Dns)
                    return string.Empty;

                Uri faviconUri = new Uri(sourceUri, "/favicon.ico");
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(faviconUri);
                request.Timeout = 10000;
                request.ReadWriteTimeout = 10000;
                request.UserAgent = "Optimizer/Integrator";
                request.AllowAutoRedirect = true;

                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                {
                    if (response.ContentLength > 1024 * 1024) return string.Empty;

                    using (Stream responseStream = response.GetResponseStream())
                    using (MemoryStream imageData = new MemoryStream())
                    {
                        CopyStreamWithLimit(responseStream, imageData, 1024 * 1024);
                        imageData.Position = 0;

                        using (Image image = Image.FromStream(imageData, false, true))
                        using (Bitmap bitmap = new Bitmap(image, 32, 32))
                        {
                            Directory.CreateDirectory(CoreHelper.FavIconsFolder);
                            string iconPath = Path.Combine(CoreHelper.FavIconsFolder, GetStableFileName(name) + ".ico");
                            SaveBitmapAsIcon(bitmap, iconPath);
                            return iconPath;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Integrator.DownloadFavicon", ex.Message, ex.StackTrace);
                return string.Empty;
            }
        }

        private static void CopyStreamWithLimit(Stream source, Stream destination, int maximumBytes)
        {
            if (source == null) throw new IOException("The favicon response did not contain an image stream.");

            byte[] buffer = new byte[8192];
            int total = 0;
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                if (total > maximumBytes) throw new InvalidDataException("The favicon response is too large.");
                destination.Write(buffer, 0, read);
            }
        }

        private static void SaveBitmapAsIcon(Bitmap bitmap, string iconPath)
        {
            IntPtr iconHandle = bitmap.GetHicon();
            try
            {
                using (Icon icon = (Icon)Icon.FromHandle(iconHandle).Clone())
                using (FileStream stream = new FileStream(iconPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    icon.Save(stream);
            }
            finally
            {
                if (iconHandle != IntPtr.Zero) DestroyIcon(iconHandle);
            }
        }

        private static string GetStableFileName(string value)
        {
            using (SHA256 algorithm = SHA256.Create())
            {
                byte[] hash = algorithm.ComputeHash(Encoding.UTF8.GetBytes(value ?? string.Empty));
                return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        internal static void AddItem(string name, string item, string icon, DesktopTypePosition position, bool shift, DesktopItemType type)
        {
            name = ValidateMenuItemName(name);
            if (!Enum.IsDefined(typeof(DesktopTypePosition), position))
                throw new ArgumentOutOfRangeException("position", "The Desktop menu item position is not supported.");

            string normalizedItem;
            string commandLine;
            string newShortcutPath = null;
            string oldShortcutPath = null;
            string newIconPath = IsManagedIconPath(icon) ? Path.GetFullPath(icon) : null;
            string oldIconPath = null;
            bool itemExisted = DesktopItemExists(name);

            switch (type)
            {
                case DesktopItemType.Program:
                    normalizedItem = NormalizeExistingFile(item, "program");
                    newShortcutPath = CreateProgramShortcut(normalizedItem);
                    commandLine = QuoteCommandLineArgument(GetExplorerPath()) + " " + QuoteCommandLineArgument(newShortcutPath);
                    break;

                case DesktopItemType.Folder:
                    normalizedItem = NormalizeExistingDirectory(item);
                    commandLine = QuoteCommandLineArgument(GetExplorerPath()) + " " + QuoteCommandLineArgument(normalizedItem);
                    break;

                case DesktopItemType.Link:
                    Uri linkUri;
                    if (!Uri.TryCreate(item, UriKind.Absolute, out linkUri) ||
                        (linkUri.Scheme != Uri.UriSchemeHttp && linkUri.Scheme != Uri.UriSchemeHttps) ||
                        string.IsNullOrWhiteSpace(linkUri.Host))
                        throw new ArgumentException("Enter a valid HTTP or HTTPS URL.", "item");

                    normalizedItem = linkUri.AbsoluteUri;
                    commandLine = QuoteCommandLineArgument(GetExplorerPath()) + " " + QuoteCommandLineArgument(normalizedItem);
                    break;

                case DesktopItemType.File:
                    normalizedItem = NormalizeExistingFile(item, "file");
                    commandLine = QuoteCommandLineArgument(GetExplorerPath()) + " " + QuoteCommandLineArgument(normalizedItem);
                    break;

                case DesktopItemType.Command:
                    normalizedItem = (item ?? string.Empty).Trim();
                    if (normalizedItem.Length == 0)
                        throw new ArgumentException("Enter a command to execute.", "item");
                    commandLine = normalizedItem;
                    break;

                default:
                    throw new ArgumentOutOfRangeException("type", "The Integrator item type is not supported.");
            }

            try
            {
                using (RegistryKey shellKey = ActivityRegistry.CreateSubKey(Registry.ClassesRoot, @"DesktopBackground\Shell", RegistryKeyPermissionCheck.ReadWriteSubTree))
                {
                    if (shellKey == null)
                        throw new UnauthorizedAccessException("Windows did not allow access to the Desktop context-menu registry key.");

                    using (RegistryKey itemKey = ActivityRegistry.CreateSubKey(shellKey, name, RegistryKeyPermissionCheck.ReadWriteSubTree))
                    {
                        if (itemKey == null)
                            throw new UnauthorizedAccessException("Windows did not allow creation of the Desktop context-menu item.");

                        oldShortcutPath = Convert.ToString(itemKey.GetValue(GeneratedShortcutPathValue, string.Empty));
                        oldIconPath = Convert.ToString(itemKey.GetValue(GeneratedIconPathValue, string.Empty));
                        ActivityRegistry.SetValue(itemKey, string.Empty, name, RegistryValueKind.String);
                        ActivityRegistry.SetValue(itemKey, "Position", position.ToString(), RegistryValueKind.String);

                        if (string.IsNullOrWhiteSpace(icon))
                            ActivityRegistry.DeleteValue(itemKey, "Icon", false);
                        else
                            ActivityRegistry.SetValue(itemKey, "Icon", icon, RegistryValueKind.String);

                        if (shift)
                            ActivityRegistry.SetValue(itemKey, "Extended", string.Empty, RegistryValueKind.String);
                        else
                            ActivityRegistry.DeleteValue(itemKey, "Extended", false);

                        // Older versions accidentally created a duplicate nested subkey for normal entries.
                        // Remove that artifact when updating an entry, but never remove the required command key.
                        ActivityRegistry.DeleteSubKeyTree(itemKey, name, false);

                        using (RegistryKey commandKey = ActivityRegistry.CreateSubKey(itemKey, "command", RegistryKeyPermissionCheck.ReadWriteSubTree))
                        {
                            if (commandKey == null)
                                throw new UnauthorizedAccessException("Windows did not allow creation of the Desktop context-menu command.");

                            // Update ownership metadata before the launch command. The command
                            // is written last so an earlier failure cannot replace a working
                            // command with a shortcut that is about to be deleted.
                            if (newShortcutPath == null)
                                ActivityRegistry.DeleteValue(itemKey, GeneratedShortcutPathValue, false);
                            else
                                ActivityRegistry.SetValue(itemKey, GeneratedShortcutPathValue, newShortcutPath, RegistryValueKind.String);

                            if (newIconPath == null)
                                ActivityRegistry.DeleteValue(itemKey, GeneratedIconPathValue, false);
                            else
                                ActivityRegistry.SetValue(itemKey, GeneratedIconPathValue, newIconPath, RegistryValueKind.String);

                            ActivityRegistry.SetValue(commandKey, string.Empty, commandLine, RegistryValueKind.String);
                        }
                    }
                }
            }
            catch
            {
                TryDeleteGeneratedShortcut(newShortcutPath);
                if (itemExisted)
                    RestoreGeneratedArtifactMetadata(name, oldShortcutPath, oldIconPath);
                else
                    RemoveItem(name);
                throw;
            }

            if (!string.IsNullOrEmpty(oldShortcutPath) &&
                !string.Equals(oldShortcutPath, newShortcutPath, StringComparison.OrdinalIgnoreCase))
                TryDeleteGeneratedShortcut(oldShortcutPath);

            if (!string.IsNullOrEmpty(oldIconPath) &&
                !string.Equals(oldIconPath, newIconPath, StringComparison.OrdinalIgnoreCase))
                TryDeleteGeneratedIcon(oldIconPath);

            NotifyShellOfContextMenuChange();
        }

        private static void RestoreGeneratedArtifactMetadata(string itemName, string previousShortcutPath, string previousIconPath)
        {
            try
            {
                using (RegistryKey itemKey = Registry.ClassesRoot.OpenSubKey(@"DesktopBackground\Shell\" + itemName, true))
                {
                    if (itemKey == null) return;

                    if (string.IsNullOrWhiteSpace(previousShortcutPath))
                        ActivityRegistry.DeleteValue(itemKey, GeneratedShortcutPathValue, false);
                    else
                        ActivityRegistry.SetValue(itemKey, GeneratedShortcutPathValue, previousShortcutPath, RegistryValueKind.String);

                    if (string.IsNullOrWhiteSpace(previousIconPath))
                        ActivityRegistry.DeleteValue(itemKey, GeneratedIconPathValue, false);
                    else
                        ActivityRegistry.SetValue(itemKey, GeneratedIconPathValue, previousIconPath, RegistryValueKind.String);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Integrator.RestoreGeneratedArtifactMetadata", ex.Message, ex.StackTrace);
            }
        }

        private static string ValidateMenuItemName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Enter a name for the Desktop menu item.", "name");

            name = name.Trim();
            if (name.Length > 255 || name.IndexOf('\\') >= 0 || name.IndexOf('/') >= 0 || name.IndexOf('\0') >= 0)
                throw new ArgumentException("The Desktop menu item name is invalid.", "name");

            for (int i = 0; i < name.Length; i++)
            {
                if (char.IsControl(name[i]))
                    throw new ArgumentException("The Desktop menu item name is invalid.", "name");
            }

            if (string.Equals(name, "command", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The name 'command' is reserved by the Windows Shell.", "name");

            return name;
        }

        private static string NormalizeExistingFile(string path, string description)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Select a " + description + " first.", "item");

            string fullPath = Path.GetFullPath(path.Trim().Trim('"'));
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("The selected " + description + " could not be found.", fullPath);

            return fullPath;
        }

        private static string NormalizeExistingDirectory(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Select a folder first.", "item");

            string fullPath = Path.GetFullPath(path.Trim().Trim('"'));
            if (!Directory.Exists(fullPath))
                throw new DirectoryNotFoundException("The selected folder could not be found: " + fullPath);

            return fullPath;
        }

        private static string GetExplorerPath()
        {
            string windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (string.IsNullOrWhiteSpace(windowsDirectory))
                throw new DirectoryNotFoundException("The Windows directory could not be resolved.");

            return Path.Combine(windowsDirectory, "explorer.exe");
        }

        private static string QuoteCommandLineArgument(string argument)
        {
            if (argument == null) argument = string.Empty;

            StringBuilder result = new StringBuilder(argument.Length + 2);
            result.Append('"');

            int backslashes = 0;
            foreach (char character in argument)
            {
                if (character == '\\')
                {
                    backslashes++;
                    continue;
                }

                if (character == '"')
                {
                    result.Append('\\', backslashes * 2 + 1);
                    result.Append('"');
                    backslashes = 0;
                    continue;
                }

                if (backslashes > 0)
                {
                    result.Append('\\', backslashes);
                    backslashes = 0;
                }

                result.Append(character);
            }

            if (backslashes > 0)
                result.Append('\\', backslashes * 2);

            result.Append('"');
            return result.ToString();
        }

        private static string CreateProgramShortcut(string executablePath)
        {
            string folder = GetWritableShortcutFolder();
            string shortcutPath = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".lnk");
            IShellLinkW shellLink = null;

            try
            {
                shellLink = (IShellLinkW)new ShellLinkCoClass();
                shellLink.SetPath(executablePath);
                shellLink.SetWorkingDirectory(Path.GetDirectoryName(executablePath) ?? string.Empty);
                shellLink.SetShowCmd(1);
                ((IPersistFile)shellLink).Save(shortcutPath, true);
                return shortcutPath;
            }
            catch
            {
                TryDeleteGeneratedShortcut(shortcutPath);
                throw;
            }
            finally
            {
                if (shellLink != null && Marshal.IsComObject(shellLink))
                {
                    try { Marshal.FinalReleaseComObject(shellLink); }
                    catch { }
                }
            }
        }

        private static string GetWritableShortcutFolder()
        {
            string commonFolder = Path.Combine(CoreHelper.CoreFolder, "IntegratorLinks");
            if (TryPrepareShortcutFolder(commonFolder)) return commonFolder;

            string userFolder = Path.Combine(CleanHelper.ProfileAppDataLocal, "Optimizer", "IntegratorLinks");
            if (TryPrepareShortcutFolder(userFolder)) return userFolder;

            throw new IOException("Optimizer could not create a folder for Integrator launch shortcuts.");
        }

        private static bool TryPrepareShortcutFolder(string folder)
        {
            try
            {
                Directory.CreateDirectory(folder);
                string probePath = Path.Combine(folder, ".write-test-" + Guid.NewGuid().ToString("N"));
                try
                {
                    using (FileStream stream = new FileStream(probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        stream.WriteByte(0);
                }
                finally
                {
                    if (File.Exists(probePath)) File.Delete(probePath);
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsManagedShortcutPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;

            try
            {
                string fullPath = Path.GetFullPath(path);
                string commonRoot = Path.GetFullPath(Path.Combine(CoreHelper.CoreFolder, "IntegratorLinks")) + Path.DirectorySeparatorChar;
                string userRoot = Path.GetFullPath(Path.Combine(CleanHelper.ProfileAppDataLocal, "Optimizer", "IntegratorLinks")) + Path.DirectorySeparatorChar;

                return fullPath.StartsWith(commonRoot, StringComparison.OrdinalIgnoreCase) ||
                    fullPath.StartsWith(userRoot, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static bool IsManagedIconPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;

            try
            {
                string fullPath = Path.GetFullPath(path);
                string extractedRoot = Path.GetFullPath(CoreHelper.ExtractedIconsFolder) + Path.DirectorySeparatorChar;
                string faviconRoot = Path.GetFullPath(CoreHelper.FavIconsFolder) + Path.DirectorySeparatorChar;

                return fullPath.StartsWith(extractedRoot, StringComparison.OrdinalIgnoreCase) ||
                    fullPath.StartsWith(faviconRoot, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static void TryDeleteGeneratedIcon(string path)
        {
            if (!IsManagedIconPath(path)) return;

            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex)
            {
                Logger.LogError("Integrator.DeleteGeneratedIcon", ex.Message, ex.StackTrace);
            }
        }

        private static void TryDeleteGeneratedShortcut(string path)
        {
            if (!IsManagedShortcutPath(path)) return;

            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex)
            {
                Logger.LogError("Integrator.DeleteGeneratedShortcut", ex.Message, ex.StackTrace);
            }
        }

        private static void NotifyShellOfContextMenuChange()
        {
            try
            {
                SHChangeNotify(ShellChangeAssociationChanged, ShellChangeNotifyIdList, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception ex)
            {
                Logger.LogError("Integrator.NotifyShellOfContextMenuChange", ex.Message, ex.StackTrace);
            }
        }

        internal static void InstallOpenWithCMD()
        {
            Utilities.ImportRegistryScript(CoreHelper.ScriptsFolder + "AddOpenWithCMD.reg");
        }

        internal static void DeleteOpenWithCMD()
        {
            ActivityRegistry.DeleteSubKeyTree(Registry.ClassesRoot, @"Directory\shell\OpenWithCMD", false);
            ActivityRegistry.DeleteSubKeyTree(Registry.ClassesRoot, @"Directory\Background\shell\OpenWithCMD", false);
            ActivityRegistry.DeleteSubKeyTree(Registry.ClassesRoot, @"Drive\shell\OpenWithCMD", false);
        }

        internal static void InstallTakeOwnership(bool remove)
        {
            if (!File.Exists(CoreHelper.ReadyMadeMenusFolder + "InstallTakeOwnership.reg"))
            {
                try
                {
                    File.WriteAllText(CoreHelper.ReadyMadeMenusFolder + "InstallTakeOwnership.reg", Properties.Resources.InstallTakeOwnership);
                }
                catch (Exception ex)
                {
                    Logger.LogError("Integrator.TakeOwnership", ex.Message, ex.StackTrace);
                }
            }
            if (!File.Exists(CoreHelper.ReadyMadeMenusFolder + "RemoveTakeOwnership.reg"))
            {
                try
                {
                    File.WriteAllText(CoreHelper.ReadyMadeMenusFolder + "RemoveTakeOwnership.reg", Properties.Resources.RemoveTakeOwnership);
                }
                catch (Exception ex)
                {
                    Logger.LogError("Integrator.TakeOwnership", ex.Message, ex.StackTrace);
                }
            }

            if (!remove)
            {
                Utilities.ImportRegistryScript(CoreHelper.ReadyMadeMenusFolder + "InstallTakeOwnership.reg");
            }
            else
            {
                Utilities.ImportRegistryScript(CoreHelper.ReadyMadeMenusFolder + "RemoveTakeOwnership.reg");
            }
        }

        /// <summary>
        /// PATH System Variables functions
        /// </summary>

        const int HWND_BROADCAST = 0xffff;
        const uint WM_SETTINGCHANGE = 0x001a;

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        static extern bool SendNotifyMessage(IntPtr hWnd, uint Msg, UIntPtr wParam, string lParam);

        internal static string[] GetPathSystemVariables()
        {
            try
            {
                string basePathKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment";
                using (var key = Registry.LocalMachine.OpenSubKey(basePathKey, false))
                {
                    string result = key.GetValue("Path", new string[] { }).ToString();
                    return result.Split(';');
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Integrator.GetPathSystemVariables", ex.Message, ex.StackTrace);
                return new string[] { };
            }
        }

        internal static void UpdatePathSystemVariables(string[] newValues)
        {
            if (newValues == null || newValues.Length <= 0)
            {
                return;
            }

            try
            {
                string basePathKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment";
                using (var key = Registry.LocalMachine.OpenSubKey(basePathKey, true))
                {
                    string updatedSystemVariables = string.Join(";", newValues);
                    ActivityRegistry.SetValue(key, "Path", updatedSystemVariables, RegistryValueKind.ExpandString);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Integrator.UpdatePathSystemVariables", ex.Message, ex.StackTrace);
            }
        }

        // Notifies the shell that System variables have been changed
        // Otherwise, a restart is needed
        internal static void ApplyPathSystemVariables()
        {
            SendNotifyMessage((IntPtr)HWND_BROADCAST, WM_SETTINGCHANGE, (UIntPtr)0, "Environment");
        }
    }
}

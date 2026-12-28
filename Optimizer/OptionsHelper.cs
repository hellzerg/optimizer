using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Xml;
using System.Xml.Linq;

namespace Optimizer {
    internal static class OptionsHelper {
        internal static Color ForegroundColor = Color.FromArgb(153, 102, 204);
        internal static Color ForegroundAccentColor = Color.FromArgb(134, 89, 179);
        internal static Color BackgroundColor = Color.FromArgb(10, 10, 10);
        internal static Color BackAccentColor = Color.FromArgb(40, 40, 40);
        internal static Color TextColor;

        internal readonly static string SettingsFile = CoreHelper.CoreFolder + "\\Optimizer.json";

        internal static Options CurrentOptions = new Options();

        internal static dynamic TranslationList;
        internal static string SettingsRecoveryBackupPath { get; private set; }

        static bool _settingsWriteBlocked;
        static bool _settingsRecoveryBackupCreated;

        internal static Color GetContrastColor(Color c)
        {
            double brightness = c.R * 0.299 + c.G * 0.587 + c.B * 0.114;
            return brightness > Constants.CONTRAST_THRESHOLD ? Color.Black : Color.White;
        }

        internal static void ApplyTheme(Form f)
        {
            SyncPalette();
            ThemeManager.Apply(f);
        }

        /// <summary>
        /// Rebuilds the palette from the saved options and keeps the legacy color fields in sync with it.
        /// </summary>
        internal static void SyncPalette()
        {
            ThemeManager.SetTheme(CurrentOptions.ThemeMode, CurrentOptions.Theme);
            Palette p = ThemeManager.Current;

            ForegroundColor = p.Accent;
            ForegroundAccentColor = p.AccentPressed;
            BackgroundColor = p.WindowBg;
            BackAccentColor = p.ControlFill;
            TextColor = p.OnAccent;
        }
        internal static bool IsPerMonitorV2DpiEnabled()
        {
            string configPath = AppDomain.CurrentDomain.SetupInformation.ConfigurationFile;
            if (string.IsNullOrWhiteSpace(configPath) || !File.Exists(configPath)) return false;

            XDocument config = XDocument.Load(configPath);
            XElement section = config.Root == null
                ? null
                : config.Root.Element("System.Windows.Forms.ApplicationConfigurationSection");

            return section != null && section.Elements("add").Any(item =>
                IsDpiAwarenessSetting(item) &&
                string.Equals((string)item.Attribute("value"), "PerMonitorV2", StringComparison.OrdinalIgnoreCase));
        }

        internal static void SetPerMonitorV2DpiEnabled(bool enabled)
        {
            string configPath = AppDomain.CurrentDomain.SetupInformation.ConfigurationFile;
            if (string.IsNullOrWhiteSpace(configPath))
                throw new InvalidOperationException("The application configuration file path is unavailable.");

            bool configExists = File.Exists(configPath);
            if (!enabled && !configExists) return;

            XDocument config = configExists
                ? XDocument.Load(configPath)
                : new XDocument(
                    new XDeclaration("1.0", "utf-8", null),
                    new XElement("configuration"));

            XElement configuration = config.Element("configuration");
            if (configuration == null)
                throw new InvalidDataException("The application configuration file has no configuration root element.");

            XElement section = configuration.Element("System.Windows.Forms.ApplicationConfigurationSection");
            bool changed = false;

            if (enabled)
            {
                if (section == null)
                {
                    section = new XElement("System.Windows.Forms.ApplicationConfigurationSection");
                    configuration.AddFirst(section);
                    changed = true;
                }

                XElement[] existingSettings = section.Elements("add").Where(IsDpiAwarenessSetting).ToArray();
                foreach (XElement setting in existingSettings)
                    setting.Remove();

                section.Add(new XElement("add",
                    new XAttribute("key", "DpiAwareness"),
                    new XAttribute("value", "PerMonitorV2")));
                changed = true;
            }
            else if (section != null)
            {
                XElement[] existingSettings = section.Elements("add").Where(IsDpiAwarenessSetting).ToArray();
                foreach (XElement setting in existingSettings)
                    setting.Remove();

                changed = existingSettings.Length > 0;
                if (!section.HasElements && !section.Nodes().Any())
                {
                    section.Remove();
                    changed = true;
                }
            }

            if (changed)
                SaveApplicationConfig(configPath, config);
        }

        static bool IsDpiAwarenessSetting(XElement element)
        {
            return string.Equals((string)element.Attribute("key"), "DpiAwareness", StringComparison.OrdinalIgnoreCase);
        }

        static void SaveApplicationConfig(string configPath, XDocument config)
        {
            string directory = Path.GetDirectoryName(configPath);
            if (string.IsNullOrWhiteSpace(directory))
                throw new InvalidOperationException("The application configuration directory is unavailable.");

            string temporaryFile = Path.Combine(directory, Path.GetFileName(configPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");

            try
            {
                XmlWriterSettings settings = new XmlWriterSettings
                {
                    Encoding = new UTF8Encoding(false),
                    Indent = true,
                    IndentChars = "    "
                };

                using (XmlWriter writer = XmlWriter.Create(temporaryFile, settings))
                {
                    config.Save(writer);
                }

                if (File.Exists(configPath))
                    File.Replace(temporaryFile, configPath, null);
                else
                    File.Move(temporaryFile, configPath);
            }
            finally
            {
                if (File.Exists(temporaryFile)) File.Delete(temporaryFile);
            }
        }

        internal static bool SaveSettings()
        {
            if (_settingsWriteBlocked)
            {
                if (!TryCreateSettingsRecoveryBackup())
                {
                    Logger.LogWarning("OptionsHelper.SaveSettings", "Settings were not overwritten because the existing settings file could not be backed up.");
                    return false;
                }
                _settingsWriteBlocked = false;
            }

            string jsonMemory = JsonConvert.SerializeObject(CurrentOptions, Newtonsoft.Json.Formatting.Indented);

            if (File.Exists(SettingsFile))
            {
                try
                {
                    string jsonFile = File.ReadAllText(SettingsFile);
                    JToken existingSettings = JToken.Parse(jsonFile);
                    if (!(existingSettings is JObject))
                        throw new JsonSerializationException("The settings document root must be a JSON object.");
                    if (JToken.DeepEquals(existingSettings, JObject.Parse(jsonMemory))) return true;
                }
                catch (Exception ex)
                {
                    if (!_settingsRecoveryBackupCreated && !TryCreateSettingsRecoveryBackup())
                    {
                        _settingsWriteBlocked = true;
                        Logger.LogError("OptionsHelper.SaveSettings", "The existing settings file is invalid and could not be backed up; the original file was left untouched. " + ex.Message, ex.StackTrace);
                        return false;
                    }
                }
            }

            string directory = Path.GetDirectoryName(SettingsFile);
            if (string.IsNullOrWhiteSpace(directory))
                throw new InvalidOperationException("The settings directory could not be resolved.");
            Directory.CreateDirectory(directory);

            string temporaryFile = Path.Combine(directory, Path.GetFileName(SettingsFile) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                byte[] contents = new UTF8Encoding(false).GetBytes(jsonMemory);
                using (FileStream stream = new FileStream(temporaryFile, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    stream.Write(contents, 0, contents.Length);
                    stream.Flush(true);
                }

                if (File.Exists(SettingsFile))
                    File.Replace(temporaryFile, SettingsFile, null);
                else
                    File.Move(temporaryFile, SettingsFile);

                _settingsRecoveryBackupCreated = false;
                _settingsWriteBlocked = false;
                return true;
            }
            finally
            {
                if (File.Exists(temporaryFile)) File.Delete(temporaryFile);
            }
        }

        internal static void LoadSettings()
        {
            SettingsRecoveryBackupPath = null;
            _settingsWriteBlocked = false;
            _settingsRecoveryBackupCreated = false;

            if (!File.Exists(SettingsFile))
            {
                CurrentOptions = CreateDefaultOptions();
                try
                {
                    if (!SaveSettings())
                        Logger.LogWarning("OptionsHelper.LoadSettings", "Default settings were loaded but could not be persisted.");
                }
                catch (Exception ex)
                {
                    Logger.LogError("OptionsHelper.LoadSettings-CreateDefaults", ex.Message, ex.StackTrace);
                }
                LoadTranslation();
                return;
            }

            JObject savedOptions;
            try
            {
                savedOptions = JObject.Parse(File.ReadAllText(SettingsFile));
                CurrentOptions = savedOptions.ToObject<Options>();
                if (CurrentOptions == null)
                    throw new JsonSerializationException("The settings document did not contain an options object.");
            }
            catch (Exception ex)
            {
                bool backupCreated = TryCreateSettingsRecoveryBackup();
                CurrentOptions = CreateDefaultOptions();
                if (backupCreated)
                {
                    try
                    {
                        if (!SaveSettings())
                            Logger.LogWarning("OptionsHelper.LoadSettings", "Defaults were loaded, but the settings file could not be rewritten. Backup: " + SettingsRecoveryBackupPath);
                    }
                    catch (Exception saveException)
                    {
                        Logger.LogError("OptionsHelper.LoadSettings-RecoverySave", saveException.Message, saveException.StackTrace);
                    }
                    Logger.LogWarning("OptionsHelper.LoadSettings", "The settings file could not be read and was backed up before defaults were restored. Backup: " + SettingsRecoveryBackupPath);
                }
                else
                {
                    _settingsWriteBlocked = true;
                    Logger.LogError("OptionsHelper.LoadSettings", "The settings file could not be read and a recovery backup could not be created. Defaults were loaded in memory; the original file was left untouched. " + ex.Message, ex.StackTrace);
                }

                LoadTranslation();
                return;
            }

            bool settingsChanged = false;

            // Preserve the previous color-picker migration without relying on substring matching.
            if (savedOptions.Property("Color") != null)
            {
                CurrentOptions.Theme = Color.FromArgb(153, 102, 204);
                settingsChanged = true;
            }

            if (CurrentOptions.Theme == Color.Empty || CurrentOptions.Theme == Color.FromArgb(0, 0, 0, 0))
            {
                CurrentOptions.Theme = Color.FromArgb(153, 102, 204);
                settingsChanged = true;
            }

            // Preserve the previous Enhance Privacy biometrics behavior for existing user settings.
            // New configurations keep biometrics independent from Enhance Privacy.
            if (savedOptions.Property(nameof(Options.DisableBiometrics)) == null && CurrentOptions.DisablePrivacyOptions)
            {
                CurrentOptions.DisableBiometrics = true;
                settingsChanged = true;
            }

            // Preserve the location restrictions previously bundled with Enhance Privacy.
            if (savedOptions.Property(nameof(Options.DisableLocationServices)) == null && CurrentOptions.DisablePrivacyOptions)
            {
                CurrentOptions.DisableLocationServices = true;
                settingsChanged = true;
            }

            // Preserve the HAGS state previously coupled to Gaming Mode in older versions.
            if (savedOptions.Property(nameof(Options.EnableHAGS)) == null)
            {
                CurrentOptions.EnableHAGS = CurrentOptions.EnableGamingMode;
                settingsChanged = true;
            }

            LanguageOption language = LanguageCatalog.Get(CurrentOptions.LanguageCode);
            if (CurrentOptions.LanguageCode != language.Code)
            {
                CurrentOptions.LanguageCode = language.Code;
                settingsChanged = true;
            }

            if (settingsChanged)
            {
                try
                {
                    if (!SaveSettings())
                        Logger.LogWarning("OptionsHelper.LoadSettings", "Settings were migrated in memory but could not be persisted.");
                }
                catch (Exception ex)
                {
                    Logger.LogError("OptionsHelper.LoadSettings-MigrationSave", ex.Message, ex.StackTrace);
                }
            }
            LoadTranslation();
        }

        static Options CreateDefaultOptions()
        {
            Options options = new Options();
            options.Theme = Color.FromArgb(153, 102, 204);
            options.AppsFolder = string.Empty;
            options.EnableTray = false;
            options.AutoStart = false;
            options.InternalDNS = Constants.INTERNAL_DNS;
            options.UpdateOnLaunch = true;
            options.DisclaimerAccepted = false;

            options.DisableIndicium = false;
            options.DisableAppsTool = false;
            options.DisableHostsEditor = false;
            options.DisableUWPApps = false;
            options.DisableStartupTool = false;
            options.DisableCleaner = false;
            options.DisableIntegrator = false;
            options.DisablePinger = false;

            options.LanguageCode = LanguageCode.EN;

            options.EnablePerformanceTweaks = false;
            options.DisableNetworkThrottling = false;
            options.DisableSystemRestore = false;
            options.DisablePrintService = false;
            options.DisableMediaPlayerSharing = false;
            options.DisableErrorReporting = false;
            options.DisableHomeGroup = false;
            options.DisableSuperfetch = false;
            options.DisableTelemetryTasks = false;
            options.DisableDefenderTelemetry = false;
            options.DisableOffice2016Telemetry = false;
            options.DisableCompatibilityAssistant = false;
            options.DisableFaxService = false;
            options.DisableSmartScreen = false;
            options.DisableStickyKeys = false;
            options.EnableGamingMode = false;
            options.EnableHAGS = false;
            options.EnableLegacyVolumeSlider = false;
            options.DisableQuickAccessHistory = false;
            options.DisableStartMenuAds = false;
            options.UninstallOneDrive = false;
            options.DisableMyPeople = false;
            options.DisableAutomaticUpdates = false;
            options.ExcludeDrivers = false;
            options.DisableTelemetryServices = false;
            options.DisablePrivacyOptions = false;
            options.DisableBiometrics = false;
            options.DisableLocationServices = false;
            options.DisableCortana = false;
            options.DisableSensorServices = false;
            options.DisableWindowsInk = false;
            options.DisableSpellingTyping = false;
            options.DisableXboxLive = false;
            options.DisableGameBar = false;
            options.DisableInsiderService = false;
            options.DisableStoreUpdates = false;
            options.DisableCloudClipboard = false;
            options.EnableLongPaths = false;
            options.RemoveCastToDevice = false;
            options.DisableHibernation = false;
            options.DisableSMB1 = false;
            options.DisableSMB2 = false;
            options.DisableNTFSTimeStamp = false;
            options.DisableSearch = false;
            options.RestoreClassicPhotoViewer = false;

            options.DisableVisualStudioTelemetry = false;
            options.DisableFirefoxTemeletry = false;
            options.DisableChromeTelemetry = false;
            options.DisableNVIDIATelemetry = false;

            options.DisableEdgeDiscoverBar = false;
            options.DisableEdgeTelemetry = false;
            options.DisableOneDrive = false;

            options.TaskbarToLeft = false;
            options.DisableSnapAssist = false;
            options.DisableWidgets = false;
            options.DisableChat = false;
            options.ClassicMenu = false;
            options.DisableTPMCheck = false;
            options.CompactMode = false;
            options.DisableStickers = false;
            options.DisableVBS = false;
            options.DisableCoPilotAI = false;

            options.DisableHPET = false;
            options.EnableRegistryBackups = false;
            options.EnableLoginVerbose = false;

            options.RemoveMenusDelay = false;
            options.ShowAllTrayIcons = false;
            options.DisableModernStandby = false;
            options.EnableUtcTime = false;
            options.DisableNewsInterests = false;
            options.HideTaskbarSearch = false;
            options.HideTaskbarWeather = false;
            return options;
        }

        static bool TryCreateSettingsRecoveryBackup()
        {
            if (!File.Exists(SettingsFile)) return false;

            try
            {
                string directory = Path.GetDirectoryName(SettingsFile);
                if (string.IsNullOrWhiteSpace(directory)) return false;

                string backupName = "Optimizer.recovery-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff") + "-" + Guid.NewGuid().ToString("N") + ".json";
                string backupPath = Path.Combine(directory, backupName);
                File.Copy(SettingsFile, backupPath, false);
                SettingsRecoveryBackupPath = backupPath;
                _settingsRecoveryBackupCreated = true;
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogError("OptionsHelper.TryCreateSettingsRecoveryBackup", ex.Message, ex.StackTrace);
                return false;
            }
        }

        internal static void LoadTranslation()
        {
            try
            {
                LanguageOption language = LanguageCatalog.Get(CurrentOptions.LanguageCode);
                CurrentOptions.LanguageCode = language.Code;

                string translationJson = Properties.Resources.ResourceManager.GetString(language.Code.ToString());
                if (string.IsNullOrWhiteSpace(translationJson))
                {
                    CurrentOptions.LanguageCode = LanguageCode.EN;
                    translationJson = Properties.Resources.EN;
                }

                TranslationList = JObject.Parse(translationJson);
            }
            catch (Exception ex)
            {
                Logger.LogError("OptionsHelper.LoadTranslation", ex.Message, ex.StackTrace);
                CurrentOptions.LanguageCode = LanguageCode.EN;
                TranslationList = JObject.Parse(Properties.Resources.EN);
            }
        }

    }
}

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

        internal static void LegacyCheck()
        {
            if (File.Exists(SettingsFile))
            {
                if (File.ReadAllText(SettingsFile).Contains("FirstRun"))
                {
                    File.Delete(SettingsFile);
                }
            }
        }

        internal static void SaveSettings()
        {
            string jsonMemory = JsonConvert.SerializeObject(CurrentOptions, Newtonsoft.Json.Formatting.Indented);

            if (File.Exists(SettingsFile))
            {
                string jsonFile = File.ReadAllText(SettingsFile);
                if (JToken.DeepEquals(JObject.Parse(jsonFile), JObject.Parse(jsonMemory))) return;
            }

            string directory = Path.GetDirectoryName(SettingsFile);
            Directory.CreateDirectory(directory);

            string temporaryFile = Path.Combine(directory, Path.GetFileName(SettingsFile) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                byte[] contents = new System.Text.UTF8Encoding(false).GetBytes(jsonMemory);
                using (FileStream stream = new FileStream(temporaryFile, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    stream.Write(contents, 0, contents.Length);
                    stream.Flush(true);
                }

                if (File.Exists(SettingsFile))
                    File.Replace(temporaryFile, SettingsFile, null);
                else
                    File.Move(temporaryFile, SettingsFile);
            }
            finally
            {
                if (File.Exists(temporaryFile)) File.Delete(temporaryFile);
            }
        }

        internal static void LoadSettings()
        {
            if (!File.Exists(SettingsFile) || File.ReadAllText(SettingsFile).Contains("\"Color\":"))
            {
                // settings migration for new color picker
                if (File.Exists(SettingsFile) && File.ReadAllText(SettingsFile).Contains("\"Color\":"))
                {
                    Options tmpJson = JsonConvert.DeserializeObject<Options>(File.ReadAllText(SettingsFile));
                    tmpJson.Theme = Color.FromArgb(153, 102, 204);
                    CurrentOptions = tmpJson;
                }
                else
                {
                    // DEFAULT OPTIONS
                    CurrentOptions.Theme = Color.FromArgb(153, 102, 204);
                    CurrentOptions.AppsFolder = string.Empty;
                    CurrentOptions.EnableTray = false;
                    CurrentOptions.AutoStart = false;
                    CurrentOptions.InternalDNS = Constants.INTERNAL_DNS;
                    CurrentOptions.UpdateOnLaunch = true;
                    CurrentOptions.DisclaimerAccepted = false;

                    CurrentOptions.DisableIndicium = false;
                    CurrentOptions.DisableAppsTool = false;
                    CurrentOptions.DisableHostsEditor = false;
                    CurrentOptions.DisableUWPApps = false;
                    CurrentOptions.DisableStartupTool = false;
                    CurrentOptions.DisableCleaner = false;
                    CurrentOptions.DisableIntegrator = false;
                    CurrentOptions.DisablePinger = false;

                    //CurrentOptions.TelemetryClientID = Guid.NewGuid().ToString().ToUpperInvariant();
                    //CurrentOptions.DisableOptimizerTelemetry = false;

                    CurrentOptions.LanguageCode = LanguageCode.EN;

                    CurrentOptions.EnablePerformanceTweaks = false;
                    CurrentOptions.DisableNetworkThrottling = false;
                    CurrentOptions.DisableSystemRestore = false;
                    CurrentOptions.DisablePrintService = false;
                    CurrentOptions.DisableMediaPlayerSharing = false;
                    CurrentOptions.DisableErrorReporting = false;
                    CurrentOptions.DisableHomeGroup = false;
                    CurrentOptions.DisableSuperfetch = false;
                    CurrentOptions.DisableTelemetryTasks = false;
                    CurrentOptions.DisableDefenderTelemetry = false;
                    CurrentOptions.DisableOffice2016Telemetry = false;
                    CurrentOptions.DisableCompatibilityAssistant = false;
                    CurrentOptions.DisableFaxService = false;
                    CurrentOptions.DisableSmartScreen = false;
                    CurrentOptions.DisableStickyKeys = false;
                    CurrentOptions.EnableGamingMode = false;
                    CurrentOptions.EnableHAGS = false;
                    CurrentOptions.EnableLegacyVolumeSlider = false;
                    CurrentOptions.DisableQuickAccessHistory = false;
                    CurrentOptions.DisableStartMenuAds = false;
                    CurrentOptions.UninstallOneDrive = false;
                    CurrentOptions.DisableMyPeople = false;
                    CurrentOptions.DisableAutomaticUpdates = false;
                    CurrentOptions.ExcludeDrivers = false;
                    CurrentOptions.DisableTelemetryServices = false;
                    CurrentOptions.DisablePrivacyOptions = false;
                    CurrentOptions.DisableBiometrics = false;
                    CurrentOptions.DisableLocationServices = false;
                    CurrentOptions.DisableCortana = false;
                    CurrentOptions.DisableSensorServices = false;
                    CurrentOptions.DisableWindowsInk = false;
                    CurrentOptions.DisableSpellingTyping = false;
                    CurrentOptions.DisableXboxLive = false;
                    CurrentOptions.DisableGameBar = false;
                    CurrentOptions.DisableInsiderService = false;
                    CurrentOptions.DisableStoreUpdates = false;
                    CurrentOptions.DisableCloudClipboard = false;
                    CurrentOptions.EnableLongPaths = false;
                    CurrentOptions.RemoveCastToDevice = false;
                    CurrentOptions.DisableHibernation = false;
                    CurrentOptions.DisableSMB1 = false;
                    CurrentOptions.DisableSMB2 = false;
                    CurrentOptions.DisableNTFSTimeStamp = false;
                    CurrentOptions.DisableSearch = false;
                    CurrentOptions.RestoreClassicPhotoViewer = false;

                    CurrentOptions.DisableVisualStudioTelemetry = false;
                    CurrentOptions.DisableFirefoxTemeletry = false;
                    CurrentOptions.DisableChromeTelemetry = false;
                    CurrentOptions.DisableNVIDIATelemetry = false;

                    CurrentOptions.DisableEdgeDiscoverBar = false;
                    CurrentOptions.DisableEdgeTelemetry = false;

                    CurrentOptions.DisableOneDrive = false;

                    CurrentOptions.TaskbarToLeft = false;
                    CurrentOptions.DisableSnapAssist = false;
                    CurrentOptions.DisableWidgets = false;
                    CurrentOptions.DisableChat = false;
                    CurrentOptions.ClassicMenu = false;
                    CurrentOptions.DisableTPMCheck = false;
                    CurrentOptions.CompactMode = false;
                    CurrentOptions.DisableStickers = false;
                    CurrentOptions.DisableVBS = false;
                    CurrentOptions.DisableCoPilotAI = false;

                    CurrentOptions.DisableHPET = false;
                    CurrentOptions.EnableRegistryBackups = false;
                    CurrentOptions.EnableLoginVerbose = false;

                    CurrentOptions.RemoveMenusDelay = false;
                    CurrentOptions.ShowAllTrayIcons = false;
                    CurrentOptions.DisableModernStandby = false;
                    CurrentOptions.EnableUtcTime = false;
                    CurrentOptions.DisableNewsInterests = false;
                    CurrentOptions.HideTaskbarSearch = false;
                    CurrentOptions.HideTaskbarWeather = false;

                    SaveSettings();
                }
            }
            else
            {
                CurrentOptions = JsonConvert.DeserializeObject<Options>(File.ReadAllText(SettingsFile));
            }

            // prevent options from corruption
            if (CurrentOptions.Theme == Color.Empty || CurrentOptions.Theme == Color.FromArgb(0, 0, 0, 0))
            {
                CurrentOptions.Theme = Color.FromArgb(153, 102, 204);
            }
            // Preserve the previous Enhance Privacy biometrics behavior for existing user settings.
            // New configurations keep biometrics independent from Enhance Privacy.
            if (File.Exists(SettingsFile))
            {
                JObject savedOptions = JObject.Parse(File.ReadAllText(SettingsFile));
                if (savedOptions.Property(nameof(Options.DisableBiometrics)) == null && CurrentOptions.DisablePrivacyOptions)
                {
                    CurrentOptions.DisableBiometrics = true;
                    SaveSettings();
                }
                // Preserve the location restrictions previously bundled with Enhance Privacy.
                if (savedOptions.Property(nameof(Options.DisableLocationServices)) == null && CurrentOptions.DisablePrivacyOptions)
                {
                    CurrentOptions.DisableLocationServices = true;
                    SaveSettings();
                }
                // Preserve the HAGS state previously coupled to Gaming Mode in older versions.
                if (savedOptions.Property(nameof(Options.EnableHAGS)) == null)
                {
                    CurrentOptions.EnableHAGS = CurrentOptions.EnableGamingMode;
                    SaveSettings();
                }
            }

            // generate random telemetry ID if not present
            //if (string.IsNullOrEmpty(CurrentOptions.TelemetryClientID))
            //{
            //    CurrentOptions.TelemetryClientID = Guid.NewGuid().ToString().ToUpperInvariant();
            //    SaveSettings();
            //}

            LoadTranslation();
        }

        internal static void LoadTranslation()
        {
            // load proper translation list
            try
            {
                if (CurrentOptions.LanguageCode == LanguageCode.EN) TranslationList = JObject.Parse(Properties.Resources.EN);
                if (CurrentOptions.LanguageCode == LanguageCode.RU) TranslationList = JObject.Parse(Properties.Resources.RU);
                if (CurrentOptions.LanguageCode == LanguageCode.EL) TranslationList = JObject.Parse(Properties.Resources.EL);
                if (CurrentOptions.LanguageCode == LanguageCode.TR) TranslationList = JObject.Parse(Properties.Resources.TR);
                if (CurrentOptions.LanguageCode == LanguageCode.DE) TranslationList = JObject.Parse(Properties.Resources.DE);
                if (CurrentOptions.LanguageCode == LanguageCode.ES) TranslationList = JObject.Parse(Properties.Resources.ES);
                if (CurrentOptions.LanguageCode == LanguageCode.PT) TranslationList = JObject.Parse(Properties.Resources.PT);
                if (CurrentOptions.LanguageCode == LanguageCode.FR) TranslationList = JObject.Parse(Properties.Resources.FR);
                if (CurrentOptions.LanguageCode == LanguageCode.IT) TranslationList = JObject.Parse(Properties.Resources.IT);
                if (CurrentOptions.LanguageCode == LanguageCode.CN) TranslationList = JObject.Parse(Properties.Resources.CN);
                if (CurrentOptions.LanguageCode == LanguageCode.CZ) TranslationList = JObject.Parse(Properties.Resources.CZ);
                if (CurrentOptions.LanguageCode == LanguageCode.TW) TranslationList = JObject.Parse(Properties.Resources.TW);
                if (CurrentOptions.LanguageCode == LanguageCode.KO) TranslationList = JObject.Parse(Properties.Resources.KO);
                if (CurrentOptions.LanguageCode == LanguageCode.PL) TranslationList = JObject.Parse(Properties.Resources.PL);
                if (CurrentOptions.LanguageCode == LanguageCode.AR) TranslationList = JObject.Parse(Properties.Resources.AR);
                if (CurrentOptions.LanguageCode == LanguageCode.KU) TranslationList = JObject.Parse(Properties.Resources.KU);
                if (CurrentOptions.LanguageCode == LanguageCode.HU) TranslationList = JObject.Parse(Properties.Resources.HU);
                if (CurrentOptions.LanguageCode == LanguageCode.RO) TranslationList = JObject.Parse(Properties.Resources.RO);
                if (CurrentOptions.LanguageCode == LanguageCode.NL) TranslationList = JObject.Parse(Properties.Resources.NL);
                if (CurrentOptions.LanguageCode == LanguageCode.UA) TranslationList = JObject.Parse(Properties.Resources.UA);
                if (CurrentOptions.LanguageCode == LanguageCode.JA) TranslationList = JObject.Parse(Properties.Resources.JA);
                if (CurrentOptions.LanguageCode == LanguageCode.FA) TranslationList = JObject.Parse(Properties.Resources.FA);
                if (CurrentOptions.LanguageCode == LanguageCode.NE) TranslationList = JObject.Parse(Properties.Resources.NE);
                if (CurrentOptions.LanguageCode == LanguageCode.BG) TranslationList = JObject.Parse(Properties.Resources.BG);
                if (CurrentOptions.LanguageCode == LanguageCode.VN) TranslationList = JObject.Parse(Properties.Resources.VN);
                if (CurrentOptions.LanguageCode == LanguageCode.UR) TranslationList = JObject.Parse(Properties.Resources.UR);
                if (CurrentOptions.LanguageCode == LanguageCode.ID) TranslationList = JObject.Parse(Properties.Resources.ID);
                if (CurrentOptions.LanguageCode == LanguageCode.HR) TranslationList = JObject.Parse(Properties.Resources.HR);
                if (CurrentOptions.LanguageCode == LanguageCode.BS) TranslationList = JObject.Parse(Properties.Resources.BS);
                if (CurrentOptions.LanguageCode == LanguageCode.SR) TranslationList = JObject.Parse(Properties.Resources.SR);
                if (CurrentOptions.LanguageCode == LanguageCode.SL) TranslationList = JObject.Parse(Properties.Resources.SL);
            }
            catch (Exception ex)
            {
                Logger.LogError("Options.LoadTranslation", ex.Message, ex.StackTrace);
                TranslationList = JObject.Parse(Properties.Resources.EN);
            }
        }
    }
}

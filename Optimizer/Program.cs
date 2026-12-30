using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace Optimizer {
    static class Program {
        /// <summary>
        /// Version properties. Do NOT leave them empty
        /// </summary>
        internal readonly static float Major = 18;
        internal readonly static float Minor = 3;
        internal readonly static bool EXPERIMENTAL_BUILD = false;

        internal static string GetCurrentVersionTostring()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}.{1}", Major, Minor);
        }

        internal static float GetCurrentVersionToFloat()
        {
            return float.Parse(GetCurrentVersionTostring(), CultureInfo.InvariantCulture);
        }

        internal static bool SILENT_MODE = false;
        internal static int DPI_PREFERENCE;

        // Enables the corresponding Windows tab for Windows Server machines,
        // as well as the Advanced tweaks tab
        internal static bool UNSAFE_MODE = false;

        const string _jsonAssembly = @"Optimizer.Newtonsoft.Json.dll";

        internal static MainForm _MainForm;

        static string _adminMissingMessage = "Optimizer needs to be run as administrator!\nApp will now close...";
        static string _unsupportedMessage = "Optimizer works with Windows 7 and higher!\nApp will now close...";

        static string _confInvalidVersionMsg = "Windows version does not match!";
        static string _confInvalidFormatMsg = "Config file is in invalid format!";
        static string _confNotFoundMsg = "Config file does not exist!";
        static string _argInvalidMsg = "Invalid argument! Example: Optimizer.exe /config=win10.json";
        static string _alreadyRunningMsg = "Optimizer is already running in the background!";

        const string MUTEX_GUID = @"{DEADMOON-0EFC7B8A-D1FC-467F-B4B1-0117C643FE19-OPTIMIZER}";
        internal static Mutex MUTEX;
        static bool _notRunning;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] switches)
        {
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            AppDomain.CurrentDomain.AssemblyResolve += CurrentDomain_AssemblyResolve;
            EmbeddedAssembly.Load(_jsonAssembly, _jsonAssembly.Replace("Optimizer.", string.Empty));

            DPI_PREFERENCE = Convert.ToInt32(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ThemeManager", "LastLoadedDPI", "96"));
            if (DPI_PREFERENCE <= 0)
            {
                DPI_PREFERENCE = 96;
            }

            if (Environment.OSVersion.Version.Major >= 6) SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // single-instance mechanism
            MUTEX = new Mutex(true, MUTEX_GUID, out _notRunning);

            if (!_notRunning)
            {
                FluentMessageBox.Show(_alreadyRunningMsg, "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Environment.Exit(0);
                return;
            }

            if (!Utilities.IsAdmin())
            {
                string file = Process.GetCurrentProcess().MainModule.FileName;
                ProcessStartInfo p = new ProcessStartInfo(file);
                p.Verb = "runas";
                p.Arguments = Utilities.JoinCommandLineArguments(switches);
                Process.Start(p);
                Environment.Exit(0);
                return;
            }

            if (!Utilities.IsCompatible())
            {
                HelperForm f = new HelperForm(null, MessageType.Error, _unsupportedMessage);
                f.ShowDialog();
                Environment.Exit(0);
                return;
            }

            CoreHelper.Deploy();

            if (switches.Length == 1)
            {
                string arg = switches[0].Trim().ToLowerInvariant();

                // UNSAFE mode switch (allows running on Windows Server 2008+)
                if (arg == "/unsafe")
                {
                    UNSAFE_MODE = true;
                    StartMainForm();
                    return;
                }

                if (arg == "/repair")
                {
                    Utilities.Repair(true);
                    return;
                }

                if (arg == "/disablehpet")
                {
                    RunHpetCommand(true);
                    Environment.Exit(0);
                    return;
                }
                if (arg == "/enablehpet")
                {
                    RunHpetCommand(false);
                    Environment.Exit(0);
                    return;
                }

                // [!!!] unlock all cores instruction 
                if (arg == "/unlockcores")
                {
                    Utilities.UnlockAllCores();
                    Environment.Exit(0);
                    return;
                }

                if (arg.StartsWith("/svchostsplit="))
                {
                    string x = arg.Replace("/svchostsplit=", string.Empty);
                    bool isValid = !x.Any(c => !char.IsDigit(c));
                    int ramInGb;
                    bool succeeded = isValid && int.TryParse(x, out ramInGb) && ramInGb > 0 &&
                        Utilities.DisableSvcHostProcessSplitting(ramInGb);
                    Environment.Exit(succeeded ? 0 : 1);
                    return;
                }

                if (arg == "/resetsvchostsplit")
                {
                    bool succeeded = Utilities.EnableSvcHostProcessSplitting();
                    Environment.Exit(succeeded ? 0 : 1);
                    return;
                }

                if (arg == "/version")
                {
                    if (!EXPERIMENTAL_BUILD) FluentMessageBox.Show($"Optimizer: {GetCurrentVersionTostring()}\n\nCoded by: deadmoon © ∞\n\nhttps://github.com/hellzerg/optimizer", "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    else FluentMessageBox.Show("Optimizer: EXPERIMENTAL BUILD. PLEASE DELETE AFTER TESTING.\n\nCoded by: deadmoon © ∞\n\nhttps://github.com/hellzerg/optimizer", "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Information);

                    Environment.Exit(0);
                    return;
                }
                // instruct to restart in safe-mode
                if (arg == "/restart=safemode")
                {
                    RestartInSafeMode();
                }

                // instruct to restart normally
                if (arg == "/restart=normal")
                {
                    RestartInNormalMode();
                }

                // other options for disabling specific tools
                if (arg.StartsWith("/disable="))
                {
                    string x = arg.Replace("/disable=", string.Empty);
                    string[] opts = x.Split(',');

                    bool? o1, o2, o3, o4, o5, o6, o7, o8;
                    if (opts.Contains(Constants.INDICIUM_TOOL)) o1 = true; else o1 = null;
                    if (opts.Contains(Constants.UWP_TOOL)) o2 = true; else o2 = null;
                    if (opts.Contains(Constants.APPS_TOOL)) o3 = true; else o3 = null;
                    if (opts.Contains(Constants.HOSTS_EDITOR)) o4 = true; else o4 = null;
                    if (opts.Contains(Constants.STARTUP_TOOL)) o5 = true; else o5 = null;
                    if (opts.Contains(Constants.CLEANER_TOOL)) o6 = true; else o6 = null;
                    if (opts.Contains(Constants.INTEGRATOR_TOOL)) o7 = true; else o7 = null;
                    if (opts.Contains(Constants.PINGER_TOOL)) o8 = true; else o8 = null;

                    StartMainForm(new bool?[] { o1, o2, o3, o4, o5, o6, o7, o8 });
                    return;
                }

                if (arg.StartsWith("/config="))
                {
                    UNSAFE_MODE = true;
                    string fileName = switches[0].Trim().Substring("/config=".Length);

                    if (!File.Exists(fileName))
                    {
                        FluentMessageBox.Show(_confNotFoundMsg, "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        Environment.Exit(0);
                        return;
                    }

                    SilentOps.GetSilentConfig(fileName);

                    if (SilentOps.CurrentSilentConfig == null)
                    {
                        FluentMessageBox.Show(_confInvalidFormatMsg, "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        Environment.Exit(0);
                        return;
                    }
                    if (!SilentOps.ProcessWindowsVersionCompatibility())
                    {
                        FluentMessageBox.Show(_confInvalidVersionMsg, "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        Environment.Exit(0);
                        return;
                    }
                    SILENT_MODE = true;
                    LoadSettings();
                    SilentOps.ProcessAllActions();
                    OptionsHelper.SaveSettings();
                }
            }
            else
            {
                StartMainForm();
            }
        }

        private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception error = (Exception)e.ExceptionObject;
            Logger.LogError("Program.Main-UnhandledException", error.Message, error.StackTrace);
        }

        private static void LoadSettings()
        {
            // load settings, if there is no settings, load defaults
            try
            {
                // show FirstRunForm/Language Selector if app is running first time
                if (!File.Exists(OptionsHelper.SettingsFile))
                {
                    OptionsHelper.LoadSettings();
                    if (!SILENT_MODE)
                    {
                        using (FirstRunForm selector = new FirstRunForm())
                        {
                            if (selector.ShowDialog() == DialogResult.OK)
                                OptionsHelper.CurrentOptions.LanguageCode = selector.SelectedLanguageCode;
                        }

                        OptionsHelper.SaveSettings();
                        OptionsHelper.LoadTranslation();
                    }
                }
                else
                {
                    OptionsHelper.LoadSettings();
                }

                //if (!Options.CurrentOptions.DisableOptimizerTelemetry)
                //{
                //    TelemetryHelper.EnableTelemetryService();
                //}

                // ideal place to replace internal messages from translation list
                _adminMissingMessage = OptionsHelper.TranslationList["adminMissingMsg"];
                _unsupportedMessage = OptionsHelper.TranslationList["unsupportedMsg"];
                _confInvalidFormatMsg = OptionsHelper.TranslationList["confInvalidFormatMsg"];
                _confInvalidVersionMsg = OptionsHelper.TranslationList["confInvalidVersionMsg"];
                _confNotFoundMsg = OptionsHelper.TranslationList["confNotFoundMsg"];
                _argInvalidMsg = OptionsHelper.TranslationList["argInvalidMsg"];
                _alreadyRunningMsg = OptionsHelper.TranslationList["alreadyRunningMsg"];
            }
            catch (Exception ex)
            {
                Logger.LogError("Program.Main-LoadSettings", ex.Message, ex.StackTrace);
                Environment.Exit(0);
            }
        }


        private static void RunHpetCommand(bool disable)
        {
            string operation = disable ? "Disable HPET" : "Enable HPET";
            ActivityLogScope activity = ActivityLogService.BeginGroup(
                disable ? "boot.hpet.disable" : "boot.hpet.enable",
                operation,
                disable ? "Updated HPET-related Windows boot configuration." : "Restored default HPET-related Windows boot configuration.",
                "System",
                "Command line");
            Exception failure = null;

            try
            {
                bool succeeded = disable ? Utilities.DisableHPET() : Utilities.EnableHPET();
                if (!succeeded)
                    throw new InvalidOperationException("The Windows boot configuration update did not complete successfully.");

                ActivityLogService.MarkRestartRequired();
            }
            catch (Exception ex)
            {
                failure = ex;
                ActivityLogService.MarkFailure(operation, ex.Message);
                Logger.LogError("Program.RunHpetCommand", ex.Message, ex.StackTrace);
            }
            finally
            {
                if (activity != null) activity.Complete(failure);
            }
        }

        internal static void RestartInSafeMode()
        {
            ActivityLogScope activity = ActivityLogService.BeginGroup(
                "system.boot.safe-mode", "Configure Safe Mode startup",
                "Configured Windows to start in Safe Mode on the next boot.", "System", "Programmatic");
            ActivityLogService.MarkNonRestorable("Boot configuration", "Windows Safe Mode setting", "The prior BCD configuration is not snapshotted for automatic restoration.");
            Utilities.ProcessExecutionResult result = Utilities.RunProcess(
                Utilities.SystemToolPath("bcdedit.exe"), "/set", "{current}", "safeboot", "Minimal");
            if (!result.Succeeded)
            {
                if (activity != null) activity.Complete(result.Exception ?? new InvalidOperationException(result.FailureMessage));
                return;
            }

            ActivityLogService.MarkRestartRequired();
            if (activity != null) activity.Complete();
            Thread.Sleep(500);
            Utilities.Reboot();
            Environment.Exit(0);
        }

        internal static void RestartInNormalMode()
        {
            ActivityLogScope activity = ActivityLogService.BeginGroup(
                "system.boot.normal-mode", "Restore normal startup",
                "Removed the Safe Mode startup override from Windows Boot Configuration Data.", "System", "Programmatic");
            ActivityLogService.MarkNonRestorable("Boot configuration", "Windows Safe Mode setting", "The prior BCD configuration is not snapshotted for automatic restoration.");
            Utilities.ProcessExecutionResult result = Utilities.RunProcess(
                Utilities.SystemToolPath("bcdedit.exe"), "/deletevalue", "{current}", "safeboot");
            if (!result.Succeeded)
            {
                if (activity != null) activity.Complete(result.Exception ?? new InvalidOperationException(result.FailureMessage));
                return;
            }

            ActivityLogService.MarkRestartRequired();
            if (activity != null) activity.Complete();
            Thread.Sleep(500);
            Utilities.Reboot();
            Environment.Exit(0);
        }

        private static bool ShowDisclaimerIfRequired()
        {
            if (SILENT_MODE || OptionsHelper.CurrentOptions.DisclaimerAccepted)
                return true;

            using (DisclaimerForm disclaimer = new DisclaimerForm())
                return disclaimer.ShowDialog() == DialogResult.OK;
        }

        private static void StartMainForm()
        {
            LoadSettings();
            if (!ShowDisclaimerIfRequired()) return;

            _MainForm = new MainForm();
            _MainForm.Load += MainForm_Load;
            Application.Run(_MainForm);
        }

        private static void StartMainForm(bool?[] codes)
        {
            LoadSettings();
            if (!ShowDisclaimerIfRequired()) return;

            _MainForm = new MainForm(codes[0], codes[3], codes[2], codes[1], codes[4], codes[5], codes[6], codes[7]);
            _MainForm.Load += MainForm_Load;
            Application.Run(_MainForm);
        }

        private static void MainForm_Load(object sender, EventArgs e)
        {
            _MainForm.TopMost = true;
            _MainForm.Activate();
            _MainForm.TopMost = false;
        }

        private static Assembly CurrentDomain_AssemblyResolve(object sender, ResolveEventArgs args)
        {
            return EmbeddedAssembly.Get(args.Name);
        }
    }
}

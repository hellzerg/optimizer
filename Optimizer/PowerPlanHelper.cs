using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Optimizer {
    internal sealed class PowerPlanInfo {
        internal string SchemeGuid { get; set; }
        internal string Name { get; set; }
        public string DisplayName { get; set; }
        internal bool IsActive { get; set; }
        internal bool IsUltimatePerformance { get; set; }
        internal bool IsRecommended
        {
            get { return string.Equals(SchemeGuid, PowerPlanHelper.BalancedSchemeGuid, StringComparison.OrdinalIgnoreCase); }
        }

        public override string ToString()
        {
            return DisplayName ?? Name ?? base.ToString();
        }
    }

    internal enum UltimatePerformanceSupportState {
        Unknown,
        AlreadyAvailable,
        ReadyToAttempt,
        ModernStandbyCaution,
        UnsupportedWindows,
        UnsupportedBuild,
        UnsupportedServerMode,
        ServerUnsafeMode
    }

    internal sealed class UltimatePerformanceSupportInfo {
        internal UltimatePerformanceSupportState State { get; set; }
        internal bool CanAttemptCreation { get; set; }
        internal bool? SupportsModernStandby { get; set; }
        internal string WindowsName { get; set; }
        internal int? WindowsBuild { get; set; }
    }

    /// <summary>Reads and changes Windows power schemes through the built-in powercfg utility.</summary>
    internal static class PowerPlanHelper {
        internal const string BalancedSchemeGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
        internal const string PowerSaverSchemeGuid = "a1841308-3541-4fab-bc81-f71556f20b4a";
        internal const string HighPerformanceSchemeGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        internal const string UltimatePerformanceSchemeGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";

        static string Text(Func<string, string, string> translate, string key, string fallback)
        {
            if (translate == null) return fallback;
            try
            {
                string value = translate(key, fallback);
                return string.IsNullOrEmpty(value) ? fallback : value;
            }
            catch
            {
                return fallback;
            }
        }

        const int ProcessTimeoutMilliseconds = 15000;
        static readonly Regex SchemeGuidPattern = new Regex(
            @"(?<guid>\b[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}\b)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// Estimates whether the Ultimate Performance template can be instantiated on this
        /// device. This is advisory only: edition alone is not a reliable gate, and Modern
        /// Standby, firmware, OEM power providers or policy may affect actual creation.
        /// </summary>
        internal static UltimatePerformanceSupportInfo AssessUltimatePerformance(IList<PowerPlanInfo> plans)
        {
            UltimatePerformanceSupportInfo assessment = new UltimatePerformanceSupportInfo
            {
                State = UltimatePerformanceSupportState.Unknown,
                CanAttemptCreation = true
            };

            if (plans != null && plans.Any(plan => plan != null && plan.IsUltimatePerformance))
            {
                assessment.State = UltimatePerformanceSupportState.AlreadyAvailable;
                assessment.CanAttemptCreation = false;
                return assessment;
            }

            // S0 capability is independent of the product edition and can still be useful when
            // Windows identity/build detection is incomplete. It is advisory, never a blocker.
            assessment.SupportsModernStandby = SystemProfileDetector.ReadModernStandbySupport();

            WindowsIdentityInfo windows = SystemProfileDetector.ReadWindowsIdentity();
            if (windows == null || !windows.IsKnown)
                return assessment;

            assessment.WindowsName = windows.ProductName;
            assessment.WindowsBuild = windows.Build;

            if (windows.IsServer)
            {
                if (!Program.UNSAFE_MODE)
                {
                    assessment.State = UltimatePerformanceSupportState.UnsupportedServerMode;
                    assessment.CanAttemptCreation = false;
                    return assessment;
                }

                // Server is outside the documented client baseline. In explicit /unsafe mode
                // leave the operation attemptable, but do not claim that the template is supported.
                assessment.State = UltimatePerformanceSupportState.ServerUnsafeMode;
                return assessment;
            }

            bool isSupportedWindows = windows.OptimizerVersion == WindowsVersion.Windows10 ||
                windows.OptimizerVersion == WindowsVersion.Windows11;
            if (!isSupportedWindows)
            {
                assessment.State = UltimatePerformanceSupportState.UnsupportedWindows;
                assessment.CanAttemptCreation = false;
                return assessment;
            }

            // Ultimate Performance shipped with Windows 10 version 1803. Use the first
            // generally available build rather than relying on preview build 17083.
            if (windows.Build.HasValue && windows.Build.Value < 17134)
            {
                assessment.State = UltimatePerformanceSupportState.UnsupportedBuild;
                assessment.CanAttemptCreation = false;
                return assessment;
            }

            if (!windows.Build.HasValue)
                return assessment;

            if (assessment.SupportsModernStandby == true)
                assessment.State = UltimatePerformanceSupportState.ModernStandbyCaution;
            else if (assessment.SupportsModernStandby == false)
                assessment.State = UltimatePerformanceSupportState.ReadyToAttempt;

            // Modern Standby is a warning, not a hard block. Some such devices can still
            // instantiate the template; the explicit creation operation and subsequent /list
            // verification are the only reliable way to establish availability.
            return assessment;
        }

        internal static bool TryGetAvailablePlans(out List<PowerPlanInfo> plans, out string activeSchemeGuid, out string failure, Func<string, string, string> translate = null)
        {
            plans = new List<PowerPlanInfo>();
            activeSchemeGuid = string.Empty;
            failure = null;

            PowerCfgExecutionResult result = RunPowerCfg(translate, "/list");
            if (!result.Succeeded)
            {
                failure = result.GetFailureMessage(translate);
                return false;
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int recognizedCount = 0;
            using (StringReader reader = new StringReader(result.StandardOutput ?? string.Empty))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    Match match = SchemeGuidPattern.Match(line);
                    if (!match.Success) continue;

                    Guid parsedGuid;
                    if (!Guid.TryParse(match.Groups["guid"].Value, out parsedGuid)) continue;
                    string schemeGuid = parsedGuid.ToString("D");
                    if (!seen.Add(schemeGuid)) continue;
                    recognizedCount++;

                    bool isActive = line.TrimEnd().EndsWith("*", StringComparison.Ordinal);
                    if (isActive) activeSchemeGuid = schemeGuid;

                    // This is the hidden duplication source, not a selectable power plan.
                    if (string.Equals(schemeGuid, UltimatePerformanceSchemeGuid, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string name = ExtractSchemeName(line, match, translate);
                    PowerPlanInfo plan = new PowerPlanInfo
                    {
                        SchemeGuid = schemeGuid,
                        Name = name,
                        IsActive = isActive
                    };
                    plan.IsUltimatePerformance = IsUltimatePerformance(plan);
                    plans.Add(plan);
                }
            }

            if (recognizedCount == 0)
            {
                failure = Text(translate, "powerPlanNoRecognizedSchemes", "powercfg /list succeeded but returned no recognizable scheme GUIDs.") +
                    Environment.NewLine + TrimOutput(result.StandardOutput, translate);
                return false;
            }

            if (plans.Count == 0)
            {
                failure = Text(translate, "powerPlanOnlyTemplateScheme", "powercfg /list returned only the built-in Ultimate Performance template; no selectable power schemes were found.") +
                    Environment.NewLine + TrimOutput(result.StandardOutput, translate);
                return false;
            }

            if (string.IsNullOrWhiteSpace(activeSchemeGuid))
            {
                string detectedActive;
                string activeFailure;
                if (TryGetActiveSchemeGuid(out detectedActive, out activeFailure, translate))
                    activeSchemeGuid = detectedActive;
            }

            foreach (PowerPlanInfo plan in plans)
            {
                plan.IsActive = !string.IsNullOrWhiteSpace(activeSchemeGuid) &&
                    string.Equals(plan.SchemeGuid, activeSchemeGuid, StringComparison.OrdinalIgnoreCase);
            }

            plans.Sort(ComparePlans);
            return true;
        }

        static string ExtractSchemeName(string line, Match guidMatch, Func<string, string, string> translate = null)
        {
            int open = line.IndexOf('(', guidMatch.Index + guidMatch.Length);
            int close = line.LastIndexOf(')');
            if (open >= 0 && close > open)
            {
                string name = line.Substring(open + 1, close - open - 1).Trim();
                if (name.Length > 0) return name;
            }

            return string.Format(Text(translate, "powerPlanPowerPlanFallback", "Power plan {0}"), guidMatch.Groups["guid"].Value);
        }

        internal static bool TryGetActiveSchemeGuid(out string schemeGuid, out string failure, Func<string, string, string> translate = null)
        {
            schemeGuid = string.Empty;
            failure = null;

            PowerCfgExecutionResult result = RunPowerCfg(translate, "/getactivescheme");
            if (!result.Succeeded)
            {
                failure = result.GetFailureMessage(translate);
                return false;
            }

            Match match = SchemeGuidPattern.Match(result.StandardOutput ?? string.Empty);
            if (!match.Success)
            {
                failure = Text(translate, "powerPlanActiveGuidInvalid", "Windows did not return a valid active power scheme GUID.");
                return false;
            }

            Guid parsedGuid;
            if (!Guid.TryParse(match.Groups["guid"].Value, out parsedGuid))
            {
                failure = Text(translate, "powerPlanActiveGuidMalformed", "Windows returned an invalid active power scheme GUID.");
                return false;
            }

            schemeGuid = parsedGuid.ToString("D");
            return true;
        }

        internal static bool TrySetActiveScheme(string schemeGuid, out string failure, Func<string, string, string> translate = null)
        {
            failure = null;
            Guid parsedGuid;
            if (!Guid.TryParse(schemeGuid, out parsedGuid))
            {
                failure = Text(translate, "powerPlanSelectedGuidInvalid", "The selected power scheme identifier is invalid.");
                return false;
            }

            PowerCfgExecutionResult result = RunPowerCfg(translate, "/setactive", parsedGuid.ToString("D"));
            if (!result.Succeeded)
            {
                failure = result.GetFailureMessage(translate);
                return false;
            }

            // Callers verify the active GUID separately so they can record an uncertain or
            // partial outcome if Windows accepts the command but state verification fails.
            return true;
        }

        internal static bool SchemeExists(string schemeGuid)
        {
            Guid parsedGuid;
            if (!Guid.TryParse(schemeGuid, out parsedGuid)) return false;

            List<PowerPlanInfo> plans;
            string activeGuid;
            string failure;
            return TryGetAvailablePlans(out plans, out activeGuid, out failure) &&
                plans.Any(plan => string.Equals(plan.SchemeGuid, parsedGuid.ToString("D"), StringComparison.OrdinalIgnoreCase));
        }

        internal static bool TryCreateUltimatePerformance(out PowerPlanInfo createdPlan, out bool alreadyExists, out string failure, out string failureSummary, Func<string, string, string> translate = null)
        {
            createdPlan = null;
            alreadyExists = false;
            failure = null;
            failureSummary = null;

            List<PowerPlanInfo> plans;
            string activeGuid;
            if (!TryGetAvailablePlans(out plans, out activeGuid, out failure, translate)) return false;

            PowerPlanInfo existing = plans.FirstOrDefault(plan => plan.IsUltimatePerformance);
            if (existing != null)
            {
                createdPlan = existing;
                alreadyExists = true;
                return true;
            }

            // Let Windows generate the destination GUID, as in Microsoft's documented command
            // syntax and the referenced Windows 10/11 examples. The returned GUID is only a
            // candidate until a fresh /list enumeration confirms that Windows registered it.
            PowerCfgExecutionResult duplicateResult = RunPowerCfg(translate,
                "/duplicatescheme", UltimatePerformanceSchemeGuid);

            string duplicateOutput = JoinOutput(duplicateResult.StandardOutput, duplicateResult.StandardError);
            Guid reportedGuid = FindFirstNonTemplateGuid(duplicateOutput);
            bool reportedGuidExistedBefore = reportedGuid != Guid.Empty && plans.Any(plan =>
                string.Equals(plan.SchemeGuid, reportedGuid.ToString("D"), StringComparison.OrdinalIgnoreCase));

            PowerCfgExecutionResult lastListResult = null;
            List<PowerPlanInfo> verifiedPlans = null;
            string verifiedActiveGuid = string.Empty;
            Guid verifiedGuid = Guid.Empty;

            // /list normally reflects creation immediately. Retry briefly to tolerate a slow
            // power-scheme provider rather than declaring failure after a single stale read.
            for (int attempt = 0; attempt < 4 && verifiedGuid == Guid.Empty; attempt++)
            {
                lastListResult = RunPowerCfg(translate, "/list");
                if (lastListResult.Succeeded)
                {
                    verifiedPlans = ParsePowerSchemeList(lastListResult.StandardOutput, out verifiedActiveGuid, translate);
                    if (reportedGuid != Guid.Empty && !reportedGuidExistedBefore &&
                        ContainsGuid(lastListResult.StandardOutput, reportedGuid))
                        verifiedGuid = reportedGuid;

                    // If output parsing failed, accept only one newly listed non-template
                    // scheme. The before/after diff prevents an unrelated existing plan from
                    // being mistaken for the result of this operation.
                    if (verifiedGuid == Guid.Empty && reportedGuid == Guid.Empty && duplicateResult.Succeeded)
                    {
                        List<PowerPlanInfo> newlyListed = verifiedPlans.Where(plan => !plans.Any(existingPlan =>
                            string.Equals(existingPlan.SchemeGuid, plan.SchemeGuid, StringComparison.OrdinalIgnoreCase))).ToList();
                        if (newlyListed.Count == 1)
                            Guid.TryParse(newlyListed[0].SchemeGuid, out verifiedGuid);
                    }
                }

                if (verifiedGuid == Guid.Empty && attempt < 3)
                    Thread.Sleep(250);
            }

            if (verifiedGuid == Guid.Empty)
            {
                // Query the exact destination as an independent diagnostic. This differentiates
                // a missing scheme from a /list formatting/parsing problem.
                PowerCfgExecutionResult reportedQueryResult = reportedGuid != Guid.Empty && !reportedGuidExistedBefore
                    ? RunPowerCfg(translate, "/query", reportedGuid.ToString("D"))
                    : null;
                PowerCfgExecutionResult sleepStateResult = RunPowerCfg(translate, "/a");
                bool? modernStandby = SystemProfileDetector.ReadModernStandbySupport();

                string queryDetails = reportedQueryResult == null
                    ? string.Empty
                    : Environment.NewLine + string.Format(
                        Text(translate, "powerPlanDiagnosticQueryCheck", "powercfg /query check for the returned GUID:{0}{1}"),
                        Environment.NewLine, reportedQueryResult.GetFailureMessage(translate));
                string modernStandbyText = !modernStandby.HasValue
                    ? Text(translate, "powerPlanUnknown", "Unknown")
                    : modernStandby.Value
                        ? Text(translate, "powerPlanDiagnosticS0Detected", "Detected (S0 Low Power Idle)")
                        : Text(translate, "powerPlanDiagnosticS0NotDetected", "Not detected");
                string failureDetails = string.Format(
                    Text(translate, "powerPlanUltimateDiagnosticFormat",
                        "Ultimate Performance creation could not be verified.{0}GUID returned by powercfg: {1}{0}GUID existed before creation: {2}{0}Duplicate command succeeded: {3}{0}Duplicate command result:{0}{4}{0}Latest powercfg /list result:{0}{5}{6}Modern Standby capability: {7}{0}Sleep states (powercfg /a):{0}{8}{0}Raw duplicate output:{0}{9}{0}Raw /list output:{0}{10}"),
                    Environment.NewLine,
                    reportedGuid == Guid.Empty ? Text(translate, "powerPlanUnknown", "Unknown") : reportedGuid.ToString("D"),
                    reportedGuidExistedBefore,
                    duplicateResult.Succeeded,
                    duplicateResult.GetFailureMessage(translate),
                    lastListResult == null ? Text(translate, "powerPlanDiagnosticNotExecuted", "(not executed)") : lastListResult.GetFailureMessage(translate),
                    queryDetails,
                    modernStandbyText,
                    sleepStateResult.GetFailureMessage(translate),
                    TrimOutput(duplicateOutput, translate),
                    lastListResult == null ? Text(translate, "powerPlanDiagnosticNoOutput", "(no output)") : TrimOutput(lastListResult.StandardOutput, translate));

                failure = failureDetails;
                failureSummary = reportedGuid != Guid.Empty && !reportedGuidExistedBefore
                    ? string.Format(Text(translate, "powerPlanUltimateGuidNotListed",
                        "powercfg returned {0}, but a fresh /list did not show it. Windows did not confirm creation; check Modern Standby, OEM firmware and managed policy."), reportedGuid.ToString("D"))
                    : Text(translate, "powerPlanUltimateCreationUnverified",
                        "Windows did not confirm plan creation. See the creation details and Activity Logs for the powercfg result.");
                if (reportedQueryResult != null && reportedQueryResult.Succeeded)
                {
                    ActivityLogService.MarkNonRestorable(
                        Text(translate, "powerPlanCreateActivityTitle", "Create Ultimate Performance plan"), reportedGuid.ToString("D"),
                        Text(translate, "powerPlanActivityQueryNotListed", "powercfg /query could access a scheme that was absent from powercfg /list. Verify the scheme manually before retrying."));
                }
                Logger.LogError("PowerPlanHelper.TryCreateUltimatePerformance", failure, null);
                return false;
            }

            createdPlan = verifiedPlans.FirstOrDefault(plan => string.Equals(
                plan.SchemeGuid, verifiedGuid.ToString("D"), StringComparison.OrdinalIgnoreCase));
            if (createdPlan == null)
            {
                // The raw /list output is authoritative. If a localized or unusual display line
                // defeated the name parser, do not hide a GUID that Windows explicitly listed.
                createdPlan = new PowerPlanInfo
                {
                    SchemeGuid = verifiedGuid.ToString("D"),
                    Name = "Ultimate Performance",
                    IsActive = string.Equals(verifiedActiveGuid, verifiedGuid.ToString("D"), StringComparison.OrdinalIgnoreCase)
                };
                verifiedPlans.Add(createdPlan);
            }

            // Normalize the new scheme's name so Power Options and Optimizer identify it consistently.
            PowerCfgExecutionResult renameResult = RunPowerCfg(translate,
                "/changename", verifiedGuid.ToString("D"), "Ultimate Performance");
            if (renameResult.Succeeded) createdPlan.Name = "Ultimate Performance";

            createdPlan.IsUltimatePerformance = true;
            createdPlan.DisplayName = "Ultimate Performance";
            return true;
        }

        static List<PowerPlanInfo> ParsePowerSchemeList(string output, out string activeSchemeGuid, Func<string, string, string> translate = null)
        {
            List<PowerPlanInfo> plans = new List<PowerPlanInfo>();
            activeSchemeGuid = string.Empty;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            using (StringReader reader = new StringReader(output ?? string.Empty))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    Match match = SchemeGuidPattern.Match(line);
                    if (!match.Success) continue;

                    Guid guid;
                    if (!Guid.TryParse(match.Groups["guid"].Value, out guid)) continue;
                    string normalized = guid.ToString("D");
                    if (!seen.Add(normalized)) continue;

                    bool isActive = line.TrimEnd().EndsWith("*", StringComparison.Ordinal);
                    if (isActive) activeSchemeGuid = normalized;
                    if (string.Equals(normalized, UltimatePerformanceSchemeGuid, StringComparison.OrdinalIgnoreCase)) continue;

                    PowerPlanInfo plan = new PowerPlanInfo
                    {
                        SchemeGuid = normalized,
                        Name = ExtractSchemeName(line, match, translate),
                        IsActive = isActive
                    };
                    plan.IsUltimatePerformance = IsUltimatePerformance(plan);
                    plans.Add(plan);
                }
            }

            return plans;
        }

        static bool ContainsGuid(string output, Guid guid)
        {
            if (guid == Guid.Empty || string.IsNullOrEmpty(output)) return false;
            string value = guid.ToString("D");
            return Regex.IsMatch(output,
                @"(?<![0-9a-f])" + Regex.Escape(value) + @"(?![0-9a-f])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        static Guid FindFirstNonTemplateGuid(string output)
        {
            if (string.IsNullOrEmpty(output)) return Guid.Empty;
            MatchCollection matches = SchemeGuidPattern.Matches(output);
            foreach (Match match in matches)
            {
                Guid candidate;
                if (!Guid.TryParse(match.Groups["guid"].Value, out candidate)) continue;
                if (string.Equals(candidate.ToString("D"), UltimatePerformanceSchemeGuid, StringComparison.OrdinalIgnoreCase))
                    continue;
                return candidate;
            }
            return Guid.Empty;
        }

        internal static void RecordActivePlanChange(string previousSchemeGuid, string appliedSchemeGuid,
            string previousName, string appliedName)
        {
            ActivityLogService.RecordPowerPlanChange(previousSchemeGuid, appliedSchemeGuid,
                previousName, appliedName);
        }

        internal static string GetDisplayName(PowerPlanInfo plan, Func<string, string, string> translate)
        {
            if (plan == null) return string.Empty;
            // Preserve user-renamed scheme names, but localize the built-in Ultimate Performance label.
            string name = plan.IsUltimatePerformance
                ? translate("powerPlanUltimate", "Ultimate Performance")
                : plan.Name;

            if (plan.IsRecommended)
                name += " (" + translate("powerPlanRecommended", "Recommended") + ")";

            return name;
        }

        static bool IsUltimatePerformance(PowerPlanInfo plan)
        {
            if (plan == null) return false;
            // The built-in GUID is a source template, not a selectable duplicate. It is filtered
            // from TryGetAvailablePlans and must never suppress the explicit creation action.
            if (string.Equals(plan.SchemeGuid, UltimatePerformanceSchemeGuid, StringComparison.OrdinalIgnoreCase)) return false;
            if (string.Equals(plan.Name, "Ultimate Performance", StringComparison.OrdinalIgnoreCase)) return true;

            Options options = OptionsHelper.CurrentOptions;
            return options != null && !string.IsNullOrWhiteSpace(options.UltimatePerformancePlanGuid) &&
                string.Equals(plan.SchemeGuid, options.UltimatePerformancePlanGuid, StringComparison.OrdinalIgnoreCase);
        }

        static int ComparePlans(PowerPlanInfo left, PowerPlanInfo right)
        {
            int leftOrder = GetOrder(left);
            int rightOrder = GetOrder(right);
            int comparison = leftOrder.CompareTo(rightOrder);
            return comparison != 0 ? comparison : StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
        }

        static int GetOrder(PowerPlanInfo plan)
        {
            if (plan.IsRecommended) return 0;
            if (string.Equals(plan.SchemeGuid, PowerSaverSchemeGuid, StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(plan.SchemeGuid, HighPerformanceSchemeGuid, StringComparison.OrdinalIgnoreCase)) return 2;
            if (plan.IsUltimatePerformance) return 3;
            return 4;
        }

        static PowerCfgExecutionResult RunPowerCfg(Func<string, string, string> translate, params string[] arguments)
        {
            PowerCfgExecutionResult result = new PowerCfgExecutionResult();
            string executable = ResolvePowerCfgPath();
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = string.Join(" ", arguments.Select(QuoteCommandLineArgument)),
                WorkingDirectory = Path.GetDirectoryName(executable),
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            result.Command = startInfo.FileName + " " + startInfo.Arguments;

            using (Process process = new Process { StartInfo = startInfo })
            {
                try
                {
                    if (!process.Start())
                    {
                        result.StartFailure = Text(translate, "powerPlanDiagnosticWindowsCouldNotStart", "Windows could not start powercfg.exe.");
                        return result;
                    }
                    result.Started = true;

                    Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
                    Task<string> standardError = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(ProcessTimeoutMilliseconds))
                    {
                        result.TimedOut = true;
                        try { process.Kill(); } catch { }
                        process.WaitForExit(5000);
                    }
                    else
                    {
                        process.WaitForExit();
                    }

                    if (Task.WaitAll(new Task[] { standardOutput, standardError }, 5000))
                    {
                        result.StandardOutput = standardOutput.Result ?? string.Empty;
                        result.StandardError = standardError.Result ?? string.Empty;
                    }
                    else
                    {
                        result.StandardOutput = standardOutput.Status == TaskStatus.RanToCompletion ? standardOutput.Result : string.Empty;
                        result.StandardError = standardError.Status == TaskStatus.RanToCompletion ? standardError.Result : string.Empty;
                    }

                    if (process.HasExited) result.ExitCode = process.ExitCode;
                }
                catch (Exception ex)
                {
                    result.StartFailure = ex.Message;
                    result.StandardOutput = result.StandardOutput ?? string.Empty;
                    result.StandardError = result.StandardError ?? string.Empty;
                }
            }

            if (!result.Succeeded)
                Logger.LogError("PowerPlanHelper.RunPowerCfg", result.GetFailureMessage(translate), null);
            return result;
        }

        static string ResolvePowerCfgPath()
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess)
            {
                string nativeSystemDirectory = Path.Combine(windows, "Sysnative");
                string nativePowerCfg = Path.Combine(nativeSystemDirectory, "powercfg.exe");
                if (File.Exists(nativePowerCfg)) return nativePowerCfg;
            }

            return Path.Combine(Environment.SystemDirectory, "powercfg.exe");
        }

        static string QuoteCommandLineArgument(string argument)
        {
            argument = argument ?? string.Empty;
            if (argument.Length > 0 && argument.IndexOfAny(new[] { ' ', '\t', '"' }) < 0)
                return argument;

            StringBuilder builder = new StringBuilder();
            builder.Append('"');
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
                    builder.Append('\\', backslashes * 2 + 1);
                    builder.Append('"');
                    backslashes = 0;
                    continue;
                }

                if (backslashes > 0)
                {
                    builder.Append('\\', backslashes);
                    backslashes = 0;
                }
                builder.Append(character);
            }

            if (backslashes > 0) builder.Append('\\', backslashes * 2);
            builder.Append('"');
            return builder.ToString();
        }

        static string JoinOutput(string standardOutput, string standardError)
        {
            if (string.IsNullOrWhiteSpace(standardOutput)) return standardError ?? string.Empty;
            if (string.IsNullOrWhiteSpace(standardError)) return standardOutput ?? string.Empty;
            return standardOutput + Environment.NewLine + standardError;
        }

        static string TrimOutput(string output, Func<string, string, string> translate = null)
        {
            if (string.IsNullOrWhiteSpace(output))
                return Text(translate, "powerPlanDiagnosticNoOutput", "(no output)");
            const int maximumLength = 1800;
            string value = output.Trim();
            return value.Length <= maximumLength
                ? value
                : value.Substring(0, maximumLength) + Text(translate, "powerPlanDiagnosticTruncated", " … (truncated)");
        }

        sealed class PowerCfgExecutionResult {
            internal bool Started;
            internal bool TimedOut;
            internal int ExitCode = -1;
            internal string Command;
            internal string StartFailure;
            internal string StandardOutput = string.Empty;
            internal string StandardError = string.Empty;

            internal bool Succeeded { get { return Started && !TimedOut && ExitCode == 0; } }

            internal string FailureMessage { get { return GetFailureMessage(null); } }

            internal string GetFailureMessage(Func<string, string, string> translate)
            {
                StringBuilder message = new StringBuilder();
                if (!string.IsNullOrWhiteSpace(Command))
                    message.Append(string.Format(Text(translate, "powerPlanDiagnosticCommand", "Command: {0}"), Command)).AppendLine();
                if (!string.IsNullOrWhiteSpace(StartFailure))
                    message.Append(string.Format(Text(translate, "powerPlanDiagnosticStartFailure", "Could not execute powercfg.exe: {0}"), StartFailure));
                else if (TimedOut)
                    message.Append(string.Format(Text(translate, "powerPlanDiagnosticTimeout", "powercfg.exe timed out after {0} ms."), ProcessTimeoutMilliseconds));
                else
                    message.Append(string.Format(Text(translate, "powerPlanDiagnosticExitCode", "powercfg.exe exited with code {0}."), ExitCode));

                if (!string.IsNullOrWhiteSpace(StandardOutput))
                    message.AppendLine().Append(string.Format(Text(translate, "powerPlanDiagnosticStdout", "stdout: {0}"), TrimOutput(StandardOutput, translate)));
                if (!string.IsNullOrWhiteSpace(StandardError))
                    message.AppendLine().Append(string.Format(Text(translate, "powerPlanDiagnosticStderr", "stderr: {0}"), TrimOutput(StandardError, translate)));
                return message.ToString();
            }
        }

    }
}

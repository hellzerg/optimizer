# Optimizer — Agent Guidelines

These instructions describe the **current checked-in WinForms project** and the conventions that should be followed when modifying it. They are intentionally based on the repository as it exists, not on a proposed framework migration. If the project is deliberately migrated in a future task, update this document as part of that migration rather than applying modern-.NET assumptions to the current code.

## 1. Current project baseline

- The active application is a C# **Windows Forms** desktop application. The only solution in the current repository is `Optimizer.sln`, which contains `Optimizer/Optimizer.csproj`.
- `Optimizer/Optimizer.csproj` is a classic, non-SDK-style MSBuild project targeting **.NET Framework 4.8** (`TargetFrameworkVersion` is `v4.8`). It uses an explicit `<Compile Include>` list, `packages.config`, framework assembly references and the existing WinForms resource pipeline.
- Restore and build with **NuGet + MSBuild** on Windows. The current CI/release workflow uses `nuget restore` followed by `msbuild`; it does not use `dotnet restore`, `dotnet publish`, runtime identifiers, or a .NET 10 SDK-style project.
- The current project configuration is `Any CPU`. The release workflow stages `bin\Release\Optimizer.exe` as the release executable. Do not assume that the application is currently self-contained, single-file, trimmed, or published separately for x86/x64/ARM64.
- `Optimizer/packages.config` currently declares Newtonsoft.Json 13.0.4. The project embeds `Newtonsoft.Json.dll` and uses `EmbeddedAssembly`; preserve this loading arrangement unless a separately scoped dependency change replaces it and is verified end to end.
- The project also has an existing `System.Management.Automation` reference resolved through a machine-specific GAC path in the project file. This is a legacy constraint, not a pattern to copy into new code. Do not add further GAC or developer-machine references. Any change to this dependency must be deliberate and tested on the Windows build/runtime environments the application supports.
- `src/Optimizer.Wpf` in the supplied snapshot contains old WPF build output, not an active project in `Optimizer.sln`. The active product remains WinForms. Do not extend or use generated WPF output as source code or as a substitute for missing WinForms resources.

### Compatibility baseline

- The current README declares Windows 7, Windows 8/8.1, Windows 10 and Windows 11 client compatibility, plus Windows Server 2008/2012/2016/2019/2022 through `/unsafe`. The implementation classifies Windows versions through `SystemProfileDetector` and `SystemCompatibility`; its internal mapping also recognizes newer Server product names. Treat the detector and startup path as the executable behavior and the README as the current public claim. Do not silently narrow or expand supported OS versions, editions, builds, or Server generations.
- `/unsafe` is a deliberate Server-mode switch. Startup checks, switch parsing, `Program.UNSAFE_MODE`, `Utilities`, `SystemCompatibility`, and the tabs enabled for Server must be considered together when changing this behavior. Do not move or simplify one part of the startup sequence without verifying normal client startup and Server startup.
- `SystemProfileDetector` provides the normalized OS identity and hardware/service inventory consumed by compatibility checks and the System Profile UI. An unavailable or failed inspection is not the same as a negative capability result.

### Supplied archive completeness

The archive used to establish this baseline is not a complete build input. In that archive, `Optimizer/Optimizer.csproj` and `Optimizer/Properties/Resources.resx` reference files that are absent, including the root `feed.json`, `Optimizer/Newtonsoft.Json.dll`, the JSON language files under `Optimizer/Resources/i18n`, flag images under `Optimizer/Resources/Flags`, and the logo under `Optimizer/Resources/Assets`. The `ResXFileRef` targets are therefore unresolved in that archive. Copies of language files under `src/Optimizer.Wpf/bin` are generated WPF output and must not be copied back as assumed source assets.

When working from a supplied archive, verify that these inputs are present before claiming that restore/build validation is possible. If they are absent, report the exact missing inputs; do not fabricate replacements or claim a successful build.

## 2. Repository map and source of truth

| Location | Responsibility |
|---|---|
| `Optimizer/Program.cs` | Entry point, elevation/relaunch, single-instance guard, command-line switches and startup flow. |
| `Optimizer/Forms/MainForm.cs` | Main window and shared form behavior. |
| `Optimizer/Forms/MainForm.*.cs` | Feature-specific partials: activity, cleaner, DNS, hardware, startup, profiles, auditing, networking, hosts, and other tabs. |
| `Optimizer/Controls/` | Reusable WinForms controls, including `ToggleCard`, `FluentButton`, `FluentMessageBox`, `SidebarNav`, `Moon*` controls and `TipBubble`. |
| `Optimizer/Theme/` | Theme palette, typography, theme application, window chrome and related rendering helpers. |
| `Optimizer/Models/` | Persisted options, system profile, hardware, configuration and UI/domain models. |
| `Optimizer/Activity/` | Activity journal, resource mutation tracking, restoration, audit inspection and audit snapshot models. |
| `Optimizer/OptimizeHelper.cs`, `BuiltInRegistryTweaks.cs`, `Utilities.cs` | Core tweak/system-operation implementation and shared Windows helpers. |
| `Optimizer/SystemProfileDetector.cs`, `SystemCompatibility.cs`, `TweakCompatibility.cs` | OS/hardware/service detection and OS/tweak applicability. |
| `Optimizer/OptionsHelper.cs` | Settings serialization, loading, saving, theme state and existing DPI configuration handling. |
| `Optimizer/Properties/Resources.resx` | Embedded application resources, including translation JSON and images referenced by `ResXFileRef`. |
| `Optimizer/Resources/` | Expected source location for `i18n`, `Flags` and `Assets` referenced by the resource file and project. |
| `feed.json` | Root-level feed embedded by the project and also used by the Apps/feed UI. |
| `templates/`, `AUTOMATION.md`, `CONFS.md` | Silent/config automation templates and their documentation. |
| `.github/workflows/` | Current Windows MSBuild release and SignPath workflows. |

Use the source files in the latest project/archive explicitly supplied for the current task. Do not assume an earlier patch, old extraction, generated output, or previous assistant-produced ZIP has been applied. Verify the relevant files in the current input before making a follow-up change.

## 3. Change workflow

1. Read this file before editing. Check for any more-specific `AGENTS.md` in the target directory before changing files there.
2. Trace the complete feature path before changing behavior: UI/control creation, event handler, setting mapping, mutation helper, compatibility rule, audit definition, activity recording, localization and other callers (including silent/config execution).
3. Identify the existing implementation that owns the Windows mutation. Reuse it from UI, automation, audit repair/reinforce, reset and recovery paths. Do not create a second implementation of the same registry/service/task/file operation.
4. Keep changes focused. Preserve existing behavior, persisted settings, control identity, command-line behavior, translations and visual design unless the request explicitly changes them. Avoid unrelated cleanup, broad renames, speculative abstractions and framework migrations.
5. Before changing a method signature, event, enum, control name, serialized property, operation ID, activity outcome, resource name or file format, search all readers/writers and downstream callers.
6. Inspect the final diff and ensure only intended files changed. If a necessary source asset is missing from the supplied project, stop and report it rather than reconstructing it from a binary or stale build directory.

## 4. Framework, C# and project-file conventions

- Target the project's current **.NET Framework 4.8** runtime and the language/compiler version supported by the actual MSBuild toolchain. The project does not declare a modern SDK or `LangVersion`; do not introduce APIs or syntax that require newer .NET runtimes or newer compiler defaults without first changing and validating the build configuration in a dedicated task.
- Do not add SDK-style project conventions, `Directory.Packages.props`, `PackageReference`, nullable-reference-type project settings, `dotnet publish`, single-file settings, trimming, or runtime-identifier matrices as though they already exist. These would be migration work, not routine feature changes.
- The project uses explicit source/resource items. When adding a `.cs` file, designer file, `.resx`, content file or embedded resource, update `Optimizer/Optimizer.csproj` with the correct item and metadata. When removing a source file, remove its project entry and check designer/resource references. Do not rely on SDK default globs.
- Add/update NuGet dependencies through the current `packages.config` and project reference/HintPath pattern. Restore the solution with NuGet. Do not add dependencies for functionality already provided by .NET Framework 4.8 or an existing project helper.
- Keep the established namespace and formatting conventions in the surrounding files. Prefer small, readable methods and explicit resource cleanup. Avoid introducing a new framework or architectural layer for a single call site.
- Designer-generated files (`*.Designer.cs`, `*.resx`) and their `.csproj` relationships must remain synchronized. Do not hand-edit generated output when the corresponding designer or source resource is the proper source of truth.

## 5. Application lifecycle and command-line behavior

- `Program.Main` owns startup sequencing. The current flow includes exception hooks, embedded Newtonsoft loading, DPI initialization, WinForms initialization, single-instance mutex handling, administrator relaunch, compatibility checks, `CoreHelper.Deploy`, command-line switch handling and main-form startup.
- Preserve the existing elevation behavior and single-instance semantics. Do not bypass the administrator check for a feature that changes machine-wide settings.
- Preserve supported switches and their current semantics, including `/unsafe`, `/repair`, the HPET and service-host switches, restart switches, version display, and config/silent execution. Search `Program.cs`, `CONFS.md`, `AUTOMATION.md` and `SilentOps.cs` before changing argument parsing.
- Keep normal interactive startup separate from silent/config execution where the current code does so. Do not show modal UI from a silent path unless that path already defines such behavior.
- `CoreHelper.Deploy` creates the application-owned data directories and removes only an explicit allowlist of known obsolete files. Do not broaden this into recursive deletion or delete user-created files/directories.

## 6. Windows version and tweak compatibility

- Use `SystemProfileDetector` and `SystemCompatibility` as the source for normalized Windows identity and overall application compatibility. Use `TweakCompatibility` for per-setting applicability. Do not duplicate OS-version checks in individual UI event handlers when a shared rule belongs in these classes.
- `TweakCompatibility` is currently an **explicit allowlist**: `GetSettingNames()` enumerates the names that are scanned. A control is not automatically covered merely because it is a `ToggleCard` or has a compatibility-related description. Add every OS-, build-, edition-, hardware- or service-dependent tweak to the correct group and implement its evaluation rule. For a tweak that needs no special rule, make that decision explicit during review rather than assuming it was scanned.
- Known gap in the supplied source: the OneDrive uninstall control `uODSw` is mapped to `Options.UninstallOneDrive`, but it is not present in the current `TweakCompatibility.GetSettingNames()` groups. Check and address this when working on tweak compatibility; do not assume a previously delivered compatibility patch is already in the current project.
- Compatibility evaluation and UI enforcement are separate concerns. `RefreshTweakCompatibility` supplies the result to `ToggleCard.SetCompatibility`; review the `requireSupported` behavior and localized explanation when changing enforcement. Do not claim that every scanned result disables its toggle. Make any stricter gating explicit and test the user experience.
- Keep `Supported`, `NotApplicable`, `Unknown` and `Warning` semantically distinct. Missing WMI data, access denied, query failure, an absent optional service and a genuinely unsupported OS are different cases. Never convert an inspection failure into `Supported` or `NotApplicable` without evidence.
- Check Windows build, edition, architecture, Server mode, optional component/service presence and hardware requirements where relevant. Do not infer driver capability from the mere presence of a GPU.
- When support behavior changes, update the detector/rules, visible compatibility explanation, README, templates and automation documentation as applicable. Never make a broader support claim than the implementation supports.

## 7. Toggle identity and persisted settings

- Every setting `ToggleCard` must have a stable, meaningful `Name`. The activity/audit mapping and `TweakCompatibility` rules use control names as machine identifiers. The containing tab's `Name` may also contribute to the derived tweak identity.
- Do not derive persisted identity from translated labels, descriptions, tab captions or status text. Translated text is presentation only.
- Do not casually rename a toggle or tab. If a rename is necessary, preserve historical activity/audit lookup through an explicit compatibility mapping; do not silently orphan existing IDs.
- `Models/Options.cs` defines persisted settings. `OptionsHelper.CurrentOptions`, `RegisterToggleOptionMappings` in `MainForm.Activity.cs`, and the relevant UI initialization/event handlers keep toggle state and settings synchronized. When adding a persisted toggle, update all of these paths and verify both load and save behavior.
- Distinguish a saved preference from the actual Windows resource state. Loading a saved option must not execute a Windows mutation. Refreshing a state-derived toggle must inspect the resource without invoking the change handler.
- Preserve existing ON, OFF, reset and restart-required semantics. Do not save an ON state or show success before the underlying operation succeeds. Where practical, read the resource back and reflect the actual result.
- Add new `Options` properties with backward-compatible defaults so older `Optimizer.json` files continue to load. Preserve existing property names and enum numeric values unless a deliberate migration is included.

## 8. Windows operations and process execution

- Treat registry, services, scheduled tasks, firewall/security settings, startup entries, files, network configuration, Appx packages and reboot operations as real machine changes. Review the impact and preserve the user's existing state wherever possible.
- Reuse the existing helpers (`OptimizeHelper`, `BuiltInRegistryTweaks`, `Utilities`, `StartupHelper`, `UWPHelper`, `PingerHelper`, `CleanHelper` and related feature helpers) rather than issuing parallel mutations from UI code.
- Dispose `RegistryKey`, `ServiceController`, `Process`, streams, WMI/COM objects and other disposable Windows resources deterministically. Account for 32-bit/64-bit registry views and permissions when relevant.
- For a change that should be visible in Activity History, route registry writes/deletes through `ActivityRegistry` while an activity scope is active. Capture the effective registry view and actual before/after state. Service changes must use the existing service activity-recording path. Avoid bypassing wrappers for new tracked mutations.
- Use the existing process helpers and .NET Framework-compatible `ProcessStartInfo` patterns. This project targets .NET Framework 4.8; do not use newer `ProcessStartInfo.ArgumentList` APIs. Validate/quote arguments for the target executable, avoid concatenating untrusted values into `cmd.exe` or PowerShell source, use bounded waits for operations that can hang, and inspect exit/output where the caller needs to know success.
- Do not swallow mutation failures and then report success. If a multi-step operation partially succeeds, expose/log the failure and preserve a partial result. Do not leave a toggle or persisted option claiming a state that was not applied.
- Destructive operations must have a clear scope and follow the existing preview/confirmation behavior. Preserve reset paths and explain when an operation is irreversible or requires a restart.

## 9. Activity History and restoration

- `ActivityLogService` owns the append-only activity journal under `%ProgramData%\Optimizer\Activity`, with monthly `activity-yyyy-MM.jsonl` files. The audit snapshot is separate: `%ProgramData%\Optimizer\Activity\tweak-audit.json`. Do not merge these stores or use diagnostic logs as a replacement for activity records.
- Use `BeginToggle` for a single toggle and `BeginGroup` for grouped or multi-resource operations. Complete every scope on success, failure and partial completion. Use a stable operation ID, meaningful display name/category/source and the correct previous/requested toggle states.
- `ActivityLogService` maintains an async activity context. When launching asynchronous work associated with a scope, use `RunBackgroundOperation` so pending operations remain attached to the activity until they finish. Keep WinForms control access on the UI thread and marshal results back through the established UI patterns.
- Activity recording is active only while a scope is present. A helper call outside a scope does not automatically create a journal entry. Check all execution paths, including silent/config automation, Cleaner, DNS, startup tools and other programmatic callers, when making an operation auditable.
- Route tracked registry changes through `ActivityRegistry`; use the established service recording path for service state changes. Record the observed resulting state, not just the requested state.
- Mark irreversible or incompletely observable work with `MarkNonRestorable` and a specific reason. Mark restart requirements, failures and partial outcomes. Do not call an operation restorable merely because one registry value can be reversed if other effects cannot.
- Do not put credentials, tokens, personal file contents or sensitive registry data into the journal. Respect the sensitive-value filtering already implemented by `ActivityRegistry`.
- `ActivityRestoreService` must retain its conflict-aware behavior: do not overwrite a resource that changed independently after the original operation. Restores are new activities linked to the original record; do not rewrite old journal entries to make restoration appear as if it never happened.
- Treat activity record IDs, tweak IDs, source/category/outcome values, resource identifiers and JSON property names as persisted contracts. Preserve backward compatibility with existing journals and missing fields.

## 10. Tweak Audit

- `TweakAuditEngine.Inspect` and its inspectors are a **read-only observation layer**. A scan must never apply, reset, repair or otherwise mutate Windows state.
- Expected-state definitions are created through `TweakAuditDefinitions`. When changing a toggle's ON behavior, update the relevant definition to match the actual implementation: registry hive/path/value/view/kind/data, service/task state and OS-dependent conditions as appropriate.
- Only claim a complete baseline when every persistent effect that matters can be verified. For irreversible, transient, ACL, removal or unobservable effects, use limited coverage and a clear localized coverage note.
- Distinguish a verified mismatch from failed inspection, unsupported resource, missing optional component, unknown state and missing definition. A failed read is not proof that a tweak was not applied.
- Repair/reinforce and reset actions must call the existing toggle operation path and its activity lifecycle. Do not duplicate Windows mutations inside the audit UI.
- When expected-state meaning changes, review definition revision/identity handling and existing snapshot compatibility. Keep `tweak-audit.json` readable by the current loader and older snapshots where supported.
- Add/update localized status, component, failure and coverage text when changing audit presentation. Keep machine resource names and raw state identifiers stable; translate only the displayed text.

## 11. WinForms UI, layout and theme

- Keep the application WinForms-based and follow the established custom visual language. Reuse `ToggleCard`, `FluentButton`, `FluentMessageBox`, `SidebarNav`, `Moon*` controls, `TipBubble`, `LayoutPanels` and other existing controls before introducing a stock control or a new dependency.
- Use `ThemeManager`, `Palette`, `Typography` and the `IThemeable`/`IThemeContainer` contracts for theme-aware controls. Do not hard-code dark-only colors into new controls; support the existing dark/light modes and accent color.
- New visible controls should look intentional and consistent with adjacent UI: padding, alignment, glyph/text spacing, focus/hover/pressed/disabled states, borders, rounded corners and accessible names/descriptions must be considered. Do not accept clipped labels, vertically misaligned text or controls that only work at one window size.
- Keep feature-specific layout/state/event handling in the matching `MainForm.*.cs` partial. Avoid adding more unrelated behavior to `MainForm.cs`.
- WinForms controls may only be accessed or modified on the UI thread. Run WMI, disk, process, network and other potentially slow inspection off the UI thread using existing patterns, then marshal results safely. Account for form/control disposal and repeated refreshes.
- Dispose timers, event subscriptions, process handles and temporary controls when their owner closes. Avoid blocking the UI with synchronous waits, long-running filesystem walks or repeated expensive queries.
- Preserve keyboard accessibility, tab order, focus indication, high-DPI scaling and resizing behavior. Test empty, long and rapidly changing content as well as ordinary cases.
- Reuse the existing `TipBubble` invocation pattern for contextual tips. Do not add broad hover-tooltip behavior or a second notification system without a specific requirement.

## 12. Localization and resources

- `Models/Enums.cs`, `LanguageCatalog.cs` and `Properties/Resources.resx` define the currently integrated language identities/catalog. The current `LanguageCatalog` contains 31 language entries; do not rely on the README's older language count as the authoritative source.
- Translation JSON files are expected under `Optimizer/Resources/i18n/` and are exposed through string resources in `Optimizer/Properties/Resources.resx`. Flag images and the logo are expected under `Optimizer/Resources/Flags/` and `Optimizer/Resources/Assets/`. The project file also lists these source assets.
- New or changed user-facing text must use translation keys and be reflected in every maintained locale. Preserve placeholders, markup-sensitive text and key names consistently. Validate JSON syntax and key/placeholder parity; do not place localized text in control names, persisted settings or diagnostic resource identifiers.
- Update `LanguageCatalog`/`LanguageCode`, `Resources.resx`, project items and any corresponding flag or display metadata together when adding/removing a language. Keep English as the predictable fallback.
- When editing resources, verify every `ResXFileRef` path and its expected type/encoding. Do not mistake files under `bin`, `obj`, `packages` or `src/Optimizer.Wpf` for maintained translation or image sources.

## 13. Settings, files and diagnostics

- `CoreHelper.CoreFolder` is `%ProgramData%\Optimizer\`. `OptionsHelper.SettingsFile` is `%ProgramData%\Optimizer\Optimizer.json`. Other established directories include extracted icons, favicons, startup backups and the Activity subdirectory. Do not create parallel settings/log/backup locations without an explicit need.
- `OptionsHelper.SaveSettings` uses an atomic temporary-file/replace pattern. Preserve that behavior when changing settings persistence. Validate malformed/missing settings safely and retain compatibility with existing users' files.
- The DPI preference code currently reads/writes the application's `.exe.config` through `OptionsHelper`; do not assume it is stored in `Optimizer.json`. Any change to this behavior must preserve unrelated XML settings and the current WinForms startup requirements.
- `Logger` writes diagnostic logs under the application data directory and has a `LogError(functionName, errorMessage, errorStackTrace)` contract. Include useful operation context and stack trace when reporting exceptions. Do not log secrets or unnecessary user identifiers.
- Catch exceptions at boundaries where the application can recover, report a localized error, mark an activity or clean up. Do not silently discard exceptions from system mutations. Logging failure must not mask or falsely convert the original operation result.

## 14. Build and verification

Run the current Windows build commands from the repository root in a Windows environment with the .NET Framework 4.8 targeting/developer pack, Visual Studio MSBuild and NuGet available:

```powershell
nuget restore .\Optimizer.sln -NonInteractive
if ($LASTEXITCODE -ne 0) { throw 'NuGet restore failed.' }

msbuild .\Optimizer.sln /t:Rebuild /m /p:Configuration=Release '/p:Platform=Any CPU' /verbosity:minimal
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
```

- Expected release output: `bin\Release\Optimizer.exe`.
- The current solution contains no dedicated automated test project. Do not claim unit/integration tests were run unless a test project or test harness is actually present and executed.
- For tweak changes, verify the ON/OFF/reset paths, saved option mapping, actual resulting Windows state, compatibility result, Activity History entry and restore/conflict behavior where applicable. Also inspect silent/config callers.
- For UI changes, verify the control at different sizes/DPI settings, dark and light themes, focus/keyboard navigation, long translations, glyph/text alignment, empty data and repeated refresh/disposal.
- For resource changes, validate JSON syntax, locale key/placeholder parity, every `ResXFileRef`, project inclusion and runtime resource lookup.
- For OS-dependent changes, test each affected Windows generation/build/edition and Server `/unsafe` flow that can be tested safely. State explicitly which environments were and were not tested.
- Distinguish static inspection, JSON/resource checks, compilation, startup checks and actual Windows operation tests. Never call a static check a successful build or claim runtime behavior without evidence.

## 15. Delivery

- Keep the patch limited to the requested behavior. Do not include generated `bin`, `obj`, `packages`, WPF output, temporary files or unrelated modifications.
- For project code changes delivered as an archive, include **only the changed files** and preserve their project-relative paths so they can be overlaid onto the user's current checkout. Do not package the whole repository unless explicitly requested.
- Verify ZIP integrity and exact file membership. Report the changed paths and exactly which validation steps were completed or blocked.

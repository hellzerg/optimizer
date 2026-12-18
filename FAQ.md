# Frequently Asked Questions (FAQ)

Welcome to the Optimizer FAQ. This page explains common questions, known side effects, and recovery steps for Windows tweaks. Read each setting's description before applying it, and make sure important files are backed up.

Optimizer changes Windows configuration; it does not replace a Windows backup or recovery plan. Create a Windows restore point or another suitable backup before applying changes that affect services, the registry, security, or system components.

## General questions

### Do I need to restart my computer for changes to take effect?

Not every change requires a restart. Some settings take effect immediately, while service, driver, registry, and Windows component changes may require a restart or a sign-out. Follow the restart notice shown by Optimizer. When a setting says that a restart is required, restart Windows before judging whether the change worked.

### Do I need to keep Optimizer running in the background?

No. Optimizer does not need to remain open after you have applied your selections. Some changes may take effect immediately; others take effect after the restart or sign-out indicated by the application.

### How do I read a setting's description with the keyboard or a screen reader?

Move keyboard focus to the setting and press the Applications key or **Shift + F10**. You can also right-click the setting with a mouse. The description opens in a read-only text field that can be navigated with the keyboard. The setting also exposes its name, role, checked state, and description through Windows accessibility APIs.

### How do I change the application language?

Open **Options → Language**, choose a language using its flag and native-language name, and select **Apply**. You can search by the language's native name, English name, or language code. The first-run language selector uses the same language list. Cancel without applying to keep the current language.

## Profiles and configuration

### Does importing a profile also turn off settings that are disabled in that profile?

You control this in the import preview with **Also apply settings disabled in the profile**:

- When it is **off**, Optimizer applies settings that are enabled in the profile. Settings marked off are left as they are on this PC.
- When it is **on**, Optimizer also applies the profile's disabled settings, turning those tweaks off on this PC.

Settings that are not included in the profile are not changed by either mode. Review the preview before selecting **Apply profile**.

### Does the profile preview show every live Windows setting?

No. The preview compares the profile with this PC's saved Optimizer selections. It does not inspect every live Windows service, registry value, or policy. Some settings may have been changed outside Optimizer, and some changes may not be reflected until Windows restarts.

### Does the profile import backup work like a Windows System Restore point?

No. Before applying a profile, Optimizer backs up its saved configuration selections. This is not a Windows restore point and does not create a complete image of the operating system. If an import fails, some Windows changes may already have been applied; the error message provides the location of the saved Optimizer configuration backup. For system-level recovery, maintain a separate Windows restore point or full backup.

### Is it safe to import a profile from someone else?

Only import profiles from sources you trust. A profile can change Windows services, registry settings, and system components. Read the preview carefully, check which settings will be enabled or disabled, and keep a separate backup before applying it.

## Privacy, apps, and devices

### My Desktop files or documents suddenly disappeared. Is this related to OneDrive?

It may be related to OneDrive folder backup or synchronization. When OneDrive backs up Desktop or Documents, those folders may be redirected into the OneDrive folder, and some files may be available online only. Changes to the OneDrive account, sync state, or folder-backup configuration can make files appear to disappear from their previous location.

Before uninstalling or unlinking OneDrive, check the OneDrive folder on the PC and the OneDrive website, verify that synchronization has completed, and make a separate local copy of important files. Also check the OneDrive and Windows Recycle Bins. Do not remove OneDrive or change its folder-backup settings as a troubleshooting step until you have confirmed that your files are safely stored locally or backed up elsewhere. The issue is not simply that OneDrive is installed; its sync and known-folder backup state matters.

### Windows Hello, fingerprint sign-in, or other biometric features stopped working. What should I do?

Turn off or reset **Enhance Privacy** in Optimizer, then restart Windows. This option changes multiple privacy-related settings, some of which can affect biometrics. If the problem continues, check Windows Sign-in options and the device manufacturer's biometric driver and support software.

### Phone Link stopped working. How can I restore it?

Turn off or reset **Enhance Privacy**, then restart Windows. Also verify that Phone Link is signed in to the expected Microsoft account and that the required Bluetooth, Wi-Fi, and app permissions are available on both devices.

### My games stopped working or have compatibility problems. What should I check?

First turn off or reset **Enhance Privacy**, **Disable Xbox Live**, and **Disable Game Bar**, then restart Windows. These options can affect services or components used by games and Xbox features. If the issue continues, include the game name, Windows version, and any relevant error message when opening a support issue.

### I cannot sign in to Xbox Live. What should I do?

Turn off or reset **Disable Xbox Live** and **Disable Game Bar**, then restart Windows and try again. If sign-in still fails, verify that the Xbox app is up to date and that you can sign in to your Microsoft account outside Optimizer.

### My digital pen or stylus stopped working. Is Windows Ink involved?

It may be. Turn off or reset **Disable Windows Ink**, then restart Windows. Some pen features and applications rely on the Windows Ink platform. If the pen still does not work, check the device manufacturer's pen driver and firmware.

### Clipboard history stopped working. How can I restore it?

Turn off or reset **Disable Cloud Clipboard**. Then open Windows Settings and make sure Clipboard history is enabled. Press **Win + V** to check whether clipboard history is available. Cloud synchronization between devices also depends on the relevant Windows account and sync settings.

### Should I disable Print or Fax services?

Do not disable the Print Spooler if you use a printer. Disabling it prevents Windows printing and can affect printer-related workflows. Keep the Fax service enabled if you use Windows fax features or software that depends on it. Printer, scanner, and multifunction-device software may also require manufacturer-specific services.

### Should I disable Sensor services?

Usually not on a tablet, convertible, touchscreen device, or PC with sensors. Sensor-related services can support automatic screen brightness, orientation, proximity, and other hardware-dependent features. Leave them enabled when your device or applications use those capabilities.

### Should I disable System Restore?

That is generally not recommended unless you have another reliable recovery plan. Turning off System Protection for a drive deletes its existing restore points. Keep System Restore enabled when you rely on it, and maintain separate backups of important files because restore points are not a substitute for file backups.

## Windows taskbar and system behavior

### How can I hide the Task View (Desktops) button next to Start?

You can turn it off in Windows taskbar settings: right-click the taskbar, open **Taskbar settings**, and switch off **Task view**. In Optimizer, the **Restore Classic File Explorer** tweak also hides the Task View button as part of its broader File Explorer changes; it is not an independent Task View-only switch in this version. Resetting that tweak removes its Task View registry override.

### Why is the Widgets tweak no longer available on recent Windows 11 versions?

Recent Windows 11 builds protect the older Widgets taskbar and policy settings, so Optimizer no longer exposes the legacy tweak as though it could reliably change them. To control Widgets, use **Settings → Personalization → Taskbar → Widgets**. Older profile entries for the removed tweak are skipped by the current profile importer.

### What does Service Host process splitting do?

Service Host splitting allows eligible Windows services to run in separate **svchost.exe** processes instead of sharing a process. This can improve isolation and make service-specific diagnostics easier, but it increases memory use because more processes are running.

On supported Windows 10 client builds (version 1703 / build 15063 or later) and Windows 11, Optimizer detects the PC's physical RAM and displays it beside the setting in **Registry**. Windows uses the standard splitting behavior when physical RAM is greater than 3.5 GiB. On systems with 3.5 GiB RAM or less, Windows groups services automatically and Optimizer does not offer an enable action. Changing the setting requires a Windows restart. This option controls how eligible services are hosted; it does not disable the services themselves.

---

If these steps do not resolve the problem, open a support issue and include your Windows version/build, the Optimizer version, the setting you changed, and the exact symptoms or error message. Avoid including passwords, product keys, or other sensitive information.

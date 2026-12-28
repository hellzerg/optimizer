using Microsoft.Win32;
using System;

namespace Optimizer
{
    internal static class BuiltInRegistryTweaks
    {
        private static readonly RegistryValueDefinition[] OpenWithCommandValues =
        {
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Directory\shell\OpenWithCMD", "", "Open Command Prompt here", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Directory\shell\OpenWithCMD", "Icon", "cmd.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Directory\shell\OpenWithCMD", "NoWorkingDirectory", "", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Directory\shell\OpenWithCMD\command", "", "cmd.exe /s /k pushd \"%V\"", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Directory\Background\shell\OpenWithCMD", "", "Open Command Prompt here", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Directory\Background\shell\OpenWithCMD", "Icon", "cmd.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Directory\Background\shell\OpenWithCMD", "NoWorkingDirectory", "", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Directory\Background\shell\OpenWithCMD\command", "", "cmd.exe /s /k pushd \"%V\"", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Drive\shell\OpenWithCMD", "", "Open Command Prompt here", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Drive\shell\OpenWithCMD", "Icon", "cmd.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Drive\shell\OpenWithCMD", "NoWorkingDirectory", "", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Drive\shell\OpenWithCMD\command", "", "cmd.exe /s /k pushd \"%V\"", RegistryValueKind.String),
        };

        private static readonly RegistryValueDefinition[] TakeOwnershipValues =
        {
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\*\shell\runas", "", "Take Ownership", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\*\shell\runas", "NoWorkingDirectory", "", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\*\shell\runas\command", "", "cmd.exe /c takeown /f \"%1\" && icacls \"%1\" /grant administrators:F", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\*\shell\runas\command", "IsolatedCommand", "cmd.exe /c takeown /f \"%1\" && icacls \"%1\" /grant administrators:F", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Directory\shell\runas", "", "Take Ownership", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Directory\shell\runas", "NoWorkingDirectory", "", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Directory\shell\runas\command", "", "cmd.exe /c takeown /f \"%1\" /r /d y && icacls \"%1\" /grant administrators:F /t", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Directory\shell\runas\command", "IsolatedCommand", "cmd.exe /c takeown /f \"%1\" /r /d y && icacls \"%1\" /grant administrators:F /t", RegistryValueKind.String),
        };

        private static readonly RegistryValueDefinition[] PowerMenuValues =
        {
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\Power Menu", "MUIVerb", "Power Menu", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\Power Menu", "SubCommands", "lock;logoff;switch;sleep;hibernate;restart;safemode;shutdown;hybridshutdown", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\Power Menu", "Icon", "shell32.dll,215", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\Power Menu", "Position", "bottom", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\lock", "", "Lock", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\lock\command", "", "Rundll32 User32.dll,LockWorkStation", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\logoff", "", "Log Off", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\logoff\command", "", "Shutdown -l", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\switch", "", "Switch User", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\switch\command", "", "tsdiscon.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\sleep", "", "Sleep", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\sleep\command", "", "rundll32.exe powrprof.dll,SetSuspendState Sleep", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\hibernate", "", "Hibernate", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\hibernate\command", "", "Shutdown -h", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\restart", "", "Restart", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\restart\command", "", "Shutdown -r -f -t 00", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\safemode", "", "Restart with Boot Options Menu", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\safemode\command", "", "Shutdown -r -o -f -t 00", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\shutdown", "", "Shut Down", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\shutdown\command", "", "Shutdown -s -f -t 00", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\hybridshutdown", "", "Shut Down (Hybrid)", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\hybridshutdown\command", "", "Shutdown -s -f -t 00 -hybrid", RegistryValueKind.String),
        };

        private static readonly RegistryValueDefinition[] DesktopShortcutsValues =
        {
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\DesktopShortcuts", "MUIVerb", "Desktop Shortcuts", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\DesktopShortcuts", "SubCommands", "theme;wallpaper;scrnsavr;desktopicons;sound;cursor;DPI;color", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\DesktopShortcuts", "icon", "desk.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\DesktopShortcuts", "Position", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\theme", "", "Change Theme", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\theme", "icon", "imageres.dll,145", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\theme\command", "", "control desk.cpl,,@themes", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\wallpaper", "", "Change Wallpaper", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\wallpaper", "icon", "desk.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\wallpaper\command", "", "control desk.cpl,,@desktop", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\scrnsavr", "", "Change Screen Saver", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\scrnsavr", "icon", "desk.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\scrnsavr\command", "", "control desk.cpl,,1", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\desktopicons", "", "Change Desktop Icons Settings", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\desktopicons", "icon", "desk.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\desktopicons\command", "", "control desk.cpl,,0", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\sound", "", "Change Sound Scheme", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\sound", "icon", "mmsys.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\sound\command", "", "control mmsys.cpl,,2", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\cursor", "", "Change Mouse Pointers", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\cursor", "icon", "main.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\cursor\command", "", "control main.cpl,,1", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\DPI", "", "Change DPI Scaling", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\DPI", "icon", "desk.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\DPI\command", "", "dpiscaling", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\color", "", "Change Window Color and Appearance", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\color", "icon", "desk.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\color\command", "", "explorer shell:::{26EE0668-A00A-44D7-9371-BEB064C98683}\\1\\::{ED834ED6-4B5A-4bfe-8F11-A626DCB6A921}\\pageColorization", RegistryValueKind.String),
        };

        private static readonly RegistryValueDefinition[] SystemToolsValues =
        {
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\SystemTools", "MUIVerb", "System Tools", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\SystemTools", "SubCommands", "control;cleanmgr;devmgr;event;regedit;secctr;msconfig;taskmgr;taskschd;wu", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\SystemTools", "icon", "imageres.dll,104", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\SystemTools", "Position", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\control", "", "Control Panel", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\control", "icon", "control.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\control\command", "", "control.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\cleanmgr", "", "Disk Cleanup", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\cleanmgr", "icon", "cleanmgr.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\cleanmgr\command", "", "cleanmgr.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\devmgr", "", "Device Manager", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\devmgr", "Icon", "devmgr.dll", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\devmgr\command", "", "%SystemRoot%\\system32\\mmc.exe /s %SystemRoot%\\system32\\devmgmt.msc", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\event", "", "Event Viewer", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\event", "icon", "eventvwr.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\event\command", "", "%SystemRoot%\\system32\\mmc.exe /s %SystemRoot%\\system32\\eventvwr.msc", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\regedit", "", "Registry Editor", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\regedit", "icon", "regedit.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\regedit\command", "", "regedit.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\secctr", "", "Security Center", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\secctr", "icon", "wscui.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\secctr\command", "", "control wscui.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\msconfig", "", "System Configuration", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\msconfig", "icon", "msconfig.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\msconfig\command", "", "msconfig.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\taskmgr", "", "Task Manager", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\taskmgr", "icon", "taskmgr.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\taskmgr\command", "", "taskmgr.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\taskschd", "", "Task Scheduler", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\taskschd", "icon", "miguiresource.dll,1", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\taskschd\command", "", "Control schedtasks", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\wu", "", "Windows Update", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\wu", "icon", "wucltux.dll", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\wu\command", "", "wuapp.exe", RegistryValueKind.String),
        };

        private static readonly RegistryValueDefinition[] WindowsAppsValues =
        {
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\WindowsApps", "MUIVerb", "Windows Apps", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\WindowsApps", "SubCommands", "calc;chmap;cmd;dfrg;ie;notepad;paint;psr;snip;srd;srt;tsch;wmp;wordpad", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\WindowsApps", "icon", "imageres.dll,152", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\WindowsApps", "Position", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\calc", "", "Calculator", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\calc", "icon", "calc.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\calc\command", "", "calc.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\chmap", "", "Character Map", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\chmap", "icon", "charmap.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\chmap\command", "", "charmap.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\cmd", "", "Command Prompt", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\cmd", "icon", "cmd.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\cmd\command", "", "cmd.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\dfrg", "", "Disk Defragmenter", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\dfrg", "icon", "dfrgui.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\dfrg\command", "", "dfrgui.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\ie", "", "Internet Explorer", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\ie", "icon", "shell32.dll,220", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\ie\command", "", "iexplore.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\notepad", "", "Notepad", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\notepad", "icon", "notepad.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\notepad\command", "", "notepad.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\paint", "", "Paint", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\paint", "icon", "mspaint.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\paint\command", "", "mspaint.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\psr", "", "Problem Steps Recorder", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\psr", "icon", "psr.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\psr\command", "", "psr.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\snip", "", "Snipping Tool", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\snip", "icon", "SnippingTool.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\snip\command", "", "SnippingTool.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\srd", "", "Sound Recorder", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\srd", "icon", "SoundRecorder.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\srd\command", "", "SoundRecorder.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\srt", "", "System Restore", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\srt", "icon", "rstrui.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\srt\command", "", "rstrui.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\tsch", "", "Task Scheduler", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\tsch", "icon", "miguiresource.dll,1", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\tsch\command", "", "Control schedtasks", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\wmp", "", "Windows Media Player", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\wmp", "icon", "shell32.dll,137", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\wmp\command", "", "wmplayer.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\wordpad", "", "Wordpad", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\wordpad", "icon", "write.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\wordpad\command", "", "wordpad.exe", RegistryValueKind.String),
        };

        private static readonly RegistryValueDefinition[] SystemShortcutsValues =
        {
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\SystemShortcuts", "MUIVerb", "System Shortcuts", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\SystemShortcuts", "SubCommands", "admintools;datetime;regional;folderoptions;gmode;internetoptions;network;power;appwiz;rbin;run;search;services;sysdm;user;user2;flip3d", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\SystemShortcuts", "icon", "sysdm.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\DesktopBackground\Shell\SystemShortcuts", "Position", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\admintools", "", "Administrative Tools", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\admintools", "icon", "imageres.dll,109", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\admintools\command", "", "control admintools", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\datetime", "", "Change Date and Time", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\datetime", "icon", "timedate.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\datetime\command", "", "control timedate.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\regional", "", "Change Regional Settings", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\regional", "icon", "intl.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\regional\command", "", "control intl.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\folderoptions", "", "Folder Options", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\folderoptions", "icon", "explorer.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\folderoptions\command", "", "control folders", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\gmode", "", "God Mode", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\gmode", "icon", "control.exe", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\gmode\command", "", "explorer shell:::{ED7BA470-8E54-465E-825C-99712043E01C}", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\internetoptions", "", "Internet Options", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\internetoptions", "icon", "inetcpl.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\internetoptions\command", "", "control inetcpl.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\network", "", "Network Connections", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\network", "icon", "ncpa.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\network\command", "", "control ncpa.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\power", "", "Power Options", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\power", "icon", "powercfg.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\power\command", "", "control powercfg.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\appwiz", "", "Programs and Features", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\appwiz", "icon", "appwiz.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\appwiz\command", "", "control appwiz.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\rbin", "", "Recycle Bin", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\rbin", "icon", "imageres.dll,50", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\rbin\command", "", "explorer shell:::{645FF040-5081-101B-9F08-00AA002F954E}", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\run", "", "Run", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\run", "icon", "shell32.dll,24", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\run\command", "", "explorer shell:::{2559A1F3-21D7-11D4-BDAF-00C04F60B9F0}", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\search", "", "Search", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\search", "icon", "shell32.dll,22", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\Search\command", "", "explorer shell:::{2559A1F0-21D7-11D4-BDAF-00C04F60B9F0}", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\services", "", "Services", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\services", "icon", "filemgmt.dll", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\services\command", "", "%SystemRoot%\\system32\\mmc.exe /s %SystemRoot%\\system32\\services.msc", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\sysdm", "", "System Properties", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\sysdm", "icon", "sysdm.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\sysdm\command", "", "control sysdm.cpl", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\user", "", "User Accounts", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\user", "icon", "imageres.dll,74", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\user\command", "", "Control userpasswords", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\user2", "", "User Accounts Classic", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\user2", "icon", "shell32.dll,111", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\user2\command", "", "Control userpasswords2", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\flip3d", "", "Window Switcher", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\flip3d", "icon", "imageres.dll,0", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\flip3d\command", "", "explorer shell:::{3080F90E-D7AD-11D9-BD98-0000947B0257}", RegistryValueKind.String),
        };

        private static readonly RegistryValueDefinition[] ClassicPhotoViewerValues =
        {
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Applications\photoviewer.dll\shell\open", "MuiVerb", "@photoviewer.dll,-3043", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Applications\photoviewer.dll\shell\open\command", "", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Applications\photoviewer.dll\shell\open\DropTarget", "Clsid", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Bitmap", "ImageOptionFlags", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Bitmap", "FriendlyTypeName", "@%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll,-3056", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Bitmap\DefaultIcon", "", "%SystemRoot%\\System32\\imageres.dll,-70", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Bitmap\shell\open\command", "", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Bitmap\shell\open\DropTarget", "Clsid", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Applications\photoviewer.dll\shell\print", "NeverDefault", "", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Applications\photoviewer.dll\shell\print\command", "", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\Applications\photoviewer.dll\shell\print\DropTarget", "Clsid", "{60fd46de-f830-4894-a628-6fa81bc0190d}", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.JFIF", "EditFlags", 65536, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.JFIF", "ImageOptionFlags", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.JFIF", "FriendlyTypeName", "@%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll,-3055", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.JFIF\DefaultIcon", "", "%SystemRoot%\\System32\\imageres.dll,-72", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.JFIF\shell\open", "MuiVerb", "@%ProgramFiles%\\Windows Photo Viewer\\photoviewer.dll,-3043", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.JFIF\shell\open\command", "", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.JFIF\shell\open\DropTarget", "Clsid", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Jpeg", "EditFlags", 65536, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Jpeg", "ImageOptionFlags", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Jpeg", "FriendlyTypeName", "@%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll,-3055", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Jpeg\DefaultIcon", "", "%SystemRoot%\\System32\\imageres.dll,-72", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Jpeg\shell\open", "MuiVerb", "@%ProgramFiles%\\Windows Photo Viewer\\photoviewer.dll,-3043", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Jpeg\shell\open\command", "", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Jpeg\shell\open\DropTarget", "Clsid", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Gif", "ImageOptionFlags", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Gif", "FriendlyTypeName", "@%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll,-3057", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Gif\DefaultIcon", "", "%SystemRoot%\\System32\\imageres.dll,-83", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Gif\shell\open\command", "", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Gif\shell\open\DropTarget", "Clsid", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Png", "ImageOptionFlags", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Png", "FriendlyTypeName", "@%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll,-3057", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Png\DefaultIcon", "", "%SystemRoot%\\System32\\imageres.dll,-71", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Png\shell\open\command", "", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Png\shell\open\DropTarget", "Clsid", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Wdp", "EditFlags", 65536, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Wdp", "ImageOptionFlags", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Wdp\DefaultIcon", "", "%SystemRoot%\\System32\\wmphoto.dll,-400", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Wdp\shell\open", "MuiVerb", "@%ProgramFiles%\\Windows Photo Viewer\\photoviewer.dll,-3043", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Wdp\shell\open\command", "", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\PhotoViewer.FileAssoc.Wdp\shell\open\DropTarget", "Clsid", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\SystemFileAssociations\image\shell\Image Preview\command", "", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", RegistryValueKind.ExpandString),
            new RegistryValueDefinition(@"HKEY_CLASSES_ROOT\SystemFileAssociations\image\shell\Image Preview\DropTarget", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", "", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities", "ApplicationDescription", "@%ProgramFiles%\\Windows Photo Viewer\\photoviewer.dll,-3069", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities", "ApplicationName", "@%ProgramFiles%\\Windows Photo Viewer\\photoviewer.dll,-3009", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations", ".cr2", "PhotoViewer.FileAssoc.Tiff", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations", ".jpg", "PhotoViewer.FileAssoc.Jpeg", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations", ".wdp", "PhotoViewer.FileAssoc.Wdp", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations", ".jfif", "PhotoViewer.FileAssoc.JFIF", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations", ".dib", "PhotoViewer.FileAssoc.Bitmap", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations", ".png", "PhotoViewer.FileAssoc.Png", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations", ".jxr", "PhotoViewer.FileAssoc.Wdp", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations", ".bmp", "PhotoViewer.FileAssoc.Bitmap", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations", ".jpe", "PhotoViewer.FileAssoc.Jpeg", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations", ".jpeg", "PhotoViewer.FileAssoc.Jpeg", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations", ".gif", "PhotoViewer.FileAssoc.Gif", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations", ".tif", "PhotoViewer.FileAssoc.Tiff", RegistryValueKind.String),
            new RegistryValueDefinition(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations", ".tiff", "PhotoViewer.FileAssoc.Tiff", RegistryValueKind.String),
        };

        private static readonly string[] TelemetryTasks =
        {
            "\\Microsoft\\Windows\\Customer Experience Improvement Program\\Consolidator",
            "\\Microsoft\\Windows\\Customer Experience Improvement Program\\BthSQM",
            "\\Microsoft\\Windows\\Customer Experience Improvement Program\\KernelCeipTask",
            "\\Microsoft\\Windows\\Customer Experience Improvement Program\\UsbCeip",
            "\\Microsoft\\Windows\\Customer Experience Improvement Program\\Uploader",
            "\\Microsoft\\Windows\\Application Experience\\Microsoft Compatibility Appraiser",
            "\\Microsoft\\Windows\\Application Experience\\ProgramDataUpdater",
            "\\Microsoft\\Windows\\Application Experience\\StartupAppTask",
            "\\Microsoft\\Windows\\DiskDiagnostic\\Microsoft-Windows-DiskDiagnosticDataCollector",
            "\\Microsoft\\Windows\\DiskDiagnostic\\Microsoft-Windows-DiskDiagnosticResolver",
            "\\Microsoft\\Windows\\Power Efficiency Diagnostics\\AnalyzeSystem",
            "\\Microsoft\\Windows\\Shell\\FamilySafetyMonitor",
            "\\Microsoft\\Windows\\Shell\\FamilySafetyRefresh",
            "\\Microsoft\\Windows\\Shell\\FamilySafetyUpload",
            "\\Microsoft\\Windows\\Autochk\\Proxy",
            "\\Microsoft\\Windows\\Maintenance\\WinSAT",
            "\\Microsoft\\Windows\\Application Experience\\AitAgent",
            "\\Microsoft\\Windows\\Windows Error Reporting\\QueueReporting",
            "\\Microsoft\\Windows\\CloudExperienceHost\\CreateObjectTask",
            "\\Microsoft\\Windows\\DiskFootprint\\Diagnostics",
            "\\Microsoft\\Windows\\FileHistory\\File History (maintenance mode)",
            "\\Microsoft\\Windows\\PI\\Sqm-Tasks",
            "\\Microsoft\\Windows\\NetTrace\\GatherNetworkInfo",
            "\\Microsoft\\Windows\\AppID\\SmartScreenSpecific",
            "\\Microsoft\\Windows\\WindowsUpdate\\Automatic App Update",
            "\\Microsoft\\Windows\\HelloFace\\FODCleanupTask",
            "\\Microsoft\\Windows\\Feedback\\Siuf\\DmClient",
            "\\Microsoft\\Windows\\Feedback\\Siuf\\DmClientOnScenarioDownload",
            "\\Microsoft\\Windows\\Application Experience\\PcaPatchDbTask",
            "\\Microsoft\\Windows\\Device Information\\Device",
            "\\Microsoft\\Windows\\Device Information\\Device User",
        };

        private static readonly string[] OfficeTelemetryTasks =
        {
            "\\Microsoft\\Office\\OfficeTelemetryAgentFallBack2016",
            "\\Microsoft\\Office\\OfficeTelemetryAgentLogOn2016",
            "\\Microsoft\\Office\\OfficeTelemetryAgentFallBack",
            "\\Microsoft\\Office\\OfficeTelemetryAgentLogOn",
        };

        private static readonly string[] XboxTasks =
        {
            "\\Microsoft\\XblGameSave\\XblGameSaveTask",
            "\\Microsoft\\XblGameSave\\XblGameSaveTaskLogon",
        };

        private static readonly RegistryValueDefinition[] OfficeTelemetryValues =
        {
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\15.0\Outlook\Options\Mail", "EnableLogging", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\15.0\Outlook\Options\Calendar", "EnableCalendarLogging", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\15.0\Word\Options", "EnableLogging", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Office\15.0\OSM", "EnableLogging", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Office\15.0\OSM", "EnableUpload", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\15.0\Common", "QMEnable", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\15.0\Common\Feedback", "Enabled", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\16.0\Outlook\Options\Mail", "EnableLogging", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\16.0\Outlook\Options\Calendar", "EnableCalendarLogging", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\16.0\Word\Options", "EnableLogging", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Office\16.0\OSM", "EnableLogging", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Office\16.0\OSM", "EnableUpload", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\16.0\Common\ClientTelemetry", "DisableTelemetry", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\16.0\Common\ClientTelemetry", "VerboseLogging", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\16.0\Common", "QMEnable", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\16.0\Common\Feedback", "Enabled", 0, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\Common\ClientTelemetry", "DisableTelemetry", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\Common\ClientTelemetry", "VerboseLogging", 0, RegistryValueKind.DWord),
        };

        private static readonly RegistryValueDefinition[] OfficeTelemetryPolicyValues =
        {
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\Software\Policies\microsoft\office\16.0\osm\preventedapplications", "accesssolution", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\Software\Policies\microsoft\office\16.0\osm\preventedapplications", "olksolution", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\Software\Policies\microsoft\office\16.0\osm\preventedapplications", "onenotesolution", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\Software\Policies\microsoft\office\16.0\osm\preventedapplications", "pptsolution", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\Software\Policies\microsoft\office\16.0\osm\preventedapplications", "projectsolution", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\Software\Policies\microsoft\office\16.0\osm\preventedapplications", "publishersolution", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\Software\Policies\microsoft\office\16.0\osm\preventedapplications", "visiosolution", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\Software\Policies\microsoft\office\16.0\osm\preventedapplications", "wdsolution", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\Software\Policies\microsoft\office\16.0\osm\preventedapplications", "xlsolution", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\Software\Policies\microsoft\office\16.0\osm\preventedsolutiontypes", "agave", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\Software\Policies\microsoft\office\16.0\osm\preventedsolutiontypes", "appaddins", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\Software\Policies\microsoft\office\16.0\osm\preventedsolutiontypes", "comaddins", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\Software\Policies\microsoft\office\16.0\osm\preventedsolutiontypes", "documentfiles", 1, RegistryValueKind.DWord),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\Software\Policies\microsoft\office\16.0\osm\preventedsolutiontypes", "templatefiles", 1, RegistryValueKind.DWord),
        };

        private static readonly RegistryValueDefinition[] OfficeTelemetryDefaultValues =
        {
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\15.0\Outlook\Options\Mail", "EnableLogging", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\15.0\Outlook\Options\Calendar", "EnableCalendarLogging", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\15.0\Word\Options", "EnableLogging", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Office\15.0\OSM", "EnableLogging", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Office\15.0\OSM", "EnableUpload", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\15.0\Common", "QMEnable", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\15.0\Common\Feedback", "Enabled", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\16.0\Outlook\Options\Mail", "EnableLogging", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\16.0\Outlook\Options\Calendar", "EnableCalendarLogging", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\16.0\Word\Options", "EnableLogging", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Office\16.0\OSM", "EnableLogging", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Office\16.0\OSM", "EnableUpload", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\16.0\Common\ClientTelemetry", "DisableTelemetry", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\16.0\Common\ClientTelemetry", "VerboseLogging", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\16.0\Common", "QMEnable", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\16.0\Common\Feedback", "Enabled", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\Common\ClientTelemetry", "DisableTelemetry", null, RegistryValueKind.None),
            new RegistryValueDefinition(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Office\Common\ClientTelemetry", "VerboseLogging", null, RegistryValueKind.None),
        };

        internal static void InstallOpenWithCommand()
        {
            ApplyRegistryValues("Install Open Command Prompt context menu", OpenWithCommandValues);
        }

        internal static void RemoveOpenWithCommand()
        {
            const string operation = "Remove Open Command Prompt context menu";
            DeleteRegistryTree(Registry.ClassesRoot, @"Directory\shell\OpenWithCMD", operation);
            DeleteRegistryTree(Registry.ClassesRoot, @"Directory\Background\shell\OpenWithCMD", operation);
            DeleteRegistryTree(Registry.ClassesRoot, @"Drive\shell\OpenWithCMD", operation);
        }

        internal static void InstallTakeOwnership()
        {
            ApplyRegistryValues("Install Take Ownership context menu", TakeOwnershipValues);
        }

        internal static void RemoveTakeOwnership()
        {
            DeleteRegistryTree(Registry.ClassesRoot, @"*\shell\runas", "Remove Take Ownership context menu");
            DeleteRegistryTree(Registry.ClassesRoot, @"Directory\shell\runas", "Remove Take Ownership context menu");
        }

        internal static void ApplyPowerMenu()
        {
            ApplyRegistryValues("Power Menu context menu", PowerMenuValues);
        }

        internal static void ApplyDesktopShortcuts()
        {
            ApplyRegistryValues("Desktop Shortcuts context menu", DesktopShortcutsValues);
        }

        internal static void ApplySystemTools()
        {
            ApplyRegistryValues("System Tools context menu", SystemToolsValues);
        }

        internal static void ApplyWindowsApps()
        {
            ApplyRegistryValues("Windows Apps context menu", WindowsAppsValues);
        }

        internal static void ApplySystemShortcuts()
        {
            ApplyRegistryValues("System Shortcuts context menu", SystemShortcutsValues);
        }

        internal static void RestoreClassicPhotoViewer()
        {
            ApplyRegistryValues("Restore Classic Photo Viewer", ClassicPhotoViewerValues);
        }

        internal static void DisableClassicPhotoViewer()
        {
            DeleteRegistryTree(Registry.ClassesRoot, @"Applications\photoviewer.dll\shell\open", "Disable Classic Photo Viewer");
            DeleteRegistryTree(Registry.ClassesRoot, @"Applications\photoviewer.dll\shell\print", "Disable Classic Photo Viewer");
            DeleteRegistryTree(Registry.ClassesRoot, "PhotoViewer.FileAssoc.Bitmap", "Disable Classic Photo Viewer");
            DeleteRegistryTree(Registry.ClassesRoot, "PhotoViewer.FileAssoc.JFIF", "Disable Classic Photo Viewer");
            DeleteRegistryTree(Registry.ClassesRoot, "PhotoViewer.FileAssoc.Jpeg", "Disable Classic Photo Viewer");
            DeleteRegistryTree(Registry.ClassesRoot, "PhotoViewer.FileAssoc.Gif", "Disable Classic Photo Viewer");
            DeleteRegistryTree(Registry.ClassesRoot, "PhotoViewer.FileAssoc.Png", "Disable Classic Photo Viewer");
            DeleteRegistryTree(Registry.ClassesRoot, "PhotoViewer.FileAssoc.Wdp", "Disable Classic Photo Viewer");
            DeleteRegistryTree(Registry.ClassesRoot, @"SystemFileAssociations\image\shell\Image Preview", "Disable Classic Photo Viewer");
            DeleteRegistryValue(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities", "ApplicationDescription", "Disable Classic Photo Viewer");
            DeleteRegistryValue(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities", "ApplicationName", "Disable Classic Photo Viewer");
            DeleteRegistryTree(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations", "Disable Classic Photo Viewer");
        }

        internal static bool DisableTelemetryTasks()
        {
            return Utilities.SetScheduledTasksEnabled("Disable telemetry scheduled tasks", TelemetryTasks, false, true);
        }

        internal static bool EnableTelemetryTasks()
        {
            return Utilities.SetScheduledTasksEnabled("Enable telemetry scheduled tasks", TelemetryTasks, true, false);
        }

        internal static void DisableXboxTasks()
        {
            Utilities.SetScheduledTasksEnabled("Disable Xbox scheduled tasks", XboxTasks, false, true);
        }

        internal static void EnableXboxTasks()
        {
            Utilities.SetScheduledTasksEnabled("Enable Xbox scheduled tasks", XboxTasks, true, false);
        }

        internal static void DisableOffice2016Telemetry()
        {
            ApplyRegistryValues("Disable Office telemetry", OfficeTelemetryPolicyValues);
            ApplyRegistryValues("Disable Office telemetry", OfficeTelemetryValues);
            Utilities.SetScheduledTasksEnabled("Disable Office telemetry scheduled tasks", OfficeTelemetryTasks, false, true);
        }

        internal static void EnableOffice2016Telemetry()
        {
            DeleteRegistryValues(OfficeTelemetryDefaultValues, "Enable Office telemetry");
            DeleteRegistryValues(OfficeTelemetryPolicyValues, "Enable Office telemetry");
            Utilities.SetScheduledTasksEnabled("Enable Office telemetry scheduled tasks", OfficeTelemetryTasks, true, false);
        }

        private static void ApplyRegistryValues(string operation, RegistryValueDefinition[] values)
        {
            foreach (RegistryValueDefinition entry in values)
            {
                try
                {
                    if (entry.Kind == RegistryValueKind.None)
                    {
                        DeleteRegistryValue(entry.KeyPath, entry.ValueName, operation);
                    }
                    else
                    {
                        ActivityRegistry.SetValue(entry.KeyPath, entry.ValueName, entry.Value, entry.Kind);
                    }
                }
                catch (Exception ex)
                {
                    Logger.LogError(operation + " | " + entry.KeyPath + "\\" + entry.ValueName, ex.Message, ex.StackTrace);
                }
            }
        }

        private static void DeleteRegistryValues(RegistryValueDefinition[] values, string operation)
        {
            foreach (RegistryValueDefinition entry in values)
                DeleteRegistryValue(entry.KeyPath, entry.ValueName, operation);
        }

        private static void DeleteRegistryValue(string fullKeyPath, string valueName, string operation)
        {
            int separator = fullKeyPath.IndexOf('\\');
            if (separator <= 0) throw new ArgumentException("A fully qualified registry path is required.", "fullKeyPath");

            RegistryKey root = ResolveRegistryRoot(fullKeyPath.Substring(0, separator));
            string subKeyPath = fullKeyPath.Substring(separator + 1);
            try
            {
                using (RegistryKey key = root.OpenSubKey(subKeyPath, true))
                {
                    if (key != null)
                    {
                        ActivityRegistry.DeleteValue(key, valueName, false);
                    }
                    else
                    {
                        // A missing value (including a missing parent key) is itself the expected
                        // state for delete-based tweaks. Capture it rather than silently omitting
                        // this component from the audit baseline.
                        ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue,
                            fullKeyPath, valueName, RegistryView.Default.ToString(),
                            ActivityRegistry.CaptureValue(fullKeyPath, valueName));
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError(operation + " | " + fullKeyPath + "\\" + valueName, ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure(operation, fullKeyPath + "\\" + valueName + ": " + ex.Message);
            }
        }

        private static void DeleteRegistryValue(RegistryKey root, string subKeyPath, string valueName, string operation)
        {
            string fullKeyPath = root.Name + "\\" + subKeyPath;
            try
            {
                using (RegistryKey key = root.OpenSubKey(subKeyPath, true))
                {
                    if (key != null)
                    {
                        ActivityRegistry.DeleteValue(key, valueName, false);
                    }
                    else
                    {
                        ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue,
                            fullKeyPath, valueName, RegistryView.Default.ToString(),
                            ActivityRegistry.CaptureValue(fullKeyPath, valueName));
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError(operation + " | " + subKeyPath + "\\" + valueName, ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure(operation, subKeyPath + "\\" + valueName + ": " + ex.Message);
            }
        }

        private static void DeleteRegistryTree(RegistryKey root, string subKeyPath, string operation)
        {
            try
            {
                using (RegistryKey existing = root.OpenSubKey(subKeyPath, false))
                {
                    if (existing == null)
                    {
                        string missingKeyPath = root.Name + "\\" + subKeyPath;
                        ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryKey,
                            missingKeyPath, string.Empty, RegistryView.Default.ToString(),
                            ActivityRegistry.CaptureKey(missingKeyPath, RegistryView.Default.ToString()));
                        return;
                    }
                }
                ActivityRegistry.DeleteSubKeyTree(root, subKeyPath, false);
            }
            catch (Exception ex)
            {
                Logger.LogError(operation + " | " + root.Name + "\\" + subKeyPath, ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure(operation, root.Name + "\\" + subKeyPath + ": " + ex.Message);
            }
        }

        private static RegistryKey ResolveRegistryRoot(string hive)
        {
            switch (hive.ToUpperInvariant())
            {
                case "HKEY_CLASSES_ROOT": return Registry.ClassesRoot;
                case "HKEY_CURRENT_USER": return Registry.CurrentUser;
                case "HKEY_LOCAL_MACHINE": return Registry.LocalMachine;
                case "HKEY_USERS": return Registry.Users;
                case "HKEY_CURRENT_CONFIG": return Registry.CurrentConfig;
                default: throw new ArgumentException("Unsupported registry hive: " + hive, "hive");
            }
        }

        private sealed class RegistryValueDefinition
        {
            internal RegistryValueDefinition(string keyPath, string valueName, object value, RegistryValueKind kind)
            {
                KeyPath = keyPath;
                ValueName = valueName;
                Value = value;
                Kind = kind;
            }

            internal string KeyPath { get; private set; }
            internal string ValueName { get; private set; }
            internal object Value { get; private set; }
            internal RegistryValueKind Kind { get; private set; }
        }

    }
}

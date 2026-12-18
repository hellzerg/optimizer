using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;

namespace Optimizer {
    internal static class FontHelper {
        internal static string[] GetAvailableFonts()
        {
            using (InstalledFontCollection fonts = new InstalledFontCollection())
            {
                FontFamily[] families = fonts.Families;
                try
                {
                    return families.Select(x => x.Name).ToArray();
                }
                finally
                {
                    foreach (FontFamily family in families)
                    {
                        if (family != null) family.Dispose();
                    }
                }
            }
        }

        internal static void ChangeGlobalFont(string fontName)
        {
            try
            {
                using (RegistryKey fontsKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts", true))
                {
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI (TrueType)", "");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Bold (TrueType)", "");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Bold Italic (TrueType)", "");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Italic (TrueType)", "");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Light (TrueType)", "");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Semibold (TrueType)", "");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Symbol (TrueType)", "");
                }

                using (RegistryKey fontSubstitutesKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\FontSubstitutes", true))
                {
                    ActivityRegistry.SetValue(fontSubstitutesKey, "Segoe UI", fontName);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("FontHelper.ChangeGlobalFont", ex.Message, ex.StackTrace);
            }
        }

        internal static string GetCurrentGlobalFont()
        {
            try
            {
                using (RegistryKey fontSubstitutesKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\FontSubstitutes", false))
                {
                    return fontSubstitutesKey.GetValue("Segoe UI", string.Empty) as string;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("FontHelper.GetCurrentGlobalFont", ex.Message, ex.StackTrace);
                return string.Empty;
            }
        }

        internal static void RestoreDefaultGlobalFont()
        {
            try
            {
                using (RegistryKey fontsKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts", true))
                {
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI (TrueType)", "segoeui.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Black (TrueType)", "seguibl.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Black Italic (TrueType)", "seguibli.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Bold (TrueType)", "segoeuib.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Bold Italic (TrueType)", "segoeuiz.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Emoji (TrueType)", "seguiemj.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Historic (TrueType)", "seguihis.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Italic (TrueType)", "segoeuii.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Light (TrueType)", "segoeuil.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Light Italic (TrueType)", "seguili.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Semibold (TrueType)", "seguisb.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Semibold Italic (TrueType)", "seguisbi.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Semilight (TrueType)", "segoeuisl.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Semilight Italic (TrueType)", "seguisli.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe UI Symbol (TrueType)", "seguisym.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe MDL2 Assets (TrueType)", "segmdl2.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe Print (TrueType)", "segoepr.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe Print Bold (TrueType)", "segoeprb.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe Script (TrueType)", "segoesc.ttf");
                    ActivityRegistry.SetValue(fontsKey, "Segoe Script Bold (TrueType)", "segoescb.ttf");
                }

                using (RegistryKey fontSubstitutesKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\FontSubstitutes", true))
                {
                    ActivityRegistry.DeleteValue(fontSubstitutesKey, "Segoe UI", false);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("FontHelper.RestoreDefaultGlobalFont", ex.Message, ex.StackTrace);
            }
        }
    }
}

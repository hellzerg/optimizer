using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace Optimizer
{
    public sealed partial class MainForm
    {
        const int TweakSearchMaximumResults = 50;

        CardPanel _tweakSearchHost;
        CardPanel _tweakSearchPopup;
        FluentButton _tweakSearchIcon;
        TextBox _tweakSearchBox;
        FluentLabel _tweakSearchResultsTitle;
        FluentLabel _tweakSearchNoResults;
        Timer _tweakSearchTimer;
        readonly List<FluentButton> _tweakSearchResultButtons = new List<FluentButton>();
        readonly Dictionary<string, List<TweakSearchMatch>> _tweakSearchExactIndex =
            new Dictionary<string, List<TweakSearchMatch>>(StringComparer.Ordinal);
        List<TweakSearchEntry> _tweakSearchEntries = new List<TweakSearchEntry>();

        sealed class TweakSearchEntry
        {
            internal ToggleCard Toggle;
            internal TabPage Page;
            internal string Name;
            internal string Description;
            internal string Category;
            internal string ControlName;
            internal string[] Aliases;
            internal string NormalizedName;
            internal string NormalizedDescription;
            internal string NormalizedCategory;
            internal string NormalizedControlName;
            internal string[] NormalizedAliases;
            internal string[] NameWords;
            internal string[] AliasWords;
            internal string[] DescriptionWords;
            internal string[] CategoryWords;
        }

        sealed class TweakSearchMatch
        {
            internal TweakSearchEntry Entry;
            internal int Score;
        }

        static readonly HashSet<string> TweakSearchStopWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "a", "about", "an", "and", "are", "as", "at", "be", "can", "do", "does",
            "enable", "enabled", "disable", "disabled", "feature", "features", "find", "for", "from", "how",
            "i", "in", "is", "it", "me", "my", "of", "off", "on", "option", "options", "or",
            "please", "search", "setting", "settings", "show", "stop", "that", "the", "this", "to",
            "turn", "want", "was", "what", "when", "where", "which", "who", "why", "windows",
            "with", "you", "your", "not", "dont", "doesnt", "cant", "could", "would", "should",
            "looking", "lookingfor", "need", "want", "like", "please", "something", "anything"
        };

        // These are search vocabulary only. The actual setting, availability, state and action
        // always come from the registered ToggleCard in the existing application UI.
        static readonly Dictionary<string, string[]> TweakSearchAliases = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            { "quickAccessToggle", new[] { "quick access menu", "system tray menu", "tray icon", "notification area menu", "optimizer tray menu" } },
            { "autoStartToggle", new[] { "start with windows", "run at startup", "launch on startup", "startup application" } },
            { "autoUpdateToggle", new[] { "update on launch", "check for updates", "automatic optimizer updates", "application updates" } },
            { "themeModeToggle", new[] { "dark mode", "light mode", "appearance", "application theme", "color theme" } },
            { "dpiAwarenessToggle", new[] { "high dpi", "display scaling", "per monitor dpi", "screen scaling", "blurry application" } },
            { "svcHostSplittingToggle", new[] { "svchost", "service host splitting", "service isolation", "separate windows services", "service processes" } },
            { "hpetSw", new[] { "high precision event timer", "hpet", "timer latency", "system timer", "performance timer" } },
            { "loginVerboseSw", new[] { "verbose status messages", "detailed startup messages", "boot messages", "logon messages" } },
            { "uODSw", new[] { "remove onedrive", "onedrive removal", "uninstall onedrive", "cloud storage client", "microsoft cloud sync", "file sync client" } },
            { "regBackupSw", new[] { "registry backup", "backup registry", "restore registry", "registry safety" } },
            { "snapAssistSw", new[] { "snap layouts", "snap windows", "window snapping", "snap groups", "multitasking windows" } },
            { "classicContextSw", new[] { "classic context menu", "old right click menu", "windows 11 context menu", "legacy context menu" } },
            { "compactModeSw", new[] { "compact view", "explorer spacing", "file explorer density", "tight spacing" } },
            { "copilotSw", new[] { "copilot", "windows copilot", "ai assistant", "artificial intelligence", "generative ai", "windows ai" } },
            { "leftTaskbarSw", new[] { "taskbar alignment", "left aligned taskbar", "centered taskbar", "taskbar position" } },
            { "chatSw", new[] { "teams chat", "taskbar chat", "chat icon", "microsoft teams" } },
            { "stickersSw", new[] { "desktop stickers", "sticker editor", "desktop decoration" } },
            { "autoUpdatesSw", new[] { "windows update", "automatic updates", "windows patching", "update downloads", "update installation" } },
            { "storeUpdatesSw", new[] { "microsoft store updates", "store app updates", "store automatic updates", "app updates" } },
            { "insiderSw", new[] { "windows insider", "insider preview", "preview builds", "beta windows", "dev channel" } },
            { "driversSw", new[] { "driver updates", "windows driver updates", "automatic driver installation", "device drivers" } },
            { "inkSw", new[] { "windows ink", "pen workspace", "digital pen", "inking" } },
            { "spellSw", new[] { "typing suggestions", "spell check", "text suggestions", "handwriting data", "typing insights", "keyboard typing" } },
            { "ccSw", new[] { "clipboard", "clipboard history", "cloud clipboard", "clipboard sync" } },
            { "mouseWheelSw", new[] { "mouse wheel", "scroll direction", "reverse scrolling", "natural scrolling", "mouse scroll" } },
            { "gameModeSw", new[] { "gaming performance", "game mode", "game optimization", "gaming settings" } },
            { "hagsSw", new[] { "hardware accelerated gpu scheduling", "gpu scheduling", "graphics scheduling", "graphics scheduler", "gpu" } },
            { "xboxSw", new[] { "xbox services", "xbox live", "gaming services", "game services", "xbox networking" } },
            { "gameBarSw", new[] { "xbox game bar", "game dvr", "gaming overlay", "game overlay", "screen capture gaming" } },
            { "telemetryServicesSw", new[] { "tracking", "telemetry", "diagnostics", "data collection", "usage data", "customer experience improvement", "ceip", "diagnostic services" } },
            { "cortanaSw", new[] { "cortana", "voice assistant", "windows assistant", "web search start menu", "search assistant" } },
            { "privacySw", new[] { "privacy", "tracking", "data collection", "diagnostics", "personalized content", "app permissions", "privacy settings" } },
            { "biometricsSw", new[] { "windows hello", "fingerprint", "face recognition", "facial recognition", "biometric login", "face id" } },
            { "locationServicesSw", new[] { "location", "location tracking", "gps", "geolocation", "find my device", "location provider", "maps location", "position tracking" } },
            { "newsInterestsSw", new[] { "news and interests", "news feed", "taskbar news", "interests feed", "widgets feed" } },
            { "adsSw", new[] { "advertising id", "personalized ads", "start menu ads", "suggestions", "recommendations", "advertising", "promotional content" } },
            { "edgeTelemetrySw", new[] { "edge tracking", "edge diagnostics", "edge data collection", "browser telemetry", "microsoft edge privacy" } },
            { "edgeAiSw", new[] { "edge ai", "edge discover", "edge sidebar", "copilot in edge", "browser ai", "discover bar", "browser assistant" } },
            { "oldExplorerSw", new[] { "quick access history", "recent files", "file explorer history", "explorer recents", "frequently used folders", "file history" } },
            { "hideWeatherSw", new[] { "weather widget", "taskbar weather", "weather icon", "news and interests" } },
            { "hideSearchSw", new[] { "taskbar search", "search box", "search icon", "search button", "windows search box" } },
            { "peopleSw", new[] { "my people", "people bar", "taskbar contacts", "contacts taskbar" } },
            { "longPathsSw", new[] { "long paths", "path length limit", "260 character limit", "maximum path length", "win32 long paths" } },
            { "tpmSw", new[] { "tpm 2.0", "trusted platform module", "windows 11 requirements", "cpu compatibility check", "hardware requirements", "windows 11 setup checks" } },
            { "sensorSw", new[] { "sensors", "sensor services", "motion sensors", "sensor access" } },
            { "castSw", new[] { "miracast", "wireless display", "projecting to this pc", "screen casting", "wireless projection" } },
            { "oldMixerSw", new[] { "volume mixer", "legacy volume control", "old sound mixer", "classic volume slider" } },
            { "vbsSw", new[] { "virtualization based security", "vbs", "memory integrity", "core isolation", "hvci", "hypervisor protected code integrity" } },
            { "classicPhotoViewerSw", new[] { "windows photo viewer", "classic photo viewer", "old image viewer", "default picture viewer" } },
            { "modernStandbySw", new[] { "modern standby", "s0 standby", "connected standby", "sleep mode", "standby power" } },
            { "systemRestoreSw", new[] { "system restore", "restore points", "system protection", "restore point creation" } },
            { "superfetchSw", new[] { "sysmain", "superfetch", "prefetch", "memory preloading", "service host sysmain" } },
            { "hibernateSw", new[] { "hibernation", "hibernate", "sleep", "fast startup", "power saving", "hiberfil sys" } },
            { "ntfsStampSw", new[] { "ntfs timestamp", "last access time", "last access timestamp", "file access timestamp", "ntfs last access" } },
            { "winSearchSw", new[] { "windows search", "search indexing", "indexer", "search service", "file indexing", "slow search" } },
            { "telemetryTasksSw", new[] { "tracking", "telemetry", "scheduled diagnostics", "scheduled telemetry", "data collection tasks", "customer experience improvement", "ceip tasks", "feedback tasks" } },
            { "mediaSharingSw", new[] { "media player sharing", "dlna", "media streaming", "streaming media", "windows media sharing" } },
            { "homegroupSw", new[] { "homegroup", "home network sharing", "network discovery", "legacy home networking" } },
            { "smb1Sw", new[] { "smb 1.0", "smbv1", "smb version 1", "legacy file sharing", "old network file sharing", "smb protocol" } },
            { "smb2Sw", new[] { "smb 2.0", "smbv2", "smb version 2", "network file sharing", "smb protocol" } },
            { "disableOneDriveSw", new[] { "onedrive", "cloud sync", "file synchronization", "microsoft cloud storage", "sync client", "files on demand" } },
            { "officeTelemetrySw", new[] { "office telemetry", "office tracking", "office diagnostics", "microsoft 365 telemetry", "office data collection" } },
            { "ffTelemetrySw", new[] { "firefox telemetry", "firefox tracking", "browser diagnostics", "mozilla data collection" } },
            { "chromeTelemetrySw", new[] { "chrome telemetry", "chrome tracking", "google chrome diagnostics", "browser data collection" } },
            { "nvidiaTelemetrySw", new[] { "nvidia telemetry", "geforce telemetry", "nvidia tracking", "graphics driver data collection" } },
            { "vsSw", new[] { "visual studio telemetry", "visual studio tracking", "developer tools diagnostics", "microsoft developer telemetry" } },
            { "performanceSw", new[] { "performance tweaks", "system performance", "optimization", "background performance" } },
            { "allTrayIconsSw", new[] { "notification area icons", "system tray icons", "show all tray icons", "hidden icons" } },
            { "noMenuDelaySw", new[] { "menu delay", "menu animation delay", "right click delay", "faster menus" } },
            { "networkSw", new[] { "network throttling", "multimedia network throttling", "bandwidth throttling", "network performance" } },
            { "reportingSw", new[] { "error reporting", "windows error reporting", "wer", "crash reports", "diagnostic reports" } },
            { "compatSw", new[] { "program compatibility assistant", "compatibility assistant", "application compatibility prompts", "pca service" } },
            { "printSw", new[] { "print spooler", "printing service", "printer service", "windows printing" } },
            { "faxSw", new[] { "fax service", "windows fax", "fax modem" } },
            { "stickySw", new[] { "sticky keys", "accessibility keyboard", "keyboard shortcut accessibility" } },
            { "smartScreenSw", new[] { "smartscreen", "app reputation", "download protection", "phishing protection", "malicious download protection" } },
            { "defenderTelemetrySw", new[] { "defender telemetry", "microsoft defender tracking", "antivirus diagnostics", "windows security data collection", "defender data" } },
            { "enableUtcSw", new[] { "utc time", "coordinated universal time", "dual boot clock", "real time clock", "rtc" } },
            { "AddCMDB", new[] { "open command prompt here", "cmd here", "command prompt context menu", "terminal context menu" } },
            { "AddOwnerB", new[] { "take ownership", "file ownership", "folder ownership", "permissions context menu" } },
            { "DSB", new[] { "desktop shortcuts", "desktop icons", "desktop context menu" } },
            { "SSB", new[] { "system shortcuts", "system tools shortcuts", "windows shortcuts context menu" } },
            { "STB", new[] { "system tools", "administrative tools context menu" } },
            { "PMB", new[] { "power menu", "shutdown menu", "restart menu", "power options context menu" } },
            { "WAB", new[] { "windows apps", "applications context menu", "app shortcuts" } }
        };

        void InitTweakSearchUi()
        {
            if (_tweakSearchHost != null) return;

            Palette palette = ThemeManager.Current;
            int searchWidth = Draw.SI(332);
            int searchHeight = Draw.SI(38);
            int rightMargin = Draw.SI(18);

            _tweakSearchHost = new CardPanel
            {
                Name = "tweakSearchHost",
                Size = new Size(searchWidth, searchHeight),
                Location = new Point(Math.Max(Draw.SI(260), ClientSize.Width - searchWidth - rightMargin), Draw.SI(70)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Padding = new Padding(Draw.SI(5)),
                BackColor = palette.Layer1,
                TabStop = false
            };

            _tweakSearchIcon = new FluentButton
            {
                Name = "tweakSearchIcon",
                Kind = ButtonKind.Subtle,
                Glyph = SidebarNav.Glyph.Search,
                Size = new Size(Draw.SI(28), Draw.SI(28)),
                TabStop = false,
                Cursor = Cursors.Hand
            };

            _tweakSearchBox = new TextBox
            {
                Name = "tweakSearchBox",
                BorderStyle = BorderStyle.None,
                Font = Typography.Get(10f, Typography.Weight.Regular),
                BackColor = palette.Layer1,
                ForeColor = palette.TextPrimary,
                AutoSize = false,
                Multiline = false,
                TextAlign = HorizontalAlignment.Left,
                Margin = Padding.Empty,
                MaxLength = 100,
                AccessibleRole = AccessibleRole.Text,
                AccessibleName = T("tweakSearchHint", "Search settings"),
                AccessibleDescription = T("tweakSearchDescription", "Search settings by name, description or related terms.")
            };

            _tweakSearchHost.Controls.Add(_tweakSearchIcon);
            _tweakSearchHost.Controls.Add(_tweakSearchBox);
            _tweakSearchIcon.Click += (s, e) =>
            {
                _tweakSearchBox.Focus();
                _tweakSearchBox.SelectAll();
            };
            _tweakSearchHost.Resize += (s, e) => LayoutTweakSearchHost();
            LayoutTweakSearchHost();

            _tweakSearchPopup = new CardPanel
            {
                Name = "tweakSearchResults",
                Size = new Size(Draw.SI(360), Draw.SI(100)),
                Location = new Point(Math.Max(Draw.SI(260), ClientSize.Width - Draw.SI(360) - rightMargin), _tweakSearchHost.Bottom + Draw.SI(6)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Padding = new Padding(Draw.SI(10)),
                AutoScroll = true,
                Visible = false,
                TabStop = false
            };

            _tweakSearchResultsTitle = NewLabel(_tweakSearchPopup, 9.5f, Typography.Weight.Semibold, LabelTone.Primary);
            _tweakSearchResultsTitle.Location = new Point(_tweakSearchPopup.Padding.Left, _tweakSearchPopup.Padding.Top);
            _tweakSearchResultsTitle.Size = new Size(_tweakSearchPopup.ClientSize.Width - _tweakSearchPopup.Padding.Horizontal, Draw.SI(22));
            _tweakSearchResultsTitle.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            _tweakSearchNoResults = NewLabel(_tweakSearchPopup, 9.5f, Typography.Weight.Regular, LabelTone.Secondary);
            _tweakSearchNoResults.Text = T("tweakSearchNoResults", "No matching settings found.");
            _tweakSearchNoResults.Location = new Point(_tweakSearchPopup.Padding.Left, Draw.SI(38));
            _tweakSearchNoResults.Size = new Size(_tweakSearchPopup.ClientSize.Width - _tweakSearchPopup.Padding.Horizontal, Draw.SI(42));
            _tweakSearchNoResults.Visible = false;
            _tweakSearchNoResults.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            Controls.Add(_tweakSearchHost);
            Controls.Add(_tweakSearchPopup);
            _tweakSearchHost.BringToFront();
            _tweakSearchPopup.BringToFront();

            SetCue(_tweakSearchBox, T("tweakSearchHint", "Search settings"));
            _tweakSearchTimer = new Timer(components) { Interval = 160 };
            _tweakSearchTimer.Tick += (s, e) =>
            {
                _tweakSearchTimer.Stop();
                UpdateTweakSearchResults();
            };
            _tweakSearchBox.TextChanged += (s, e) =>
            {
                _tweakSearchTimer.Stop();
                if (string.IsNullOrWhiteSpace(_tweakSearchBox.Text))
                {
                    HideTweakSearchResults();
                    return;
                }
                _tweakSearchTimer.Start();
            };
            _tweakSearchBox.KeyDown += TweakSearchBox_KeyDown;
            _tweakSearchBox.LostFocus += TweakSearchBox_LostFocus;
            _tweakSearchPopup.Resize += (s, e) =>
            {
                _tweakSearchResultsTitle.Size = new Size(Math.Max(0, _tweakSearchPopup.ClientSize.Width - _tweakSearchPopup.Padding.Horizontal), Draw.SI(22));
                _tweakSearchNoResults.Size = new Size(Math.Max(0, _tweakSearchPopup.ClientSize.Width - _tweakSearchPopup.Padding.Horizontal), Draw.SI(42));
            };

            ThemeManager.Apply(_tweakSearchHost);
            ThemeManager.Apply(_tweakSearchPopup);
            RefreshTweakSearchStrings();
        }

        void LayoutTweakSearchHost()
        {
            if (_tweakSearchHost == null) return;

            int iconSize = Math.Min(Draw.SI(28), _tweakSearchHost.ClientSize.Height);
            int x = Draw.SI(6);
            int iconY = (_tweakSearchHost.ClientSize.Height - iconSize) / 2;

            _tweakSearchIcon.Location = new Point(x, iconY);
            _tweakSearchIcon.Size = new Size(iconSize, iconSize);
            int textBoxHeight = Math.Min(
                _tweakSearchHost.ClientSize.Height,
                Math.Max(Draw.SI(24), _tweakSearchBox.Font.Height + Draw.SI(8)));
            int textBoxTop = (_tweakSearchHost.ClientSize.Height - textBoxHeight) / 2;
            _tweakSearchBox.SetBounds(
                x + iconSize + Draw.SI(5),
                textBoxTop,
                Math.Max(Draw.SI(100), _tweakSearchHost.ClientSize.Width - x - iconSize - Draw.SI(16)),
                textBoxHeight);
        }

        void RefreshTweakSearchStrings()
        {
            if (_tweakSearchBox == null) return;

            string hint = T("tweakSearchHint", "Search settings");
            _tweakSearchBox.AccessibleName = hint;
            _tweakSearchBox.AccessibleDescription = T("tweakSearchDescription", "Search settings by name, description or related terms.");
            SetCue(_tweakSearchBox, hint);
            if (_tweakSearchNoResults != null)
                _tweakSearchNoResults.Text = T("tweakSearchNoResults", "No matching settings found.");

            // Rebuild only when the UI language is refreshed. Search keystrokes use this
            // normalized snapshot rather than traversing controls and normalizing text again.
            RebuildTweakSearchIndex();

            if (!string.IsNullOrWhiteSpace(_tweakSearchBox.Text))
            {
                _tweakSearchTimer.Stop();
                UpdateTweakSearchResults();
            }
        }

        void TweakSearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                _tweakSearchBox.Clear();
                HideTweakSearchResults();
                e.SuppressKeyPress = true;
                e.Handled = true;
                return;
            }

            if (e.KeyCode == Keys.Enter)
            {
                if (_tweakSearchResultButtons.Count > 0)
                    _tweakSearchResultButtons[0].PerformClick();
                e.SuppressKeyPress = true;
                e.Handled = true;
                return;
            }

            if (e.KeyCode == Keys.Down && _tweakSearchResultButtons.Count > 0)
            {
                _tweakSearchResultButtons[0].Focus();
                e.SuppressKeyPress = true;
                e.Handled = true;
            }
        }

        void TweakSearchBox_LostFocus(object sender, EventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((MethodInvoker)(() =>
                {
                    if (IsDisposed || _tweakSearchPopup == null || _tweakSearchHost == null) return;
                    if (!_tweakSearchPopup.ContainsFocus && !_tweakSearchHost.ContainsFocus)
                    {
                        if (_tweakSearchTimer != null) _tweakSearchTimer.Stop();
                        HideTweakSearchResults();
                    }
                }));
            }
            catch (InvalidOperationException) { }
        }

        void UpdateTweakSearchResults()
        {
            if (_tweakSearchBox == null || _tweakSearchPopup == null) return;

            string query = _tweakSearchBox.Text;
            if (string.IsNullOrWhiteSpace(query))
            {
                HideTweakSearchResults();
                return;
            }

            List<TweakSearchMatch> matches = FindTweakSearchMatches(query);
            _tweakSearchPopup.SuspendLayout();
            try
            {
                foreach (FluentButton button in _tweakSearchResultButtons)
                {
                    _tweakSearchPopup.Controls.Remove(button);
                    button.Dispose();
                }
                _tweakSearchResultButtons.Clear();

                int left = _tweakSearchPopup.Padding.Left;
                int width = Math.Max(Draw.SI(220), _tweakSearchPopup.ClientSize.Width - _tweakSearchPopup.Padding.Horizontal);
                int headerHeight = Draw.SI(26);
                int rowHeight = Draw.SI(56);
                int y = _tweakSearchPopup.Padding.Top + headerHeight;

                _tweakSearchResultsTitle.Text = string.Format(CultureInfo.CurrentCulture, "{0} ({1})", T("lblResults", "Results"), matches.Count);
                _tweakSearchNoResults.Visible = matches.Count == 0;
                _tweakSearchNoResults.Location = new Point(left, y + Draw.SI(2));

                int displayCount = matches.Count;
                for (int i = 0; i < displayCount; i++)
                {
                    TweakSearchEntry entry = matches[i].Entry;
                    string state = entry.Toggle.ToggleChecked
                        ? T("profilesPreviewEnabled", "Enabled")
                        : T("profilesPreviewDisabled", "Disabled");
                    string resultTitle = string.IsNullOrWhiteSpace(entry.Name) ? entry.ControlName : entry.Name;
                    string detail = string.Format(CultureInfo.CurrentCulture, "{0} · {1}", entry.Category, state);

                    FluentButton resultButton = new FluentButton
                    {
                        Name = "tweakSearchResult" + i.ToString(CultureInfo.InvariantCulture),
                        Text = resultTitle + Environment.NewLine + detail,
                        Kind = ButtonKind.Subtle,
                        Font = Typography.Get(9.25f, Typography.Weight.Regular),
                        TextAlign = ContentAlignment.MiddleLeft,
                        Padding = new Padding(Draw.SI(10), Draw.SI(3), Draw.SI(8), Draw.SI(3)),
                        Location = new Point(left, y + i * rowHeight),
                        Size = new Size(width, rowHeight - Draw.SI(2)),
                        Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                        AccessibleRole = AccessibleRole.PushButton,
                        AccessibleName = resultTitle,
                        AccessibleDescription = string.IsNullOrWhiteSpace(entry.Description)
                            ? detail
                            : detail + ". " + entry.Description,
                        Tag = entry
                    };
                    resultButton.Click += TweakSearchResult_Click;
                    resultButton.KeyDown += TweakSearchResult_KeyDown;
                    _tweakSearchResultButtons.Add(resultButton);
                    _tweakSearchPopup.Controls.Add(resultButton);
                }

                int contentHeight = matches.Count == 0
                    ? y + Draw.SI(50)
                    : y + displayCount * rowHeight + _tweakSearchPopup.Padding.Bottom;
                _tweakSearchPopup.AutoScrollMinSize = new Size(0, contentHeight);
                int maxHeight = Math.Max(Draw.SI(150), ClientSize.Height - _tweakSearchPopup.Top - Draw.SI(18));
                _tweakSearchPopup.Height = Math.Min(contentHeight + _tweakSearchPopup.Padding.Bottom, Math.Min(Draw.SI(470), maxHeight));
                _tweakSearchPopup.Visible = true;
                _tweakSearchPopup.BringToFront();
            }
            finally
            {
                _tweakSearchPopup.ResumeLayout(true);
            }
        }

        List<TweakSearchMatch> FindTweakSearchMatches(string query)
        {
            string normalizedQuery = NormalizeTweakSearchText(query);
            if (normalizedQuery.Length == 0) return new List<TweakSearchMatch>();

            // Exact names and aliases resolve through a hash lookup (O(1) average case).
            // Partial and fuzzy searches scan the small, pre-normalized in-memory catalogue.
            List<TweakSearchMatch> exactMatches;
            if (_tweakSearchExactIndex.TryGetValue(normalizedQuery, out exactMatches))
            {
                return exactMatches
                    .Where(match => IsTweakSearchEntryAvailable(match.Entry))
                    .OrderByDescending(match => match.Score)
                    .ThenBy(match => match.Entry.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Take(TweakSearchMaximumResults)
                    .ToList();
            }

            List<TweakSearchMatch> phraseMatches = new List<TweakSearchMatch>();
            foreach (TweakSearchEntry entry in _tweakSearchEntries)
            {
                if (!IsTweakSearchEntryAvailable(entry)) continue;

                if (entry.NormalizedDescription.IndexOf(normalizedQuery, StringComparison.Ordinal) >= 0)
                    phraseMatches.Add(new TweakSearchMatch { Entry = entry, Score = 700 });
            }

            // Prefer a complete description phrase over loose token matches. Exact names
            // and aliases have already been returned by the hash index above.
            if (phraseMatches.Count > 0)
                return phraseMatches
                    .OrderByDescending(match => match.Score)
                    .ThenBy(match => match.Entry.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Take(TweakSearchMaximumResults)
                    .ToList();

            string[] queryTokens = normalizedQuery.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            queryTokens = queryTokens
                .Where(token => token.Length >= 2 && !TweakSearchStopWords.Contains(token))
                .ToArray();
            if (queryTokens.Length == 0) return new List<TweakSearchMatch>();

            List<TweakSearchMatch> matches = new List<TweakSearchMatch>();
            foreach (TweakSearchEntry entry in _tweakSearchEntries)
            {
                if (!IsTweakSearchEntryAvailable(entry)) continue;

                int score = ScoreTweakSearchEntry(entry, normalizedQuery, queryTokens);
                if (score > 0)
                    matches.Add(new TweakSearchMatch { Entry = entry, Score = score });
            }

            return matches
                .OrderByDescending(match => match.Score)
                .ThenBy(match => match.Entry.Name, StringComparer.CurrentCultureIgnoreCase)
                .Take(TweakSearchMaximumResults)
                .ToList();
        }

        void RebuildTweakSearchIndex()
        {
            _tweakSearchEntries = GetTweakSearchEntries();
            _tweakSearchExactIndex.Clear();

            foreach (TweakSearchEntry entry in _tweakSearchEntries)
            {
                entry.NormalizedName = NormalizeTweakSearchText(entry.Name);
                entry.NormalizedDescription = NormalizeTweakSearchText(entry.Description);
                entry.NormalizedCategory = NormalizeTweakSearchText(entry.Category);
                entry.NormalizedControlName = NormalizeTweakSearchText(entry.ControlName);
                entry.NormalizedAliases = (entry.Aliases ?? new string[0])
                    .Select(NormalizeTweakSearchText)
                    .Where(value => value.Length > 0)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();

                entry.NameWords = TokenizeTweakSearchText(entry.NormalizedName);
                entry.AliasWords = entry.NormalizedAliases
                    .SelectMany(TokenizeTweakSearchText)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                entry.DescriptionWords = TokenizeTweakSearchText(entry.NormalizedDescription);
                entry.CategoryWords = TokenizeTweakSearchText(entry.NormalizedCategory);

                AddTweakSearchExactMatch(entry.NormalizedName, entry, 1000);
                AddTweakSearchExactMatch(entry.NormalizedControlName, entry, 850);
                foreach (string alias in entry.NormalizedAliases)
                    AddTweakSearchExactMatch(alias, entry, 900);
            }
        }

        void AddTweakSearchExactMatch(string phrase, TweakSearchEntry entry, int score)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return;

            List<TweakSearchMatch> matches;
            if (!_tweakSearchExactIndex.TryGetValue(phrase, out matches))
            {
                matches = new List<TweakSearchMatch>();
                _tweakSearchExactIndex.Add(phrase, matches);
            }

            TweakSearchMatch existing = matches.FirstOrDefault(match => ReferenceEquals(match.Entry.Toggle, entry.Toggle));
            if (existing != null)
            {
                if (score > existing.Score) existing.Score = score;
                return;
            }

            matches.Add(new TweakSearchMatch { Entry = entry, Score = score });
        }

        static string[] TokenizeTweakSearchText(string normalizedText)
        {
            return string.IsNullOrWhiteSpace(normalizedText)
                ? new string[0]
                : normalizedText.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }

        bool IsTweakSearchEntryAvailable(TweakSearchEntry entry)
        {
            return entry != null && entry.Toggle != null && !entry.Toggle.IsDisposed &&
                entry.Page != null && !entry.Page.IsDisposed && tabCollection.TabPages.Contains(entry.Page) &&
                ReferenceEquals(FindContainingTab(entry.Toggle), entry.Page) &&
                IsTweakSearchControlAvailable(entry.Toggle);
        }

        List<TweakSearchEntry> GetTweakSearchEntries()
        {
            List<TweakSearchEntry> entries = new List<TweakSearchEntry>();
            foreach (ToggleCard toggle in EnumerateControls<ToggleCard>(tabCollection))
            {
                if (toggle == null || toggle.IsDisposed ||
                    string.Equals(toggle.Name, "hwDetailed", StringComparison.OrdinalIgnoreCase) ||
                    IsExcludedTweakSearchPage(toggle)) continue;

                TabPage page = FindContainingTab(toggle);
                if (page == null || !tabCollection.TabPages.Contains(page)) continue;

                string[] aliases;
                if (!TweakSearchAliases.TryGetValue(toggle.Name ?? string.Empty, out aliases))
                    aliases = new string[0];

                entries.Add(new TweakSearchEntry
                {
                    Toggle = toggle,
                    Page = page,
                    Name = toggle.LabelText ?? string.Empty,
                    Description = toggle.Description ?? string.Empty,
                    Category = page.Text ?? string.Empty,
                    ControlName = SplitTweakSearchIdentifier(toggle.Name),
                    Aliases = aliases
                });
            }
            return entries;
        }

        static bool IsExcludedTweakSearchPage(Control control)
        {
            TabPage page = FindContainingTab(control);
            if (page == null) return true;

            string name = page.Name ?? string.Empty;
            return string.Equals(name, "profilesTab", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "activityTab", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsTweakSearchControlAvailable(Control control)
        {
            TabPage page = FindContainingTab(control);
            if (page == null) return false;

            // Check each control's own Visible flag. Control.Visible alone also reflects a
            // hidden parent TabPage, which would incorrectly hide every non-selected result.
            // This also respects hidden compatibility sections and controls hidden by /unsafe.
            for (Control current = control; current != null && current != page; current = current.Parent)
            {
                if (!LayoutUtil.IsShown(current)) return false;
            }

            return true;
        }

        static int ScoreTweakSearchEntry(TweakSearchEntry entry, string normalizedQuery, string[] queryTokens)
        {
            int score = 0;
            foreach (string token in queryTokens)
            {
                int best = 0;
                best = Math.Max(best, BestTokenScore(token, entry.NameWords, 100));
                best = Math.Max(best, BestTokenScore(token, entry.AliasWords, 90));
                best = Math.Max(best, BestTokenScore(token, entry.DescriptionWords, 62));
                best = Math.Max(best, BestTokenScore(token, entry.CategoryWords, 38));
                if (best == 0) return 0;
                score += best;
            }

            if (entry.NormalizedName.IndexOf(normalizedQuery, StringComparison.Ordinal) >= 0) score += 180;
            else if (entry.NormalizedDescription.IndexOf(normalizedQuery, StringComparison.Ordinal) >= 0) score += 75;

            foreach (string alias in entry.NormalizedAliases)
            {
                if (alias.IndexOf(normalizedQuery, StringComparison.Ordinal) >= 0)
                {
                    score += 140;
                    break;
                }
            }

            return score;
        }

        static int BestTokenScore(string queryToken, string[] words, int fieldWeight)
        {
            int best = 0;
            if (words == null) return best;

            foreach (string word in words)
            {
                int tokenScore = 0;
                if (word == queryToken) tokenScore = 100;
                else if (queryToken.Length >= 2 && word.StartsWith(queryToken, StringComparison.Ordinal)) tokenScore = 84;
                else if (queryToken.Length >= 3 && word.Contains(queryToken)) tokenScore = 68;
                else if (queryToken.Length >= 3 && word.Length >= 3 && queryToken.StartsWith(word, StringComparison.Ordinal)) tokenScore = 54;
                else if (queryToken.Length >= 5 && word.Length >= 5)
                {
                    int maxDistance = queryToken.Length >= 7 ? 2 : 1;
                    int distance = GetTweakSearchEditDistance(queryToken, word, maxDistance);
                    if (distance == 1) tokenScore = 48;
                    else if (maxDistance >= 2 && distance == 2) tokenScore = 28;
                }

                best = Math.Max(best, tokenScore * fieldWeight / 100);
            }
            return best;
        }

        static string NormalizeTweakSearchText(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;

            string decomposed = value.Normalize(NormalizationForm.FormD);
            StringBuilder result = new StringBuilder(decomposed.Length);
            bool separator = true;
            foreach (char character in decomposed)
            {
                UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(character);
                if (category == UnicodeCategory.NonSpacingMark || category == UnicodeCategory.SpacingCombiningMark ||
                    category == UnicodeCategory.EnclosingMark) continue;

                if (char.IsLetterOrDigit(character))
                {
                    if (separator && result.Length > 0) result.Append(' ');
                    result.Append(char.ToLowerInvariant(character));
                    separator = false;
                }
                else
                {
                    separator = true;
                }
            }
            return result.ToString().Trim();
        }

        static string SplitTweakSearchIdentifier(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            StringBuilder result = new StringBuilder(value.Length + 8);
            for (int i = 0; i < value.Length; i++)
            {
                char current = value[i];
                if (i > 0 && char.IsUpper(current) &&
                    (char.IsLower(value[i - 1]) || char.IsDigit(value[i - 1])))
                    result.Append(' ');
                result.Append(current);
            }
            return result.ToString();
        }

        static int GetTweakSearchEditDistance(string left, string right, int maximumDistance)
        {
            if (Math.Abs(left.Length - right.Length) > maximumDistance) return maximumDistance + 1;
            if (left == right) return 0;

            int[] previous = new int[right.Length + 1];
            int[] current = new int[right.Length + 1];
            for (int j = 0; j <= right.Length; j++) previous[j] = j;

            for (int i = 1; i <= left.Length; i++)
            {
                current[0] = i;
                int rowMinimum = current[0];
                for (int j = 1; j <= right.Length; j++)
                {
                    int cost = left[i - 1] == right[j - 1] ? 0 : 1;
                    current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
                    rowMinimum = Math.Min(rowMinimum, current[j]);
                }
                if (rowMinimum > maximumDistance) return maximumDistance + 1;

                int[] swap = previous;
                previous = current;
                current = swap;
            }

            return previous[right.Length];
        }

        void TweakSearchResult_Click(object sender, EventArgs e)
        {
            FluentButton button = sender as FluentButton;
            TweakSearchEntry entry = button == null ? null : button.Tag as TweakSearchEntry;
            if (entry == null || entry.Toggle == null || entry.Toggle.IsDisposed || entry.Page == null ||
                !tabCollection.TabPages.Contains(entry.Page) ||
                !ReferenceEquals(FindContainingTab(entry.Toggle), entry.Page) ||
                !IsTweakSearchControlAvailable(entry.Toggle)) return;

            _tweakSearchTimer.Stop();
            HideTweakSearchResults();
            _tweakSearchBox.Clear();
            tabCollection.SelectedTab = entry.Page;

            try
            {
                BeginInvoke((MethodInvoker)(() =>
                {
                    if (IsDisposed || entry.Toggle.IsDisposed || entry.Page.IsDisposed) return;

                    for (Control current = entry.Toggle.Parent; current != null && current != entry.Page; current = current.Parent)
                    {
                        ScrollableControl scrollable = current as ScrollableControl;
                        if (scrollable != null && scrollable.AutoScroll)
                            scrollable.ScrollControlIntoView(entry.Toggle);
                    }

                    entry.Toggle.HighlightForSearch();
                    entry.Toggle.FocusToggle();
                }));
            }
            catch (InvalidOperationException) { }
        }

        void TweakSearchResult_KeyDown(object sender, KeyEventArgs e)
        {
            FluentButton current = sender as FluentButton;
            int index = current == null ? -1 : _tweakSearchResultButtons.IndexOf(current);
            if (index < 0) return;

            if (e.KeyCode == Keys.Enter)
            {
                current.PerformClick();
                e.SuppressKeyPress = true;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Down && index + 1 < _tweakSearchResultButtons.Count)
            {
                _tweakSearchResultButtons[index + 1].Focus();
                e.SuppressKeyPress = true;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Up)
            {
                if (index == 0) _tweakSearchBox.Focus();
                else _tweakSearchResultButtons[index - 1].Focus();
                e.SuppressKeyPress = true;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                _tweakSearchBox.Focus();
                _tweakSearchBox.Clear();
                HideTweakSearchResults();
                e.SuppressKeyPress = true;
                e.Handled = true;
            }
        }

        void HideTweakSearchResults()
        {
            if (_tweakSearchPopup != null) _tweakSearchPopup.Visible = false;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((keyData & Keys.KeyCode) == Keys.F && (keyData & Keys.Control) == Keys.Control &&
                (keyData & (Keys.Alt | Keys.Shift)) == Keys.None && _tweakSearchBox != null)
            {
                _tweakSearchBox.Focus();
                _tweakSearchBox.SelectAll();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}

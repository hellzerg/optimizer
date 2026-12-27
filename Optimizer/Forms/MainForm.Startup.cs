using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Optimizer {
    /// <summary>
    /// Slow startup work (WMI, feed and update downloads) runs off the UI thread so the window
    /// can appear immediately; results are applied on the UI thread exactly as before.
    /// </summary>
    public sealed partial class MainForm {
        sealed class HardwareSnapshot {
            internal List<CPU> CPUs = new List<CPU>();
            internal List<RAM> RAM = new List<RAM>();
            internal VirtualMemory VM;
            internal List<GPU> GPUs = new List<GPU>();
            internal List<Motherboard> Motherboards = new List<Motherboard>();
            internal List<Disk> Disks = new List<Disk>();
            internal List<Volume> Volumes = new List<Volume>();
            internal List<Volume> Opticals = new List<Volume>();
            internal List<Volume> Removables = new List<Volume>();
            internal List<NetworkDevice> PhysicalAdapters = new List<NetworkDevice>();
            internal List<NetworkDevice> VirtualAdapters = new List<NetworkDevice>();
            internal List<AudioDevice> Audio = new List<AudioDevice>();
            internal List<Keyboard> Keyboards = new List<Keyboard>();
            internal List<PointingDevice> PointingDevices = new List<PointingDevice>();

            static T Safe<T>(Func<T> query, T fallback, string what) where T : class
            {
                try { return query() ?? fallback; }
                catch (Exception ex)
                {
                    Logger.LogError("MainForm.HardwareSnapshot." + what, ex.Message, ex.StackTrace);
                    return fallback;
                }
            }

            static void Safe(Action query, string what)
            {
                try { query(); }
                catch (Exception ex) { Logger.LogError("MainForm.HardwareSnapshot." + what, ex.Message, ex.StackTrace); }
            }

            internal static HardwareSnapshot Capture()
            {
                HardwareSnapshot hw = new HardwareSnapshot();
                hw.CPUs = Safe(IndiciumHelper.GetCPUs, hw.CPUs, "CPUs");
                hw.RAM = Safe(IndiciumHelper.GetRAM, hw.RAM, "RAM");
                hw.VM = Safe(IndiciumHelper.GetVM, null, "VM");
                hw.GPUs = Safe(IndiciumHelper.GetGPUs, hw.GPUs, "GPUs");
                hw.Motherboards = Safe(IndiciumHelper.GetMotherboards, hw.Motherboards, "Motherboards");
                hw.Disks = Safe(IndiciumHelper.GetDisks, hw.Disks, "Disks");
                Safe(IndiciumHelper.GetVolumes, "Volumes");
                hw.Volumes = Safe(() => new List<Volume>(IndiciumHelper.Volumes ?? new List<Volume>()), hw.Volumes, "VolumeSnapshot");
                hw.Opticals = Safe(() => new List<Volume>(IndiciumHelper.Opticals ?? new List<Volume>()), hw.Opticals, "OpticalSnapshot");
                hw.Removables = Safe(() => new List<Volume>(IndiciumHelper.Removables ?? new List<Volume>()), hw.Removables, "RemovableSnapshot");

                Safe(IndiciumHelper.GetNetworkAdapters, "NetworkAdapters");
                hw.PhysicalAdapters = Safe(() => new List<NetworkDevice>(IndiciumHelper.PhysicalAdapters ?? new List<NetworkDevice>()), hw.PhysicalAdapters, "PhysicalAdapterSnapshot");
                hw.VirtualAdapters = Safe(() => new List<NetworkDevice>(IndiciumHelper.VirtualAdapters ?? new List<NetworkDevice>()), hw.VirtualAdapters, "VirtualAdapterSnapshot");

                hw.Audio = Safe(IndiciumHelper.GetAudioDevices, hw.Audio, "Audio");

                Safe(IndiciumHelper.GetPeripherals, "Peripherals");
                hw.Keyboards = Safe(() => new List<Keyboard>(IndiciumHelper.Keyboards ?? new List<Keyboard>()), hw.Keyboards, "KeyboardSnapshot");
                hw.PointingDevices = Safe(() => new List<PointingDevice>(IndiciumHelper.PointingDevices ?? new List<PointingDevice>()), hw.PointingDevices, "PointingDeviceSnapshot");
                return hw;
            }
        }

        SynchronizationContext _uiContext;

        void CaptureUi()
        {
            if (_uiContext == null) _uiContext = SynchronizationContext.Current;
        }

        /// <summary>Posts to the UI thread; unlike BeginInvoke this also works before the window handle exists.</summary>
        void OnUi(Action a)
        {
            SynchronizationContext ctx = _uiContext;
            if (ctx == null) { UI(a); return; }
            ctx.Post(_ => { if (!IsDisposed) a(); }, null);
        }

        Panel _hwLoading;
        FluentLabel _hwLoadingText;
        BusyBar _hwBusy;

        void LoadHardwareSpecsAsync()
        {
            CaptureUi();
            ShowHardwareLoading(true);
            Task.Run(() => HardwareSnapshot.Capture()).ContinueWith(t =>
            {
                HardwareSnapshot hw = t.Status == TaskStatus.RanToCompletion ? t.Result : new HardwareSnapshot();
                OnUi(() =>
                {
                    try
                    {
                        BuildHardwareCards(hw);
                    }
                    catch (Exception ex)
                    {
                        Logger.LogError("MainForm.BuildHardwareCards", ex.Message, ex.StackTrace);
                    }
                    finally
                    {
                        ShowHardwareLoading(false);
                    }
                });
            }, TaskScheduler.Default);
        }

        void ShowHardwareLoading(bool loading)
        {
            if (_hwLoading == null && loading)
            {
                _hwLoading = new Panel { Dock = DockStyle.Fill };
                _hwLoadingText = new FluentLabel(Typography.Get(11f, Typography.Weight.Semibold), LabelTone.Secondary)
                {
                    AutoSize = false,
                    TextAlign = ContentAlignment.MiddleCenter
                };
                _hwBusy = new BusyBar();
                _hwLoading.Controls.Add(_hwLoadingText);
                _hwLoading.Controls.Add(_hwBusy);
                _hwLoading.Layout += (s, e) =>
                {
                    int w = Math.Min(_hwLoading.ClientSize.Width - Draw.SI(32), Draw.SI(320));
                    int x = (_hwLoading.ClientSize.Width - w) / 2;
                    int y = Math.Max(Draw.SI(24), _hwLoading.ClientSize.Height / 3);
                    Place(_hwLoadingText, x, y, w, Draw.SI(28));
                    Place(_hwBusy, x, y + Draw.SI(36), w, Draw.SI(3));
                };
                panel12.Controls.Add(_hwLoading);
                _hwLoading.BringToFront();
                ThemeManager.Apply(_hwLoading);
            }
            if (_hwLoadingText != null) _hwLoadingText.Text = T("hwLoading", "Inspecting hardware…");

            if (specsTree != null) specsTree.Visible = false;
            if (_hardwareHost != null) _hardwareHost.Visible = !loading;
            btnCopyHW.Enabled = !loading;
            btnSaveHW.Enabled = !loading;

            if (_hwLoading == null) return;
            _hwLoading.Visible = loading;
            _hwBusy.Running = loading;
            if (!loading)
            {
                panel12.Controls.Remove(_hwLoading);
                _hwLoading.Dispose();
                _hwLoading = null;
                _hwLoadingText = null;
                _hwBusy = null;
            }
        }

        bool _appsLoading;
        bool _appsFeedAvailable;
        FluentLabel _appsLoadingText;
        BusyBar _appsBusy;

        /// <summary>Downloads the online feed in the background, falling back to the embedded copy.</summary>
        void GetFeedAsync()
        {
            if (_appsLoading || _appsDownloading) return;
            CaptureUi();
            SetAppsLoading(true);

            Task.Run(() =>
            {
                try
                {
                    using (WebClient client = new FeedWebClient { Encoding = Encoding.UTF8 })
                    {
                        client.Headers.Add("Cache-Control", "no-cache");
                        byte[] images = client.DownloadData(_feedImages);
                        string feed = client.DownloadString(_feedLink);
                        return Tuple.Create(feed, images);
                    }
                }
                catch (Exception ex)
                {
                    Logger.LogError("MainForm.GetFeed", ex.ToString(), string.Empty);
                    return null;
                }
            }).ContinueWith(t =>
            {
                Tuple<string, byte[]> online = t.Status == TaskStatus.RanToCompletion ? t.Result : null;
                OnUi(() =>
                {
                    try
                    {
                        ApplyFeed(online);
                    }
                    finally
                    {
                        SetAppsLoading(false);
                    }
                });
            }, TaskScheduler.Default);
        }

        void ApplyFeed(Tuple<string, byte[]> online)
        {
            if (online != null)
            {
                try
                {
                    using (ZipArchive zip = new ZipArchive(new MemoryStream(online.Item2)))
                    {
                        PopulateFeed(online.Item1, name =>
                        {
                            ZipArchiveEntry entry = zip.Entries.FirstOrDefault(ifn => string.Equals(ifn.Name, name, StringComparison.OrdinalIgnoreCase));
                            return entry != null ? entry.Open() : null;
                        });
                    }
                    return;
                }
                catch (Exception ex)
                {
                    Logger.LogError("MainForm.GetFeed", ex.ToString(), string.Empty);
                }
            }

            PopulateEmbeddedFeed();
        }

        void UpdateAppsOperationButtons()
        {
            bool busy = _appsLoading || _appsDownloading;
            btnGetFeed.Enabled = !busy;
            btnDownloadApps.Enabled = !busy && _appsFeedAvailable;
        }

        void SetAppsLoading(bool loading)
        {
            _appsLoading = loading;
            UpdateAppsOperationButtons();

            if (_appsHost == null) return;
            if (_appsLoadingText == null)
            {
                _appsLoadingText = NewLabel(_appsHost, 11f, Typography.Weight.Semibold, LabelTone.Secondary);
                _appsLoadingText.TextAlign = ContentAlignment.MiddleCenter;
                _appsBusy = new BusyBar();
                _appsHost.Controls.Add(_appsBusy);
            }
            _appsLoadingText.Text = T("appsLoading", "Loading apps…");
            _appsBusy.Running = loading;
            LayoutAppsCards();
        }

        /// <summary>Places the loading state; returns true while the placeholder replaces the error message.</summary>
        bool LayoutAppsLoading(bool anyTiles, int hostW, int hostH)
        {
            if (_appsLoadingText == null) return false;
            bool show = _appsLoading && !anyTiles;
            _appsLoadingText.Visible = show;
            _appsBusy.Visible = show;
            if (!show) return false;

            int w = Math.Min(hostW - Draw.SI(32), Draw.SI(320));
            int x = (hostW - w) / 2;
            int y = Math.Max(Draw.SI(24), Math.Min(hostH / 3, Draw.SI(160)));
            Place(_appsLoadingText, x, y, w, Draw.SI(28));
            Place(_appsBusy, x, y + Draw.SI(36), w, Draw.SI(3));
            return true;
        }

        /// <summary>Silent launch-time update check; same outcomes as <see cref="CheckForUpdate"/> with silentCheck.</summary>
        void CheckForUpdateOnLaunchAsync()
        {
            CaptureUi();
            Task.Run(() =>
            {
                // Test HTTPS directly. ICMP may be blocked even when GitHub is reachable.
                using (WebClient client = new UpdateWebClient { Encoding = Encoding.UTF8 })
                {
                    return client.DownloadString(_latestVersionLink).Trim();
                }
            }).ContinueWith(t =>
            {
                OnUi(() =>
                {
                    if (t.IsFaulted)
                    {
                        Exception ex = t.Exception.GetBaseException();
                        WebException webException = ex as WebException;
                        string message = webException == null
                            ? ex.ToString()
                            : GetWebExceptionMessage("Could not check for updates", webException, _latestVersionLink);
                        Logger.LogError("MainForm.CheckForUpdate", message, ex.StackTrace);
                        return;
                    }
                    string latestVersion = t.Result;
                    if (string.IsNullOrWhiteSpace(latestVersion)) return;

                    Version latest;
                    if (!TryParseReleaseVersion(latestVersion, out latest))
                    {
                        Logger.LogError("MainForm.CheckForUpdate", "The update service returned an invalid version number. Value: " + latestVersion, string.Empty);
                        return;
                    }

                    if (latest.CompareTo(GetCurrentReleaseVersion()) > 0)
                    {
                        SetUpdateAvailableIndicatorVisible(true);
                    }
                });
            }, TaskScheduler.Default);
        }
    }
}

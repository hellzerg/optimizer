using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Optimizer {
    public sealed partial class MainForm {
        static readonly Color[] CleanTints =
        {
            Color.FromArgb(0, 120, 212), Color.FromArgb(232, 17, 35), Color.FromArgb(255, 140, 0),
            Color.FromArgb(0, 153, 188), Color.FromArgb(16, 124, 16), Color.FromArgb(251, 84, 43),
            Color.FromArgb(136, 23, 152), Color.FromArgb(0, 99, 177), Color.FromArgb(122, 117, 116)
        };

        System.Windows.Forms.Timer _cleanCheckTimer;
        int[] _cleanItemCat = new int[0];
        long[] _cleanItemSize = new long[0];
        string[] _cleanCatNames = new string[0];
        int _cleanPreviewFailureCount;
        bool _cleanBusy, _cleanBulk;

        string[] CleanCategoryNames()
        {
            return new[] { checkTemp.Text, checkMiniDumps.Text, checkErrorReports.Text, label4.Text, label5.Text, label7.Text, label9.Text, label6.Text, T("cleanerOther", "Other") };
        }

        static int ClassifyCleanPath(string path)
        {
            string p = path.Replace('/', '\\');
            if (p.IndexOf("\\Google\\Chrome\\", StringComparison.OrdinalIgnoreCase) >= 0) return 3;
            if (p.IndexOf("\\Mozilla\\Firefox\\", StringComparison.OrdinalIgnoreCase) >= 0) return 4;
            if (p.IndexOf("\\Microsoft\\Edge\\", StringComparison.OrdinalIgnoreCase) >= 0) return 5;
            if (p.IndexOf("\\BraveSoftware\\", StringComparison.OrdinalIgnoreCase) >= 0) return 6;
            if (p.IndexOf("\\INetCache\\", StringComparison.OrdinalIgnoreCase) >= 0 || p.IndexOf("\\WebCache", StringComparison.OrdinalIgnoreCase) >= 0) return 7;
            if (p.IndexOf("\\WER\\", StringComparison.OrdinalIgnoreCase) >= 0) return 2;
            if (p.IndexOf("\\Minidump", StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            if (p.StartsWith(CleanHelper.TempFolder, StringComparison.OrdinalIgnoreCase)) return 0;
            return 8;
        }

        void SetCleanBusy(bool busy, string status)
        {
            _cleanBusy = busy;
            _cleanBusyBar.Running = busy;
            foreach (Control c in new Control[] { _cleanCatHost, analyzeDriveB, cleanDriveB, btnWinClean, checkSelectAll, listCleanPreview, _cleanBreakdown })
                c.Enabled = !busy;
            if (status != null)
            {
                _cleanStatus.Tone = LabelTone.Secondary;
                _cleanStatus.Text = status;
            }
        }

        void ResetCleanPreview()
        {
            CleanHelper.ResetPreviewState();
            listCleanPreview.Items.Clear();
            _cleanItemCat = new int[0];
            _cleanItemSize = new long[0];
            _cleanPreviewFailureCount = 0;
            _cleanBreakdown.SetRows(null);
        }

        void AnalyzeCleanerAsync(Action then = null)
        {
            if (_cleanBusy) return;
            ResetCleanPreview();
            SetCleanBusy(true, T("cleanerAnalyzing", "Analyzing selected locations…"));
            UpdateCleanSelection();
            LayoutCleanerTab();

            bool temp = checkTemp.Checked, dumps = checkMiniDumps.Checked, wer = checkErrorReports.Checked, ie = IECache.Checked;
            bool[] chrome = { chromeCache.Checked, chromeCookies.Checked, chromeHistory.Checked, chromeSession.Checked, chromePws.Checked };
            bool[] fox = { firefoxCache.Checked, firefoxCookies.Checked, firefoxHistory.Checked };
            bool[] edge = { edgeCache.Checked, edgeCookies.Checked, edgeHistory.Checked, edgeSession.Checked };
            bool[] brave = { braveCache.Checked, braveCookies.Checked, braveHistory.Checked, braveSession.Checked, bravePasswords.Checked };
            _cleanCatNames = CleanCategoryNames();

            Task.Run(() =>
            {
                string[] items;
                int[] cats;
                long[] sizes;
                int previewFailureCount;
                string[] previewFailureDetails;
                BreakdownRow[] breakdownRows;

                try
                {
                    lock (CleanHelper.SyncRoot)
                    {
                        CleanHelper.ResetPreviewState();
                        if (temp) CleanHelper.TryPreview("Temporary files", () => CleanHelper.PreviewTemp());
                        if (dumps) CleanHelper.TryPreview("Minidumps", () => CleanHelper.PreviewMinidumps());
                        if (wer) CleanHelper.TryPreview("Windows error reports", () => CleanHelper.PreviewErrorReports());
                        CleanHelper.TryPreview("Google Chrome", () => CleanHelper.PreviewChromeClean(chrome[0], chrome[1], chrome[2], chrome[3], chrome[4]));
                        CleanHelper.TryPreview("Mozilla Firefox", () => CleanHelper.PreviewFireFoxClean(fox[0], fox[1], fox[2]));
                        CleanHelper.TryPreview("Microsoft Edge", () => CleanHelper.PreviewEdgeClean(edge[0], edge[1], edge[2], edge[3]));
                        CleanHelper.TryPreview("Brave", () => CleanHelper.PreviewBraveClean(brave[0], brave[1], brave[2], brave[3], brave[4]));
                        if (ie) CleanHelper.TryPreview("Internet Explorer cache", () => CleanHelper.PreviewInternetExplorerCache());

                        items = CleanHelper.PreviewCleanList
                            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                            .ToArray();

                        cats = new int[items.Length];
                        sizes = new long[items.Length];
                        for (int i = 0; i < items.Length; i++)
                        {
                            cats[i] = ClassifyCleanPath(items[i]);
                            try
                            {
                                FileAttributes attributes = File.GetAttributes(items[i]);
                                if ((attributes & FileAttributes.Directory) == 0)
                                {
                                    sizes[i] = new FileInfo(items[i]).Length;
                                }
                            }
                            catch (FileNotFoundException) { }
                            catch (DirectoryNotFoundException) { }
                            catch (Exception ex)
                            {
                                CleanHelper.RecordPreviewFailure(items[i], ex);
                            }
                        }

                        previewFailureCount = CleanHelper.PreviewFailureCount;
                        previewFailureDetails = CleanHelper.GetPreviewFailureDetails();
                        CleanHelper.ResetPreviewState();
                    }

                    // Aggregate category totals once off the UI thread, rather than rescanning the
                    // complete file list for every category while the UI thread is rendering it.
                    int[] categoryCounts = new int[_cleanCatNames.Length];
                    long[] categoryBytes = new long[_cleanCatNames.Length];
                    for (int i = 0; i < cats.Length; i++)
                    {
                        int category = cats[i];
                        if (category < 0 || category >= categoryCounts.Length) continue;
                        categoryCounts[category]++;
                        categoryBytes[category] += sizes[i];
                    }

                    List<BreakdownRow> rows = new List<BreakdownRow>();
                    for (int category = 0; category < categoryCounts.Length; category++)
                    {
                        if (categoryCounts[category] == 0) continue;
                        rows.Add(new BreakdownRow
                        {
                            Name = _cleanCatNames[category],
                            Items = categoryCounts[category],
                            Bytes = categoryBytes[category],
                            State = CheckState.Checked,
                            Tint = CleanTints[category]
                        });
                    }
                    breakdownRows = rows.ToArray();
                }
                catch (Exception ex)
                {
                    Logger.LogError("MainForm.AnalyzeCleaner", ex.Message, ex.StackTrace);
                    CleanHelper.ResetPreviewState();
                    UI(() =>
                    {
                        SetCleanBusy(false, T("cleanerPreviewFailed", "Could not complete the preview. See Optimizer.log for details."));
                        _cleanStatus.Tone = LabelTone.Danger;
                        UpdateCleanSelection();
                        LayoutCleanerTab();
                    });
                    return;
                }

                foreach (string detail in previewFailureDetails)
                {
                    Logger.LogError("MainForm.AnalyzeCleaner", detail, string.Empty);
                }
                if (previewFailureCount > previewFailureDetails.Length)
                {
                    Logger.LogError("MainForm.AnalyzeCleaner", string.Format("Additional preview failures not shown: {0}.", previewFailureCount - previewFailureDetails.Length), string.Empty);
                }

                UI(() =>
                {
                    _cleanItemCat = cats;
                    _cleanItemSize = sizes;
                    _cleanPreviewFailureCount = previewFailureCount;
                    _cleanBulk = true;
                    listCleanPreview.BeginUpdate();
                    try
                    {
                        listCleanPreview.Items.AddRange(items);
                        for (int i = 0; i < items.Length; i++) listCleanPreview.SetItemChecked(i, true);
                    }
                    finally
                    {
                        listCleanPreview.EndUpdate();
                        _cleanBulk = false;
                    }

                    _cleanBreakdown.SetRows(breakdownRows);

                    string status = previewFailureCount > 0
                        ? string.Format(T("cleanerPreviewIncomplete", "Preview incomplete: found {0} item(s), but couldn't inspect {1} location(s)."), items.Length, previewFailureCount)
                        : items.Length == 0
                            ? T("cleanerNothing", "Nothing to clean in the selected locations.")
                            : string.Format(T("cleanerFound", "{0} items found in {1} categories"), items.Length, _cleanBreakdown.Rows.Count);

                    SetCleanBusy(false, status);
                    if (previewFailureCount > 0)
                    {
                        _cleanStatus.Tone = items.Length == 0 ? LabelTone.Danger : LabelTone.Accent;
                    }
                    UpdateCleanSelection();
                    LayoutCleanerTab();

                    // Never auto-delete from an incomplete preview. Let the user inspect it and
                    // explicitly press Clean after the partial result is displayed.
                    if (previewFailureCount == 0) then?.Invoke();
                });
            });
        }

        void CleanSelectedAsync()
        {
            if (_cleanBusy) return;
            if (listCleanPreview.Items.Count == 0 && !checkBin.Checked)
            {
                AnalyzeCleanerAsync(() => { if (listCleanPreview.Items.Count > 0) CleanSelectedAsync(); });
                return;
            }

            List<int> idx = listCleanPreview.CheckedIndices.Cast<int>().ToList();
            if (idx.Count == 0 && !checkBin.Checked)
            {
                _cleanStatus.Tone = LabelTone.Secondary;
                _cleanStatus.Text = T("cleanerNothingSelected", "No items selected. Select items to clean or enable Recycle Bin cleanup.");
                return;
            }

            int previewFailureCount = _cleanPreviewFailureCount;
            if (idx.Count > 0)
            {
                long total = idx.Sum(i => i < _cleanItemSize.Length ? _cleanItemSize[i] : 0);
                string msg = string.Format(T("cleanerConfirm", "Permanently delete {0} selected items ({1})?"), idx.Count, ByteSize.FromBytes(total));
                if (FluentMessageBox.Show(this, msg, cleanDriveB.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }

            // Keep path inspection and deletion ordering off the UI thread; CleanHelper orders
            // files and deepest directories consistently for both UI and silent cleanup.
            string[] targets = idx.Select(i => listCleanPreview.Items[i].ToString()).ToArray();
            Dictionary<string, long> sizeOf = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < idx.Count; i++)
            {
                int itemIndex = idx[i];
                sizeOf[listCleanPreview.Items[itemIndex].ToString()] = itemIndex < _cleanItemSize.Length ? _cleanItemSize[itemIndex] : 0;
            }
            bool bin = checkBin.Checked;

            SetCleanBusy(true, T("cleanerCleaning", "Cleaning…"));
            Thread worker = new Thread(() =>
            {
                CleanHelper.CleanOperationResult result = new CleanHelper.CleanOperationResult();
                Exception recycleBinError = null;
                try
                {
                    if (bin)
                    {
                        try { CleanHelper.EmptyRecycleBin(); }
                        catch (Exception ex)
                        {
                            recycleBinError = ex;
                            Logger.LogError("MainForm.CleanSelected.RecycleBin", ex.Message, ex.StackTrace);
                        }
                    }

                    result = CleanHelper.Clean(targets);
                }
                catch (Exception ex)
                {
                    Logger.LogError("MainForm.CleanSelected", ex.Message, ex.StackTrace);
                    result.AddFailure(ex.Message);
                }

                long freed = 0;
                foreach (string deletedPath in result.DeletedPaths)
                {
                    long size;
                    if (sizeOf.TryGetValue(deletedPath, out size)) freed += size;
                }

                UI(() =>
                {
                    ResetCleanPreview();
                    SetCleanBusy(false, null);

                    int deletedCount = result.DeletedPaths.Count;
                    int failedCount = result.FailureCount;
                    string status;
                    if (failedCount == 0 && recycleBinError == null)
                    {
                        _cleanStatus.Tone = previewFailureCount > 0 ? LabelTone.Accent : LabelTone.Success;
                        if (deletedCount == 0 && bin)
                        {
                            status = T("cleanerRecycleBinCompleted", "Recycle Bin emptied; its reclaimed space isn't included in the estimate.");
                        }
                        else if (deletedCount == 0 && result.AlreadyMissing > 0)
                        {
                            status = T("cleanerNothing", "Nothing to clean in the selected locations.");
                        }
                        else
                        {
                            status = string.Format(T("cleanerFreed", "Done. Estimated space reclaimed: {0}"), ByteSize.FromBytes(freed));
                            if (bin)
                            {
                                status += " " + T("cleanerRecycleBinCompleted", "Recycle Bin emptied; its reclaimed space isn't included in the estimate.");
                            }
                        }
                    }
                    else if (failedCount > 0)
                    {
                        _cleanStatus.Tone = LabelTone.Danger;
                        status = deletedCount > 0
                            ? string.Format(T("cleanerCleanupPartial", "Partially completed: removed {0} item(s), estimated space reclaimed {1}; {2} item(s) couldn't be removed."), deletedCount, ByteSize.FromBytes(freed), failedCount)
                            : string.Format(T("cleanerCleanupFailed", "Cleanup failed: {0} item(s) couldn't be removed."), failedCount);
                        if (recycleBinError != null)
                        {
                            status += " " + T("cleanerRecycleBinFailed", "The Recycle Bin couldn't be emptied.");
                        }
                        else if (bin)
                        {
                            status += " " + T("cleanerRecycleBinCompleted", "Recycle Bin emptied; its reclaimed space isn't included in the estimate.");
                        }
                    }
                    else
                    {
                        _cleanStatus.Tone = LabelTone.Danger;
                        status = deletedCount > 0
                            ? string.Format(T("cleanerFreed", "Done. Estimated space reclaimed: {0}"), ByteSize.FromBytes(freed)) + " " + T("cleanerRecycleBinFailed", "The Recycle Bin couldn't be emptied.")
                            : T("cleanerRecycleBinFailed", "The Recycle Bin couldn't be emptied.");
                    }

                    if (previewFailureCount > 0)
                    {
                        status += " " + string.Format(
                            T("cleanerCleanupPreviewIncomplete", "{0} location(s) could not be inspected, so some files may remain."),
                            previewFailureCount);
                        if (failedCount == 0 && recycleBinError == null) _cleanStatus.Tone = LabelTone.Accent;
                    }

                    _cleanStatus.Text = status;
                    UpdateCleanSelection();
                    LayoutCleanerTab();
                });
            });
            worker.IsBackground = true;
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        void listCleanPreview_ItemCheckModern(object sender, ItemCheckEventArgs e)
        {
            if (_cleanBulk) return;
            _cleanCheckTimer.Stop();
            _cleanCheckTimer.Start();
        }

        void UpdateCleanSelection()
        {
            if (_cleanSelected == null) return;
            int total = listCleanPreview.Items.Count;
            long bytes = 0;
            int sel = 0;
            int[] on = new int[CleanTints.Length], all = new int[CleanTints.Length];
            for (int i = 0; i < _cleanItemCat.Length && i < total; i++) all[_cleanItemCat[i]]++;
            foreach (int i in listCleanPreview.CheckedIndices)
            {
                sel++;
                if (i < _cleanItemSize.Length) bytes += _cleanItemSize[i];
                if (i < _cleanItemCat.Length) on[_cleanItemCat[i]]++;
            }

            lblFootprint.Text = bytes > 0 ? ByteSize.FromBytes(bytes).ToString() : "-";
            _cleanSelected.Text = total == 0 ? string.Empty
                : string.Format(T("cleanerSelected", "{0} of {1} selected · {2}"), sel, total, ByteSize.FromBytes(bytes));

            foreach (BreakdownRow row in _cleanBreakdown.Rows)
            {
                int c = Array.IndexOf(_cleanCatNames, row.Name);
                if (c < 0) continue;
                row.State = on[c] == 0 ? CheckState.Unchecked : on[c] == all[c] ? CheckState.Checked : CheckState.Indeterminate;
            }
            _cleanBreakdown.Invalidate();
        }

        void CleanBreakdown_RowToggled(object sender, int row)
        {
            if (row < 0 || row >= _cleanBreakdown.Rows.Count) return;
            int c = Array.IndexOf(_cleanCatNames, _cleanBreakdown.Rows[row].Name);
            if (c < 0) return;
            bool on = _cleanBreakdown.Rows[row].State == CheckState.Checked;
            _cleanBulk = true;
            listCleanPreview.BeginUpdate();
            for (int i = 0; i < _cleanItemCat.Length && i < listCleanPreview.Items.Count; i++)
                if (_cleanItemCat[i] == c) listCleanPreview.SetItemChecked(i, on);
            listCleanPreview.EndUpdate();
            _cleanBulk = false;
            UpdateCleanSelection();
        }
    }
}

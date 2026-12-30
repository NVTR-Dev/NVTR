// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using NvidiaTelemetryReducer.Views;

namespace NvidiaTelemetryReducer
{
    internal sealed class IssueReportWindow : ThemedWindow
    {
        private readonly TelemetryEngine _engine;
        private readonly TargetScope _activeScope;
        private readonly string _preInstallPath;
        private readonly PluginCleanupMode _activePluginMode;
        private readonly string _sessionLogText;

        private readonly TextBox _descriptionBox;
        private readonly TextBox _stepsBox;
        private readonly CheckBox _scrubPathsCheck;
        private readonly CheckBox _includeSnapshotCheck;

        public string? SavedReportPath { get; private set; }

        public IssueReportWindow(
            TelemetryEngine engine,
            TargetScope activeScope,
            string preInstallPath,
            PluginCleanupMode activePluginMode,
            string sessionLogText)
        {
            _engine = engine;
            _activeScope = activeScope;
            _preInstallPath = preInstallPath;
            _activePluginMode = activePluginMode;
            _sessionLogText = sessionLogText;

            Title = "Report an issue";
            OpenOverOwner();

            var body = new StackPanel { Margin = new Thickness(16, 12, 16, 14) };
            body.Children.Add(SoftText("Makes a .txt with your NVTR version, Windows and .NET info, your settings, this session's log and the last 200 lines of nvtr.log. Attach it to an issue on GitHub or post it in the Guru3D thread. Both are on the left of the main window."));

            body.Children.Add(Text("What's wrong? (optional)", "Ui.Strong", 14));
            _descriptionBox = AnswerBox("What's wrong?");
            body.Children.Add(_descriptionBox);
            body.Children.Add(Text("How to make it happen (optional)", "Ui.Strong", 14));
            _stepsBox = AnswerBox("How to make it happen");
            body.Children.Add(_stepsBox);

            _scrubPathsCheck = Check("Hide my Windows username in file paths (do this if you're posting it publicly)", 14);
            body.Children.Add(_scrubPathsCheck);
            _includeSnapshotCheck = Check("Include NVIDIA driver, service and registry info (read only)", 4);
            body.Children.Add(_includeSnapshotCheck);

            var scroll = new ScrollViewer { Content = body };
            scroll.SetResourceReference(StyleProperty, "Ui.Scroll");
            var cancel = MakeButton("Cancel", Close);
            cancel.IsCancel = true;
            Content = Page(Framed(scroll), null, cancel, MakeButton("Copy report", CopyReport), MakeButton("Save report...", SaveReport, main: true));
        }

        private static TextBox AnswerBox(string name) => TextArea(new TextBox
        {
            Height = 140,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        }, name);

        private static CheckBox Check(string text, double top)
        {
            var box = new CheckBox { Content = text, IsChecked = true, Height = 24, Padding = new Thickness(8, 0, 0, 0), Margin = new Thickness(0, top, 0, 0) };
            box.SetResourceReference(StyleProperty, "Ui.Check");
            return box;
        }

        private bool _working;

        // Looks through the installer's folder and DriverStore, so off the UI thread.
        private async Task<string> GenerateReportAsync()
        {
            string description = _descriptionBox.Text, steps = _stepsBox.Text;
            bool scrub = _scrubPathsCheck.IsChecked == true, snapshot = _includeSnapshotCheck.IsChecked == true;
            var content = (UIElement)Content;
            (_working, content.IsEnabled) = (true, false);
            try
            {
                return await Task.Run(() => IssueReport.BuildIssueReport(_engine.Tasks, _engine.SessionId, _engine.SessionBackup,
                    _activeScope, _preInstallPath, _activePluginMode, _sessionLogText, description, steps, scrub, snapshot));
            }
            finally
            {
                (_working, content.IsEnabled) = (false, true);
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // What comes after the report needs the window
            if (_working) e.Cancel = true;
            base.OnClosing(e);
        }

        private async void CopyReport()
        {
            try
            {
                Clipboard.SetText(await GenerateReportAsync());
                AskWindow.Show(this, "Report copied.", "Copied",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                AskWindow.Show(this, $"Could not copy report to clipboard: {ex.Message}", "Couldn't copy it",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void SaveReport()
        {
            var dlg = new SaveFileDialog
            {
                Title = "Save report",
                Filter = "Text Files (*.txt)|*.txt|All Files (*.*)|*.*",
                FileName = $"NVTR_IssueReport_{AppInfo.AppVersion}_{DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}.txt"
            };

            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!string.IsNullOrWhiteSpace(desktop) && Directory.Exists(desktop))
            {
                dlg.InitialDirectory = desktop;
            }

            if (dlg.ShowDialog(this) != true) return;

            try
            {
                string report = await GenerateReportAsync();
                File.WriteAllText(dlg.FileName, report, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                SavedReportPath = dlg.FileName;
                LogFile.TryAppendRawLogLine($"[INFO] Issue diagnostic report exported: {dlg.FileName}");

                var open = AskWindow.Show(this,
                    $"Saved to:\n{dlg.FileName}\n\nShow it in Explorer?",
                    "Report saved",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (open == MessageBoxResult.Yes)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                            Arguments = $"/select,\"{dlg.FileName}\"",
                            UseShellExecute = true
                        });
                    }
                    catch { }
                }

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                AskWindow.Show(this, $"Failed to save report: {ex.Message}", "Couldn't save it",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}

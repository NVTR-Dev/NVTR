// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace NvidiaTelemetryReducer.Views
{
    internal sealed record LogEntry(string Stamp, string Message, LogSeverity Severity)
    {
        public override string ToString() => $"[{Stamp}] {Message}";
    }

    internal partial class LogView : UserControl
    {
        private readonly BlockCollection _lines;
        private bool _atEnd = true;

        public LogView()
        {
            InitializeComponent();
            Box.Document = new FlowDocument();
            _lines = ThemedWindow.Roomy(Box.Document).Blocks;
            Box.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrolled));
            DataContextChanged += (_, e) =>
            {
                if (e.NewValue is not ShellModel model) return;
                foreach (var entry in model.Log) Write(entry);
                model.Log.CollectionChanged += OnLogChanged;
            };
        }

        private void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems == null)
            {
                _lines.Clear();
                _atEnd = true;
            }
            else foreach (LogEntry entry in e.NewItems) Write(entry);
        }

        // Follows the newest line, but someone reading further up shouldn't get pulled down by every new one.
        private void OnScrolled(object sender, ScrollChangedEventArgs e)
        {
            if (e.OriginalSource is not ScrollViewer scroll) return;
            bool allFits = scroll.ScrollableHeight == 0;
            if (allFits || (e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0)) _atEnd = scroll.VerticalOffset >= scroll.ScrollableHeight - 24;
            else if (_atEnd) scroll.ScrollToEnd();
        }

        private void Write(LogEntry entry)
        {
            var stamp = new Run($"[{entry.Stamp}] ");
            stamp.SetResourceReference(TextElement.ForegroundProperty, "Ui.Soft");
            var message = new Run(entry.Message);
            message.SetResourceReference(TextElement.ForegroundProperty, entry.Severity switch
            {
                LogSeverity.Success => "Ui.New",
                LogSeverity.Warning => "Ui.Warn",
                LogSeverity.Error => "Ui.Bad",
                _ => "Ui.Text"
            });
            if (entry.Severity == LogSeverity.Header) message.FontWeight = FontWeights.SemiBold;
            var line = new Paragraph { Margin = new Thickness(0) };
            line.Inlines.Add(stamp);
            line.Inlines.Add(message);
            _lines.Add(line);
        }
    }
}

// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace NvidiaTelemetryReducer.Views
{
    internal sealed record LogEntry(string Stamp, string Message, LogSeverity Severity)
    {
        public override string ToString() => $"[{Stamp}] {Message}";
    }

    // Can stay open while NVTR works.
    internal sealed class LogWindow : ThemedWindow
    {
        private readonly RichTextBox _box;
        private readonly BlockCollection _lines;
        private readonly TextBlock _note = Text("nvtr.log keeps everything.", "Ui.Small");

        public LogWindow(IEnumerable<LogEntry> soFar, Action clear, Action openFile, Action report)
        {
            Title = "Activity log";
            SetSize(860, 560, 760, 320);

            _box = TextArea(new RichTextBox { IsReadOnly = true, IsUndoEnabled = false, FontSize = 13, Padding = new Thickness(11, 0, 11, 0) }, "Activity log");
            _box.SetResourceReference(FontFamilyProperty, "Ui.Mono");
            _box.Document = new FlowDocument();
            _lines = Roomy(_box.Document).Blocks;

            var close = MakeButton("Close", Close);
            close.IsCancel = true;
            Content = Page(_box, _note,
                MakeButton("Report an issue", report),
                MakeButton("Open file", openFile),
                MakeButton("Clear", () =>
                {
                    clear();
                    _lines.Clear();
                    _note.Text = "Cleared here, nvtr.log keeps everything.";
                }),
                MakeButton("Copy", Copy),
                close);
            foreach (var entry in soFar) Write(entry);
            _box.ScrollToEnd();
        }

        public void Add(LogEntry entry)
        {
            // Someone reading further up shouldn't get pulled down by every new line.
            bool atEnd = _box.VerticalOffset + _box.ViewportHeight >= _box.ExtentHeight - 24;
            Write(entry);
            if (atEnd) _box.ScrollToEnd();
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

        private void Copy()
        {
            string text = new TextRange(_box.Document.ContentStart, _box.Document.ContentEnd).Text;
            if (text.Trim().Length == 0) return;
            try
            {
                Clipboard.SetText(text);
                _note.Text = "Copied.";
            }
            catch (Exception ex)
            {
                _note.Text = $"Clipboard error: {ex.Message}";
            }
        }
    }
}

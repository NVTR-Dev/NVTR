// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows.Controls;
using System.Windows.Documents;
using NvidiaTelemetryReducer;
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

[Collection("Window")]
public class LogTests
{
    private static void Add(ShellModel model, int lines)
    {
        for (int i = 0; i < lines; i++) model.Log.Add(new LogEntry("14:32:05", $"Line {i}", LogSeverity.Info));
    }

    [Fact]
    public void It_follows_the_newest_line_unless_someone_is_reading_further_up()
    {
        var model = SampleData.Model();
        Drawn.Run(model, d =>
        {
            // Filled in while another tab was showing
            Add(model, 200);
            model.Page = ShellPage.Log;
            d.Settle();
            var box = d.All<RichTextBox>().Single();
            bool AtEnd() => box.VerticalOffset + box.ViewportHeight >= box.ExtentHeight - 24;
            Assert.True(box.ExtentHeight > 3000, $"Only {box.ExtentHeight} high");
            Assert.True(AtEnd());
            Add(model, 50);
            d.Settle();
            Assert.True(AtEnd());

            box.ScrollToVerticalOffset(500);
            d.Settle();
            Add(model, 50);
            d.Settle();
            Assert.Equal(500, box.VerticalOffset, 1.0);

            // Another tab and back doesn't lose the place
            model.Page = ShellPage.Tasks;
            d.Settle();
            Add(model, 50);
            model.Page = ShellPage.Log;
            d.Settle();
            Assert.Equal(500, box.VerticalOffset, 1.0);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void After_a_clear_it_follows_again_even_if_someone_was_reading_further_up(bool drawnInBetween)
    {
        var model = SampleData.Model(ShellPage.Log);
        Drawn.Run(model, d =>
        {
            Add(model, 200);
            d.Settle();
            var box = d.All<RichTextBox>().Single();
            box.ScrollToVerticalOffset(500);
            d.Settle();
            model.Log.Clear();
            if (drawnInBetween) d.Settle();
            Add(model, 200);
            d.Settle();
            Assert.True(box.VerticalOffset + box.ViewportHeight >= box.ExtentHeight - 24, $"At {box.VerticalOffset} of {box.ExtentHeight}");
        });
    }

    [Fact]
    public void Clear_empties_it_and_new_lines_still_show_up()
    {
        var model = SampleData.Model(ShellPage.Log);
        Drawn.Run(model, d =>
        {
            string Text()
            {
                d.Settle();
                var document = d.All<RichTextBox>().Single().Document;
                return new TextRange(document.ContentStart, document.ContentEnd).Text.Trim();
            }
            Assert.Contains("Session started", Text(), StringComparison.Ordinal);
            model.Log.Clear();
            Assert.Equal("", Text());
            Add(model, 1);
            Assert.Equal("[14:32:05] Line 0", Text());
        });
    }
}

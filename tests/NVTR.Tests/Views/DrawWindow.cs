// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Globalization;
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

// Not a check: saves the window to PNG files to look at them. Only runs when NVTR_DRAW says which folder.
[Collection("Window")]
public class DrawWindow
{
    [Theory]
    [InlineData(nameof(ShellPage.Basic), false)]
    [InlineData(nameof(ShellPage.Basic), true)]
    [InlineData(nameof(ShellPage.Tasks), false)]
    [InlineData(nameof(ShellPage.Tasks), true)]
    [InlineData(nameof(ShellPage.Installer), false)]
    [InlineData(nameof(ShellPage.Log), false)]
    public void Save(string pageName, bool applied)
    {
        string? folder = Environment.GetEnvironmentVariable("NVTR_DRAW");
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder);
        var page = Enum.Parse<ShellPage>(pageName);

        var model = SampleData.Model(page, applied);
        model.Tasks.Selected = model.Tasks.Rows.First(r => r.HasOwnCheck);
        Drawn.Run(model, d =>
        {
            d.UseHighContrast();
            d.Save(Path.Combine(folder, $"{pageName}-{applied}-contrast.png".ToLowerInvariant()));
        });
        foreach (string theme in new[] { "Dark", "Light", "Onyx" })
        foreach (bool small in new[] { false, true })
        foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2 })
        {
            string name = string.Join('-', page, applied ? "after" : "before", theme.ToLowerInvariant(),
                small ? "small" : "normal", (scale * 100).ToString(CultureInfo.InvariantCulture)).ToLowerInvariant();
            Drawn.Run(model, d => d.Save(Path.Combine(folder, name + ".png")), theme, small ? 960 : 1080, small ? 640 : 740, scale);
        }
    }

    [Fact]
    public void Save_small_windows()
    {
        if (Environment.GetEnvironmentVariable("NVTR_DRAW") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        foreach (var (name, make) in SampleData.Windows())
        foreach (string theme in new[] { "Dark", "Light", "Onyx" })
        foreach (double scale in new[] { 1, 1.5 })
        {
            Drawn.RunWindow(make, d => d.Save(Path.Combine(folder,
                FormattableString.Invariant($"window-{name}-{theme.ToLowerInvariant()}-{scale * 100}.png"))), theme, scale);
        }
    }
}

// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

// Not a check: saves the window to PNG files to look at them. Only runs when NVTR_DRAW says which folder.
[Collection("Window")]
public class DrawWindow
{
    public static TheoryData<string> Looks() => [.. SampleData.Looks().Select(l => l.Name)];

    [Theory]
    [MemberData(nameof(Looks))]
    public void Save(string look)
    {
        string? folder = Environment.GetEnvironmentVariable("NVTR_DRAW");
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder);
        string name = look.ToLowerInvariant().Replace(' ', '_');
        var model = SampleData.Looks().First(l => l.Name == look).Make();
        Drawn.Run(model, d =>
        {
            d.UseHighContrast();
            d.Save(Path.Combine(folder, $"{name}-contrast.png"));
        });
        foreach (string theme in new[] { "Dark", "Light", "Onyx" })
        {
            string start = Path.Combine(folder, $"{name}-{theme.ToLowerInvariant()}");
            Drawn.Run(model, d => d.Save($"{start}-whole.png"), theme, height: SampleData.Tall);
            foreach (bool small in new[] { false, true })
            foreach (double scale in new[] { 1, 1.25, 1.5, 2 })
            {
                Drawn.Run(model, d => d.Save(FormattableString.Invariant($"{start}-{(small ? "small" : "normal")}-{scale * 100}.png")), theme,
                    small ? SampleData.SmallWidth : SampleData.Width, small ? SampleData.SmallHeight : SampleData.Height, scale);
            }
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

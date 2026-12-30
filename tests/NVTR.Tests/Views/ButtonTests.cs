// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

[Collection("Window")]
public class ButtonTests
{
    // Off screen there's no mouse, and WPF keeps both of these to itself.
    private static void Pretend(Button button, string state, bool on)
    {
        var owner = state == "IsPressed" ? typeof(ButtonBase) : typeof(UIElement);
        var key = (DependencyPropertyKey)owner.GetField(state + "PropertyKey", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        button.SetValue(key, on);
    }

    // The colors in each state: background, line and text
    private static (Color Back, Color Line, Color Text) Look(Button b)
    {
        T Part<T>(string name) where T : FrameworkElement => (T)b.Template.FindName(name, b);
        static Color Of(Brush brush) => ((SolidColorBrush)brush).Color;
        return (Of(Part<Border>("Fill").Background), Of(Part<Border>("Root").BorderBrush), Of(Part<TextBlock>("Label").Foreground));
    }

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    [InlineData("Onyx")]
    public void Buttons_answer_to_the_mouse(string theme)
    {
        var model = SampleData.Model(ShellPage.Tasks);
        model.UndoCount = 3;
        Drawn.Run(model, d =>
        {
            foreach (string name in new[] { "PrimaryButton", "UndoButton", "RestorePointButton" })
            {
                var button = (Button)d.Named(name);
                var rest = Look(button);
                Pretend(button, "IsMouseOver", true);
                var over = Look(button);
                Pretend(button, "IsPressed", true);
                var down = Look(button);
                Pretend(button, "IsPressed", false);
                Pretend(button, "IsMouseOver", false);
                Assert.Equal(rest, Look(button));

                foreach (var (from, to) in new[] { (rest, over), (over, down), (rest, down) })
                    Assert.True(WindowLayoutTests.Contrast(from.Back, to.Back) >= 1.15, $"{name} barely changes: {from.Back} to {to.Back}");
                foreach (var look in new[] { rest, over, down })
                    Assert.True(WindowLayoutTests.Contrast(look.Text, look.Back) >= 4.5, $"{name} is hard to read on {look.Back}");
            }
        }, theme);
    }

    [Fact]
    public void Buttons_answer_in_high_contrast_too() => Drawn.Run(SampleData.Model(ShellPage.Tasks), d =>
    {
        d.UseHighContrast();
        var button = (Button)d.Named("PrimaryButton");
        var rest = Look(button);
        Pretend(button, "IsMouseOver", true);
        Assert.NotEqual(rest, Look(button));
    });

    // Counted in what's really drawn. A pixel apart is as close as it gets when there's an odd number of them left.
    [Theory]
    [InlineData(1)]
    [InlineData(1.1)]
    [InlineData(1.25)]
    [InlineData(1.375)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(1.875)]
    [InlineData(2)]
    [InlineData(2.25)]
    [InlineData(3)]
    public void Text_is_in_the_middle_of_the_button(double scale)
    {
        var off = new List<string>();
        void Check(Drawn d)
        {
            d.Settle();
            var bitmap = d.Pixels();
            int width = bitmap.PixelWidth;
            var pixels = new int[width * bitmap.PixelHeight];
            bitmap.CopyPixels(pixels, width * 4, 0);
            var buttons = d.All<Button>().Where(b => b.Content is string && Math.Abs(b.ActualHeight - 34) < 1 && Inspector.IsSeen(b)).ToList();
            Assert.True(buttons.Count >= 2, $"Only {buttons.Count} buttons");
            foreach (var button in buttons)
            {
                var box = d.Box(button);
                int Pixel(double at) => (int)Math.Round(at * scale, MidpointRounding.AwayFromZero);
                var (left, right, inside) = (Pixel(box.Left), Pixel(box.Right), (int)(5 * scale));
                int back = pixels[(Pixel(box.Top) + inside) * width + left + inside];
                bool IsInk(int color) => new[] { 0, 8, 16 }.Any(s => Math.Abs(((color >> s) & 255) - ((back >> s) & 255)) > 40);
                var ink = Enumerable.Range(left + inside, right - left - 2 * inside)
                    .Where(x => Enumerable.Range(Pixel(box.Top) + inside, Pixel(box.Bottom) - Pixel(box.Top) - 2 * inside).Any(y => IsInk(pixels[y * width + x])))
                    .ToList();
                int before = ink[0] - left, after = right - 1 - ink[^1];
                if (Math.Abs(before - after) > 1) off.Add($"'{button.Content}' has {before} before and {after} after");
            }
        }

        var model = SampleData.Model(ShellPage.Basic);
        Drawn.Run(model, d =>
        {
            foreach (var (page, undo) in new[] { (ShellPage.Basic, 0), (ShellPage.Tasks, 3), (ShellPage.Targets, 11), (ShellPage.Log, 0), (ShellPage.Settings, 0) })
            {
                (model.Page, model.UndoCount, model.RestartNeeded) = (page, undo, page == ShellPage.Tasks);
                Check(d);
            }
            model.Busy = true;
            Check(d);
        }, scale: scale);
        Assert.True(off.Count == 0, string.Join("\n", off.Distinct()));
    }

    [Fact]
    public void Something_moves_while_it_works()
    {
        var model = SampleData.Model(ShellPage.Tasks);
        Drawn.Run(model, d =>
        {
            var line = d.Named("WorkingLine");
            Assert.Equal(Visibility.Collapsed, line.Visibility);
            model.Busy = true;
            d.Settle();
            Assert.Equal(Visibility.Visible, line.Visibility);
            Assert.Equal(d.Width, d.Box(line).Width);
            model.Busy = false;
            Assert.Equal(Visibility.Collapsed, line.Visibility);
        });
    }

    [Fact]
    public void Undo_says_how_many()
    {
        var model = SampleData.Model();
        model.UndoCount = 0;
        Assert.Equal("Undo All Changes (0)", model.UndoText);
        model.UndoCount = 3;
        Assert.Equal("Undo All Changes (3)", model.UndoText);
    }
}

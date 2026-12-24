// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;
using NvidiaTelemetryReducer;
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

// The real window with its data in a temp folder. It never gets shown, and that's what makes it look at the PC,
// so nothing here reads or changes the system.
[Collection("DataPaths")]
public sealed class MainWindowTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("nvtr-window-").FullName;
    private readonly string _installer;

    public MainWindowTests()
    {
        DataPaths.Initialize(Path.Combine(_dir, "local"), Path.Combine(_dir, "temp"));
        _installer = Directory.CreateDirectory(Path.Combine(_dir, "installer")).FullName;
    }

    public void Dispose()
    {
        DataPaths.Initialize(@"C:\L", @"C:\T");
        Directory.Delete(_dir, recursive: true);
    }

    private static void Open(string? argument, Action<ShellModel> check) => Drawn.OnStaThread(() =>
    {
        var window = new MainWindow(argument);
        var model = (ShellModel)((FrameworkElement)window.Content).DataContext;
        model.Tasks.Groups = SampleData.Groups();
        check(model);
    });

    private static void Save(AppSettings settings) => Assert.True(SettingsStore.SaveSettings(settings, out _));
    private static AppSettings Saved() => SettingsStore.LoadSettings(out _, out _);

    [Fact]
    public void Everything_that_was_saved_is_still_there_after_changing_one_thing()
    {
        var states = TaskCatalog.GetDefaultTaskEnabledMap();
        states["7"] = true;
        Save(new AppSettings
        {
            Scope = TargetScope.Both, PreInstallPath = _installer, PluginMode = PluginCleanupMode.Both,
            KeepNvTopps = false, LastDriver = "32.0.16.2147", Theme = "Onyx", TextSize = 125, TaskEnabledStates = states
        });

        Open(null, model =>
        {
            Assert.Equal((ShellPage.Installer, true, _installer), (model.Page, model.AlsoInstalled, model.InstallerFolder));
            model.Tasks.Groups.Single(g => g.Id == "1").IsOn = false;
            model.UsesAutomaticTuning = true;
        });

        var now = Saved();
        Assert.Equal((TargetScope.Both, _installer, PluginCleanupMode.Both, true, "32.0.16.2147"),
            (now.Scope, now.PreInstallPath, now.PluginMode, now.KeepNvTopps, now.LastDriver));
        Assert.Equal(("Onyx", 125), (now.Theme, now.TextSize));
        Assert.Equal((false, true, true), (now.TaskEnabledStates["1"], now.TaskEnabledStates["2"], now.TaskEnabledStates["7"]));
    }

    [Fact]
    public void The_theme_and_the_text_size_are_remembered()
    {
        Drawn.OnStaThread(() =>
        {
            var view = (ShellView)new MainWindow(null).Content;
            static MenuItem Item(MenuItem menu, string text) => menu.Items.Cast<MenuItem>().Single(i => (string)i.Header == text);
            static string Ticked(MenuItem menu) => string.Join(", ", menu.Items.Cast<MenuItem>().Where(i => i.IsChecked).Select(i => i.Header));
            Assert.Equal(("Same as Windows", "100%"), (Ticked(view.ThemeItem), Ticked(view.TextSizeItem)));
            Item(view.ThemeItem, "Onyx").IsChecked = true;
            Assert.Equal("Onyx", Ticked(view.ThemeItem));
            // Clicking the one that's already on doesn't leave them all off.
            Item(view.ThemeItem, "Onyx").IsChecked = false;
            Assert.Equal("Onyx", Ticked(view.ThemeItem));
        });
        Assert.Equal(("Onyx", 100), (Saved().Theme, Saved().TextSize));
        Drawn.OnStaThread(() => Assert.True(((MenuItem)((ShellView)new MainWindow(null).Content).ThemeItem.Items[3]).IsChecked));
    }

    [Fact]
    public void A_theme_from_a_newer_version_does_not_lose_the_settings()
    {
        Save(new AppSettings { Theme = "Sepia", TextSize = 9999, KeepNvTopps = true });
        Drawn.OnStaThread(() => ((ShellModel)((FrameworkElement)new MainWindow(null).Content).DataContext).Page = ShellPage.Tasks);
        Assert.Equal(("Windows", true), (Saved().Theme, Saved().KeepNvTopps));
    }

    [Fact]
    public void Opening_it_saves_nothing()
    {
        // The version in there decides whether the undo history gets checked, so it has to survive until that's done.
        Save(new AppSettings());
        string path = SettingsStore.GetSettingsFilePath();
        File.WriteAllText(path, File.ReadAllText(path).Replace(AppInfo.AppVersion, "v0.6.1", StringComparison.Ordinal));
        string before = File.ReadAllText(path);
        Open(null, _ => { });
        Assert.Equal(before, File.ReadAllText(path));
    }

    [Fact]
    public void A_folder_as_argument_opens_the_installer_page_with_only_that_folder()
    {
        Save(new AppSettings { Scope = TargetScope.Both });
        Open(_installer, model =>
            Assert.Equal((ShellPage.Installer, false, _installer), (model.Page, model.AlsoInstalled, model.InstallerFolder)));
    }

    [Fact]
    public void A_folder_that_is_gone_goes_back_to_basic_mode_but_is_not_forgotten()
    {
        string gone = Path.Combine(_dir, "gone");
        Save(new AppSettings { Scope = TargetScope.PreInstallOnly, PreInstallPath = gone });
        Open(null, model =>
        {
            Assert.Equal((ShellPage.Basic, false), (model.Page, model.HasInstallerFolder));
            model.Page = ShellPage.Tasks;
        });
        Assert.Equal(gone, Saved().PreInstallPath);
    }

    [Fact]
    public void The_same_task_moves_in_every_list()
    {
        Open(null, model =>
        {
            model.Installer.Groups = SampleData.Groups();
            model.Installer.Groups.Single(g => g.Id == "2").IsOn = false;
            Assert.False(model.Tasks.Groups.Single(g => g.Id == "2").IsOn);
            model.Tasks.AllOn = true;
            Assert.True(model.Installer.AllOn);
        });
        Assert.True(Saved().TaskEnabledStates["5"]);
    }
}

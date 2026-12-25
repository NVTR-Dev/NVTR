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
            KeepNvTopps = false, RestorePointFirst = false, LastDriver = "32.0.16.2147", Theme = "Onyx", TextSize = 125, TaskEnabledStates = states
        });

        Open(null, model =>
        {
            Assert.Equal((ShellPage.Tasks, Target.Both, _installer), (model.Page, model.Target, model.InstallerFolder));
            model.Tasks.Groups.Single(g => g.Id == "1").IsOn = false;
            model.UsesAutomaticTuning = true;
        });

        var now = Saved();
        Assert.Equal((TargetScope.Both, _installer, PluginCleanupMode.Both, true, "32.0.16.2147"),
            (now.Scope, now.PreInstallPath, now.PluginMode, now.KeepNvTopps, now.LastDriver));
        Assert.Equal(("Onyx", 125, false), (now.Theme, now.TextSize, now.RestorePointFirst));
        Assert.Equal((false, true, true), (now.TaskEnabledStates["1"], now.TaskEnabledStates["2"], now.TaskEnabledStates["7"]));
    }

    [Fact]
    public void The_theme_and_the_text_size_are_remembered()
    {
        Drawn.OnStaThread(() =>
        {
            var page = ((ShellView)new MainWindow(null).Content).SettingsPage;
            Assert.Equal(("Same as Windows", "100%"), (Picked(page.ThemeChoices), Picked(page.TextSizeChoices)));
            page.ThemeChoices.Children.Cast<RadioButton>().Single(b => (string)b.Content == "Onyx").IsChecked = true;
            Assert.Equal("Onyx", Picked(page.ThemeChoices));
        });
        Assert.Equal(("Onyx", 100), (Saved().Theme, Saved().TextSize));
        Drawn.OnStaThread(() => Assert.Equal("Onyx", Picked(((ShellView)new MainWindow(null).Content).SettingsPage.ThemeChoices)));

        static string Picked(Panel panel) => string.Join(", ", panel.Children.Cast<RadioButton>().Where(b => b.IsChecked == true).Select(b => b.Content));
    }

    [Fact]
    public void Making_a_restore_point_first_is_remembered()
    {
        Save(new AppSettings());
        Assert.True(Saved().RestorePointFirst);
        Open(null, model => model.RestorePointFirst = false);
        Open(null, model => Assert.False(model.RestorePointFirst));
    }

    // Files from before this setting existed don't have it.
    [Fact]
    public void Without_the_setting_there_is_a_restore_point()
    {
        Save(new AppSettings());
        string path = SettingsStore.GetSettingsFilePath();
        File.WriteAllLines(path, File.ReadAllLines(path).Where(l => !l.Contains("RestorePointFirst", StringComparison.Ordinal)));
        Assert.True(Saved().RestorePointFirst);
    }

    [Fact]
    public void Reset_to_defaults_puts_everything_back()
    {
        var states = TaskCatalog.GetDefaultTaskEnabledMap();
        (states["1"], states["5"]) = (false, true);
        Save(new AppSettings { PluginMode = PluginCleanupMode.Both, KeepNvTopps = true, Theme = "Light", TextSize = 110, RestorePointFirst = false, TaskEnabledStates = states });
        Drawn.OnStaThread(() => ((ShellView)new MainWindow(null).Content).SettingsPage.ResetButton
            .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)));
        var now = Saved();
        Assert.Equal((PluginCleanupMode.DisableLoadOnly, false, "Windows", 100, true), (now.PluginMode, now.KeepNvTopps, now.Theme, now.TextSize, now.RestorePointFirst));
        Assert.Equal(TaskCatalog.GetDefaultTaskEnabledMap(), now.TaskEnabledStates);
    }

    [Fact]
    public void A_theme_from_a_newer_version_does_not_lose_the_settings()
    {
        Save(new AppSettings { Theme = "Sepia", TextSize = 9999, KeepNvTopps = true });
        Drawn.OnStaThread(() => ((ShellModel)((FrameworkElement)new MainWindow(null).Content).DataContext).RestorePointFirst = false);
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
    public void A_folder_as_argument_opens_Tasks_with_only_that_folder()
    {
        Save(new AppSettings { Scope = TargetScope.Both });
        Open(_installer, model =>
            Assert.Equal((ShellPage.Tasks, Target.Extracted, _installer), (model.Page, model.Target, model.InstallerFolder)));
    }

    [Fact]
    public void A_folder_that_is_gone_goes_back_to_basic_mode_but_is_not_forgotten()
    {
        string gone = Path.Combine(_dir, "gone");
        Save(new AppSettings { Scope = TargetScope.PreInstallOnly, PreInstallPath = gone });
        Open(null, model =>
        {
            Assert.Equal((ShellPage.Basic, false), (model.Page, model.HasInstallerFolder));
            model.RestorePointFirst = false;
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
            model.Tasks.TurnAll(true);
            Assert.True(model.Installer.Groups.All(g => g.IsOn));
        });
        Assert.True(Saved().TaskEnabledStates["5"]);
    }
}

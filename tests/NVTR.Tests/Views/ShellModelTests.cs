// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

public class ShellModelTests
{
    [Fact]
    public void Finding_nothing_is_not_the_same_as_being_done()
    {
        var model = new ShellModel();
        model.Tasks.Groups = [new TaskGroup { Id = "1" }];
        Assert.False(model.BasicDone);
        Assert.Equal(("Not found", "Nothing to apply", false), (model.FilesResult, model.PrimaryText, model.Primary.Enabled));
    }

    [Fact]
    public void Basic_mode_counts_the_recommended_tasks_even_if_they_are_off()
    {
        var model = SampleData.Model();
        foreach (var group in model.Tasks.Groups) group.IsOn = false;
        Assert.Equal(("5 to change", "3 to change", "1 to change", "2 to change"), (model.FilesResult, model.PluginsResult, model.RegistryResult, model.EndpointResult));
        Assert.Equal("Enable Basic Settings", model.PrimaryText);
        model.Page = ShellPage.Tasks;
        Assert.Equal("Nothing to apply", model.PrimaryText);
    }

    [Fact]
    public void Automatic_Tuning_is_the_same_question_on_both_pages()
    {
        var model = SampleData.Model();
        var row = model.Tasks.Rows.Single(r => r.CanBeKept);
        model.UsesAutomaticTuning = true;
        Assert.False(row.IsOn);
        Assert.Equal("2 to change", model.PluginsResult);
        var group = model.Tasks.Groups.Single(g => g.HasTuning);
        Assert.True(group.UsesAutomaticTuning);
        group.UsesAutomaticTuning = false;
        Assert.True(row.IsOn);
        Assert.False(model.UsesAutomaticTuning);
    }

    [Fact]
    public void After_a_run_there_is_nothing_left_to_enable()
    {
        var model = SampleData.Model(applied: true);
        Assert.True(model.BasicDone);
        Assert.Equal(("Done", "Already enabled", false, true),
            (model.FilesResult, model.PrimaryText, model.Primary.Enabled, model.Undo.Enabled));
    }

    [Fact]
    public void Automatic_Tuning_shows_both_sides()
    {
        var before = SampleData.Model();
        Assert.True(before.CanChangeTuning);
        Assert.StartsWith("Unchecked, ", before.TuningText);
        Assert.Contains("Checked, ", before.TuningText, StringComparison.Ordinal);
        // Already applied: it can't be picked anymore, so it says what there is and how to change it.
        var after = SampleData.Model(applied: true);
        Assert.False(after.CanChangeTuning || after.Tasks.Groups.Single(g => g.HasTuning).CanChangeTuning);
        Assert.StartsWith("_NvTopps is stopped", after.TuningText);
        Assert.EndsWith("undo all changes first.", after.TuningText);
    }

    [Fact]
    public void What_to_change_decides_the_list_and_the_button()
    {
        var model = SampleData.Model(ShellPage.Tasks);
        Assert.Equal(("Apply 11 Changes", "7 of 8 tasks on", true), (model.PrimaryText, model.PageText, model.AskForRestorePoint));
        model.IsExtracted = true;
        Assert.Equal((Target.Extracted, "Pick a folder first", false), (model.Target, model.PrimaryText, model.Primary.Enabled));
        Assert.Equal(("5 of 6 tasks on", false), (model.PageText, model.AskForRestorePoint));
        // The one that was on turns itself off, and that doesn't pick anything.
        model.IsInstalled = false;
        Assert.Equal(Target.Extracted, model.Target);
        // Basic Mode doesn't care about any of it.
        model.Page = ShellPage.Basic;
        Assert.Equal(("Enable Basic Settings", true, true), (model.PrimaryText, model.Primary.Enabled, model.AskForRestorePoint));

        model = SampleData.Model(ShellPage.Tasks, target: Target.Extracted, folder: SampleData.Folder);
        Assert.Equal(("Apply 8 Changes", "6 of 6 tasks on"), (model.PrimaryText, model.PageText));
    }

    [Fact]
    public void The_restart_notice_takes_the_place_of_the_restore_point_one()
    {
        var model = SampleData.Model();
        Assert.Equal((true, false), (model.AskForRestorePoint, model.RestartNeeded));
        model.RestartNeeded = true;
        Assert.False(model.AskForRestorePoint);
        model.RestorePointAt = "22:33";
        Assert.Equal("Restore point made at 22:33", model.RestorePointText);
    }

    [Theory]
    [InlineData("GeForce RTX 3070", "621.47", "GeForce RTX 3070, driver 621.47")]
    [InlineData("GeForce RTX 3070", ShellModel.NotFound, "GeForce RTX 3070, no driver found")]
    [InlineData(ShellModel.NotFound, ShellModel.NotFound, "no driver found")]
    [InlineData("", "", "")]
    public void The_header_says_what_this_PC_has(string card, string driver, string expected)
    {
        var model = new ShellModel { GraphicsCard = card, Driver = driver };
        Assert.Equal(expected, model.PcText);
    }

    [Fact]
    public void Nothing_can_be_pressed_while_it_works()
    {
        var model = SampleData.Model(applied: true);
        model.Busy = true;
        Assert.False(model.Primary.Enabled || model.Undo.Enabled || model.CanEdit || model.RestartServices.Enabled || model.MakeRestorePoint.Enabled || model.Tasks.Groups.Any(g => g.CanEdit));
    }
}

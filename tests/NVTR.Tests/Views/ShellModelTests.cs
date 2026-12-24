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
        Assert.Equal(("Not found", "Nothing to apply", false), (model.LoggingResult, model.PrimaryText, model.Primary.Enabled));
    }

    [Fact]
    public void Basic_mode_counts_the_recommended_tasks_even_if_they_are_off()
    {
        var model = SampleData.Model();
        foreach (var group in model.Tasks.Groups) group.IsOn = false;
        Assert.Equal(("6 to change", "3 to change", "2 to change"), (model.LoggingResult, model.PluginsResult, model.ReportsResult));
        Assert.Equal("Enable Basic Settings", model.PrimaryText);
        model.Page = ShellPage.Tasks;
        Assert.Equal("Nothing to apply", model.PrimaryText);
    }

    [Fact]
    public void Automatic_tuning_and_the_NvTopps_checkbox_are_the_same_thing()
    {
        var model = SampleData.Model();
        var row = model.Tasks.Rows.Single(r => r.HasOwnCheck);
        model.UsesAutomaticTuning = true;
        Assert.False(row.IsOn);
        Assert.Equal("2 to change", model.PluginsResult);
        row.IsOn = true;
        Assert.False(model.UsesAutomaticTuning);
    }

    [Fact]
    public void After_a_run_there_is_nothing_left_to_enable()
    {
        var model = SampleData.Model(applied: true);
        Assert.True(model.BasicDone);
        Assert.Equal(("Done", "Already enabled", false, true),
            (model.LoggingResult, model.PrimaryText, model.Primary.Enabled, model.Undo.Enabled));
    }

    [Fact]
    public void Automatic_Tuning_shows_both_sides()
    {
        var before = SampleData.Model();
        Assert.True(before.CanChangeTuning);
        Assert.StartsWith("Unchecked, ", before.TuningOffText);
        Assert.StartsWith("Checked, ", before.TuningOnText);
        // Already applied: it can't be picked anymore, so it says what there is and how to change it.
        var after = SampleData.Model(applied: true);
        Assert.False(after.CanChangeTuning);
        Assert.StartsWith("_NvTopps is off.", after.TuningOffText);
        Assert.Equal("To change this, undo all changes first.", after.TuningOnText);
    }

    [Fact]
    public void Nothing_can_be_pressed_while_it_works()
    {
        var model = SampleData.Model(applied: true);
        model.Busy = true;
        Assert.False(model.Primary.Enabled || model.Undo.Enabled || model.CanEdit || model.Tasks.Groups.Any(g => g.CanEdit));
    }
}

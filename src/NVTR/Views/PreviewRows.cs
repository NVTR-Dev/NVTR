// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.IO;
using Microsoft.Win32;

namespace NvidiaTelemetryReducer.Views
{
    // Turns what the engine's preview found into the rows of the list.
    internal static class PreviewRows
    {
        private const string NvTopps = "_NvTopps";

        // In the order they show up. The ones that are off by default go last.
        private static readonly (string Id, string Title, string Description)[] Bands =
        [
            ("1", "CONF files", "NVIDIA App's message bus log"),
            ("2", "JSON files", "Log levels in NVIDIA App"),
            ("3", "NVI installer files", "Log level of NVIDIA App's own installer"),
            ("4", "Driver service", "Log level of the driver's main service"),
            ("6", "Telemetry plugins", "Stops them loading, the files stay"),
            ("9", "Registry", "Log levels the driver sets when it installs"),
            ("10", "Telemetry address", "Where NVIDIA App sends its reports"),
            ("7", "INF files", "NV_DISP.CAT needs signing again after this"),
            ("5", "AI server", "Deletes two files, with a backup")
        ];

        // The longer explanation, for the tooltip.
        private static readonly Dictionary<string, string> Help = new()
        {
            ["1"] = "Sets \"LogLevel\": 1-6 to 0 in the NVIDIA App and driver .conf files.",
            ["2"] = "Sets \"logLevel\": 1-6 to 0 in .json files, and adds \"logLevel\": 0 next to \"logSizeLimit\" where it's missing.",
            ["3"] = "Sets \"LogLevel\" value=\"1-6\" to 0 in the installer .nvi files. Keeps the file encoding.",
            ["4"] = @"Sets -l 1-6 to -l 0 in Display.NvContainer\arguments.txt.",
            ["5"] = "Deletes McpServerPlugin.dll and NvAppMcpServer.exe, the NVIDIA App AI server. Backed up first.",
            ["6"] = "Stops NVIDIA's _NvGSTPlugin, _NvTopps and _DisplayDriverRAS telemetry plugins. Other NVIDIA plugins aren't touched.",
            ["7"] = "LogLevel 0 in the driver .INF, adds the missing LogLevel lines and sets -r -l # -p to 0. You'll need to re-sign NV_DISP.CAT.",
            ["9"] = @"LogLevel 0 for NvcDispCorePlugin and Watchdog, and -l 0 in the Watchdog\Session parameters. No .INF edits needed.",
            ["10"] = "Replaces prod.otel.kaizen.nvidia.com with 0.0.0.0 in NvTelemetry.json and NVIDIA App's config.json. Leaves ops-gx.nvidia.com alone."
        };

        // Same order as PluginCleanupMode.
        private static readonly string[] PluginModes = ["Don't load them", "Delete their files", "Do both"];

        // Everything, on or off: a task that's off still shows what it would do. So the preview has to be made with
        // every task and with _NvTopps in it.
        public static List<TaskGroup> Build(PreviewResult preview, IReadOnlyList<TaskItem> tasks, TargetScope scope,
            PluginCleanupMode pluginMode, bool stopNvTopps)
        {
            var groups = new List<TaskGroup>();
            foreach (var (id, title, description) in Bands)
            {
                var task = tasks.FirstOrDefault(t => t.Id == id);
                if (task == null || !AppliesTo(task, scope)) continue;

                var items = preview.Items.Where(i => i.TaskId == id).ToList();
                var group = new TaskGroup
                {
                    Id = id,
                    Title = title,
                    // The log and the guide call them by number.
                    Help = $"Task {id}. {Help[id]}",
                    Description = id != "6" ? description : pluginMode switch
                    {
                        PluginCleanupMode.DeleteDllsOnly => "Deletes their files, with a backup",
                        PluginCleanupMode.Both => "Stops them loading and deletes the files, with a backup",
                        _ => description
                    },
                    Modes = id == "6" ? PluginModes : [],
                    Mode = id == "6" ? (int)pluginMode : 0,
                    IsOn = task.Enabled
                };
                group.Add(id == "6" ? PluginRows(items, stopNvTopps) : Rows(items));
                groups.Add(group);
            }
            return groups;
        }

        public static bool AppliesTo(TaskItem task, TargetScope scope) =>
            !(task.IsPreInstallOnly && scope == TargetScope.AfterInstallOnly) &&
            !(task.IsPostInstallOnly && scope == TargetScope.PreInstallOnly);

        // Looks at the PC again after a run and says what happened to each row, instead of trusting that it all worked.
        public static void ShowResult(IReadOnlyList<TaskGroup> shown, IReadOnlyList<TaskGroup> now)
        {
            var found = now.SelectMany(g => g.Rows.Select(r => (Key: Key(g, r), Row: r)))
                .GroupBy(x => x.Key).ToDictionary(x => x.Key, x => x.First().Row);
            foreach (var group in shown)
            {
                foreach (var row in group.Rows.Where(r => r is { Active: true, State: RowState.WillChange or RowState.CantRead or RowState.Failed }))
                {
                    // Gone from the list: it was a file to delete, and it isn't there anymore.
                    row.State = !found.TryGetValue(Key(group, row), out var after) ? RowState.Changed
                        : after.State == RowState.AlreadySet ? RowState.Changed
                        : RowState.Failed;
                }
            }
        }

        private static (string, string) Key(TaskGroup group, ChangeRow row) => (group.Id, row.Key.ToUpperInvariant());

        private static ChangeRow[] Rows(List<PreviewItem> items)
        {
            var folders = Folders(items);
            return items.Select(i => Row(i, folders.GetValueOrDefault(i.Path))).ToArray();
        }

        // Several NVIDIA programs have a file with the same name, so those rows also say which one it is: the program,
        // plus as much of the path as it takes when that's the same too.
        private static Dictionary<string, string> Folders(List<PreviewItem> items)
        {
            var folders = new Dictionary<string, string>();
            foreach (var sameName in items.Where(i => i.Target == PreviewTarget.File).GroupBy(Name, StringComparer.OrdinalIgnoreCase))
            {
                var paths = sameName.Select(i => i.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (paths.Count == 1) continue;
                foreach (var program in paths.GroupBy(Program))
                {
                    var same = program.ToList();
                    int parts = 0;
                    if (program.Key.Length == 0 || same.Count > 1)
                    {
                        do parts++;
                        while (same.Select(p => EndOfFolder(p, parts)).Distinct(StringComparer.OrdinalIgnoreCase).Count() < same.Count);
                    }
                    foreach (string path in same)
                    {
                        folders[path] = string.Join(", ", new[] { program.Key, EndOfFolder(path, parts) }.Where(s => s.Length > 0));
                    }
                }
            }
            return folders;
        }

        private static string Program(string path)
        {
            if (path.Contains(@"\DriverStore\FileRepository\", StringComparison.OrdinalIgnoreCase)) return "Driver";
            const string company = @"\NVIDIA Corporation\";
            int start = path.LastIndexOf(company, StringComparison.OrdinalIgnoreCase);
            if (start < 0) return "";
            string rest = path[(start + company.Length)..];
            return rest.Contains('\\', StringComparison.Ordinal) ? rest[..rest.IndexOf('\\', StringComparison.Ordinal)] : "";
        }

        private static string EndOfFolder(string path, int parts) =>
            string.Join('\\', path.Split('\\')[..^1].TakeLast(parts));

        private static ChangeRow Row(PreviewItem item, string? folder)
        {
            var values = Values(item);
            return new ChangeRow
            {
                Key = $"{item.Path}|{item.ValueName}",
                Name = Name(item),
                Folder = folder,
                FullPath = item.ValueName == null ? item.Path : $@"{item.Path}\{item.ValueName}",
                Before = Short(values.Select(v => v.Before ?? "Not set"), item),
                After = Short(values.Select(v => v.After ?? "Deleted"), item),
                Details = Details(item, values),
                WhatIsMissing = WhatIsMissing(item),
                State = State(item.State)
            };
        }

        // One row per plugin, though it can be up to three registry values and a file.
        private static ChangeRow[] PluginRows(List<PreviewItem> items, bool stopNvTopps)
        {
            var rows = new List<ChangeRow>();
            foreach (var plugin in items.GroupBy(i => PluginName(i) ?? ""))
            {
                if (plugin.Key.Length == 0)
                {
                    rows.AddRange(Rows([.. plugin]));
                    continue;
                }

                var all = plugin.ToList();
                bool deletes = all.Any(i => i.Target == PreviewTarget.File);
                int pending = all.Count(i => i.State == PreviewState.WillChange);
                bool isNvTopps = plugin.Key == NvTopps;
                rows.Add(new ChangeRow
                {
                    Key = plugin.Key,
                    Name = plugin.Key,
                    FullPath = all[0].Path,
                    Before = pending > 0 || !all.TrueForAll(i => i.State == PreviewState.AlreadySet) ? "Loads" : "Doesn't load",
                    After = deletes ? "Deleted" : "Doesn't load",
                    Details = string.Join("\n\n", all.Select(i => Details(i, Values(i)))),
                    Values = Math.Max(pending, 1),
                    State = all.Exists(i => i.State == PreviewState.CantRead) ? RowState.CantRead
                        : pending > 0 ? RowState.WillChange
                        : State(all[0].State),
                    HasOwnCheck = isNvTopps,
                    IsOn = !isNvTopps || stopNvTopps,
                    Note = isNvTopps ? "Automatic Tuning might not work" : null,
                    NoteHelp = "On by default, like m_w_h's guide. There's less telemetry, but NVIDIA App's Automatic Tuning might not work, and the Performance tab can take about 10 seconds to show its numbers. If you'd rather keep Automatic Tuning, undo all changes, turn this off and apply again."
                });
            }
            // The one with its own checkbox last, away from the two without.
            return [.. rows.OrderBy(r => r.HasOwnCheck)];
        }

        private static string? PluginName(PreviewItem item)
        {
            string last = item.Target == PreviewTarget.File ? Path.GetFileNameWithoutExtension(item.Path) : LastOf(item.Path);
            return PluginRegistry.PluginsToStop(stopNvTopps: true)
                .FirstOrDefault(p => p.Equals(last, StringComparison.OrdinalIgnoreCase));
        }

        private static RowState State(PreviewState state) => state switch
        {
            PreviewState.WillChange => RowState.WillChange,
            PreviewState.AlreadySet => RowState.AlreadySet,
            PreviewState.CantRead => RowState.CantRead,
            _ => RowState.Unexpected
        };

        private static bool LacksTheSetting(PreviewItem item) =>
            item.State == PreviewState.Unexpected && (item.Target == PreviewTarget.File || item.ValueName != null);

        private static string WhatIsMissing(PreviewItem item) =>
            !LacksTheSetting(item) ? "Not found" : item.TaskId == "10" ? "No address" : "No log level";

        private static string LastOf(string path) => path[(path.LastIndexOf('\\') + 1)..];

        private static string Name(PreviewItem item)
        {
            if (item.Target == PreviewTarget.Task) return "The whole task";
            string last = LastOf(item.Path);
            // "Session" says nothing without the key it's in.
            if (item.Target == PreviewTarget.Registry && last == "Session") return $@"Watchdog\{last}";
            return item.OtherPaths.Count > 0 ? $"{last} and {item.OtherPaths.Count} more" : last;
        }

        private static List<PreviewValue> Values(PreviewItem item)
        {
            var values = item.Values.ToList();
            if (item.Target != PreviewTarget.Registry || values.Count == 0) return values;

            // The watchdog's one is a whole command line, and only its -l changes.
            if (item.AfterKind != RegistryValueKind.DWord)
            {
                return item.State == PreviewState.WillChange && values[0] is { Before: { } before, After: { } after }
                    ? TextChanges.Between(before, after)
                    : values;
            }
            return values.ConvertAll(v => new PreviewValue(
                v.Before == null ? null : $"{item.ValueName} = {v.Before}",
                v.After == null ? null : $"{item.ValueName} = {v.After}"));
        }

        private static string Short(IEnumerable<string> values, PreviewItem item)
        {
            if (item.Values is [{ After: null }]) return values.First() == "Deleted" ? "Deleted" : "Installed";
            var all = values.ToList();
            return all.Count switch
            {
                0 => "",
                1 => all[0],
                _ => $"{all[0]} (+{all.Count - 1})"
            };
        }

        private static string Details(PreviewItem item, List<PreviewValue> values)
        {
            var lines = new List<string> { item.Path };
            lines.AddRange(item.OtherPaths);
            if (item.Error != null) lines.Add(item.Error);
            if (LacksTheSetting(item)) lines.Add("It's there, but without the setting NVTR looks for. NVIDIA may have changed it.");
            foreach (var v in values)
            {
                lines.Add(v.Before == v.After ? v.Before ?? "" : $"{v.Before ?? "Not set"}  to  {v.After ?? "Deleted"}");
            }
            return string.Join("\n", lines);
        }
    }
}

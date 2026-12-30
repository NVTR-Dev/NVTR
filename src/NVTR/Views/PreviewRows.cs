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
        private const string X86 = @"\Program Files (x86)\";

        internal sealed record Task(string Id, string Title, string Short, string Text, string? Warning = null);

        // Named like in m_w_h's guide, in order of number. \u2011 is a hyphen that doesn't split a file name in two lines.
        internal static readonly Task[] Tasks =
        [
            new("1", "CONF files", "Log levels of NVIDIA App and the driver",
                "Sets \"LogLevel\" from 1-6 to 0 in NVIDIA App's and the driver's .conf files. At 0 only serious errors get logged."),
            new("2", "JSON files", "Log levels, added where they're missing",
                "Sets \"logLevel\" from 1-6 to 0 in the .json files, and adds \"logLevel\": 0 after \"logSizeLimit\" where it's missing. " +
                "In product\u2011config.json it changes \"level\" from \"debug\" to \"error\"."),
            new("3", "NVI files", "Log levels in the installer's .nvi files",
                "Sets \"LogLevel\" value=\"1-6\" to 0 in the .nvi files that NVIDIA's installer uses."),
            new("4", "Display.NvContainer arguments.txt", "Log level of the driver's container service",
                "Sets -l from 1-6 to 0, for the driver's container service."),
            new("5", "NVIDIA App AI server (MCP)", "Deletes its two files, backed up first",
                "Deletes McpServerPlugin.dll and NvAppMcpServer.exe, NVIDIA App's AI server. They get backed up first."),
            new("6", "Driver telemetry plugins", "Stops three optional ones",
                "_NvGSTPlugin is game session telemetry, _DisplayDriverRAS is NVIDIA services telemetry and _NvTopps does both driver diagnostics and telemetry. " +
                "\"Don't load them\" sets DisableLoad to 1 in the registry and the DLLs stay. Other NVIDIA plugins aren't touched."),
            new("7", "INF logging and Watchdog", "Log levels in the driver's .INF files",
                "Sets LogLevel from 1-6 to 0 in the driver's .INF files, adds it where it's missing and sets -r -l # -p to 0. " +
                "NV_DISP.CAT has to be re\u2011signed before you install it.", "Breaks the signature"),
            new("9", "Log levels in the registry", "What the driver's .INF files control",
                "Sets LogLevel to 0 for NvcDispCorePlugin and Watchdog, adds it where it's missing, and sets -l to 0 in Watchdog\\Session. " +
                "The driver's .INF files control these, but changing them here needs no re\u2011signing."),
            new("10", "Telemetry endpoint", "The main server NVIDIA App sends telemetry to",
                "Replaces prod.otel.kaizen.nvidia.com with 0.0.0.0 in NvTelemetry.json and in NVIDIA App's config.json. " +
                "Signed .js files and ops\u2011gx.nvidia.com aren't touched.")
        ];

        // Same order as PluginCleanupMode.
        internal static readonly string[] PluginModes = ["Don't load them", "Delete the DLLs", "Both"];

        // Everything, on or off: a task that's off still shows what it would do. So the preview has to be made with
        // every task and with _NvTopps in it.
        public static List<TaskGroup> Build(PreviewResult preview, IReadOnlyList<TaskItem> tasks, TargetScope scope,
            PluginCleanupMode pluginMode, bool stopNvTopps)
        {
            var groups = new List<TaskGroup>();
            foreach (var shown in Tasks)
            {
                var task = tasks.FirstOrDefault(t => t.Id == shown.Id);
                if (task == null || !AppliesTo(task, scope)) continue;

                var items = preview.Items.Where(i => i.TaskId == shown.Id).ToList();
                var group = Group(shown, task);
                if (shown.Id == "6") group.WithModes(PluginModes, (int)pluginMode);
                groups.Add(group.Add(shown.Id == "6" ? PluginRows(items, stopNvTopps) : Rows(items)));
            }
            return groups;
        }

        // With no installer folder there's nothing to look at yet, but the tasks can already be read and picked.
        public static List<TaskGroup> WithoutFolder(IReadOnlyList<TaskItem> tasks, TargetScope scope, PluginCleanupMode pluginMode)
        {
            var groups = Build(new PreviewResult([], new RunCounts(), [], null), tasks, scope, pluginMode, stopNvTopps: true);
            foreach (var group in groups) group.LookedAt = false;
            return groups;
        }

        internal static TaskGroup Group(Task shown, TaskItem task) => new()
        {
            Id = shown.Id,
            Title = shown.Title,
            Short = shown.Short,
            Where = task.IsPostInstallOnly ? "Installed only" : task.IsPreInstallOnly ? "Extracted only" : "Installed and extracted",
            Text = shown.Text,
            Warning = shown.Warning,
            IsOn = task.Enabled
        };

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
                    // NVIDIA App has the same folders in both, and the rest of the path is too long to see where they differ
                    if (same.Count == 2 && same.Count(p => p.Contains(X86, StringComparison.OrdinalIgnoreCase)) == 1)
                    {
                        foreach (string path in same) folders[path] = path.Contains(X86, StringComparison.OrdinalIgnoreCase) ? "x86" : program.Key;
                        continue;
                    }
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
                    // With the DLL still there it may be stopped already, so "Loads" could be wrong
                    Before = deletes && pending > 0 ? "Installed" : pending > 0 || !all.TrueForAll(i => i.State == PreviewState.AlreadySet) ? "Loads" : "Doesn't load",
                    After = deletes ? "Deleted" : "Doesn't load",
                    Details = string.Join("\n\n", all.Select(i => Details(i, Values(i)))),
                    Values = Math.Max(pending, 1),
                    State = all.Exists(i => i.State == PreviewState.CantRead) ? RowState.CantRead
                        : pending > 0 ? RowState.WillChange
                        : State(all[0].State),
                    CanBeKept = isNvTopps,
                    IsOn = !isNvTopps || stopNvTopps,
                    Note = isNvTopps ? "Automatic Tuning might not work" : null
                });
            }
            // The one that can be kept goes last.
            return [.. rows.OrderBy(r => r.CanBeKept)];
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
            !LacksTheSetting(item) ? "Not found" : item.TaskId == "10" ? "No endpoint" : "No log level";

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
            // All of them in an .nvi start the same, and with it the value didn't fit
            var all = values.Select(v => v.Replace("\"LogLevel\" value=", "value=", StringComparison.OrdinalIgnoreCase)).ToList();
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

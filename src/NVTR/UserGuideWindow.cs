// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Navigation;
using Microsoft.Win32;
using NvidiaTelemetryReducer.Views;

namespace NvidiaTelemetryReducer
{
    internal sealed class UserGuideWindow : ThemedWindow
    {
        private static readonly string GuideTitle = $"NVTR Exostenza Edition™ {AppInfo.AppVersion} user guide";

        // Plain text for Copy and Save, and the window gives it its looks: see BuildGuideDocument for what it understands.
        public static readonly string UserGuideText = $"""
{GuideTitle}

1. Quick start (Basic Mode)

- Close NVIDIA App and NVIDIA Control Panel.
- If you use Automatic Tuning in NVIDIA App, decide if you want to keep it:
  check "I use Automatic Tuning in NVIDIA App". Section 3, #6 has both sides.
- Click "Enable Basic Settings". This runs the 7 tasks that are on by default.
  NVTR makes a restore point first, unless you turn that off in Settings &
  About, and backs up every file and registry value it changes. NVIDIA's
  services stop while it works and start again when it's done.
- A driver or NVIDIA App update puts these files back, so run it again after
  updating either.
- To go back, click "Undo All Changes". The Activity Log shows what it
  restored.

2. Tasks

- Tasks lists every file and registry key NVTR would change on your PC, with its
  value now and after. Uncheck what you don't want and click "Apply". Click a
  task to read what it does, or leave the mouse on a row to see its full path.
- "What to change" picks between your installed driver and app, an extracted
  installer or both.
- For an NVIDIA installer you haven't installed yet, extract it with 7-Zip, pick
  "Extracted" and its folder, click "Apply" and run setup.exe from that
  folder. Then use Basic Mode: the telemetry plugins and the registry can only be
  changed once the driver is installed.
- Targets & Services shows what NVTR found on your PC, and if NVIDIA's services
  are running.
- Settings & About has the themes and the text size.
- Keyboard: Ctrl+Tab changes pages, Tab goes from one thing to the next, the
  arrows go through the choices and Space picks, checks or unchecks.

3. Task reference

NVIDIA's log levels go from 0 to 6. At 0 only the most serious errors get logged.
All tasks are on by default, except #5 and #7.

For what's installed and for extracted installers

- #1 CONF files: changes "LogLevel" from 1-6 to 0 in the .conf files of NVIDIA
  App and the driver.
- #2 JSON files: the same in .json files, and adds "logLevel": 0 after
  "logSizeLimit" where it's missing. In product-config.json it changes "level"
  from "debug" to "error".
- #3 NVI files: the same in the .nvi files that NVIDIA's installer uses.
- #4 arguments.txt: changes -l from 1-6 to 0 in Display.NvContainer, for the
  driver's container service.
- #10 Telemetry endpoint: replaces prod.otel.kaizen.nvidia.com with 0.0.0.0 in
  NvTelemetry.json and in NVIDIA App's www\assets\config\config.json. Signed .js
  files and ops-gx.nvidia.com aren't touched.

Only for what's installed

- #6 Telemetry plugins: stops _NvGSTPlugin, _NvTopps and _DisplayDriverRAS from
  loading. It can also delete their DLLs, or do both.
  _NvMsgBusBroadcast.dll and NvProfileUpdaterPlugin.dll aren't touched.
- About _NvTopps: stopping it means less telemetry, but NVIDIA App's Automatic
  Tuning might not work. In our tests (RTX 3070, driver 621.47) it never
  finished loading, and the Performance tab took about 10 seconds to show its
  numbers. Leaving it on keeps both working, and that plugin's telemetry too.
- To keep Automatic Tuning, undo all changes, check "I use Automatic Tuning in
  NVIDIA App" and apply again. It's on Basic Mode and in Tasks, and it's the same
  one.
- If you keep _NvTopps, leave #10 on for its telemetry. m_w_h's guide also says
  it has caused high CPU use and too many disk writes in the past.
- #9 Registry: sets LogLevel to 0 for NvcDispCorePlugin and Watchdog, and -l to 0
  in Watchdog\Session. The driver's .INF files control these, but changing
  them here needs no re-signing.
- #5 AI server (MCP), off by default: deletes McpServerPlugin.dll and
  NvAppMcpServer.exe, which are NVIDIA App's AI server. They get backed up first.

Only for extracted installers

- #7 INF files, off by default: changes LogLevel from 1-6 to 0 in the driver's
  .INF files, adds it to the log entries that don't have it and changes
  -r -l # -p to -r -l 0 -p. This breaks the driver's signature, so NV_DISP.CAT
  has to be re-signed before you install it.

4. Services and TrustedInstaller

- Services: NVTR stops NVDisplay.ContainerLocalSystem and NvContainerLocalSystem
  before changing installed files, because they can keep those files locked. It
  starts them again afterwards.
- TrustedInstaller: Windows doesn't let administrators change the driver's files
  in C:\Windows\System32\DriverStore\FileRepository. NVTR uses TrustedInstaller
  rights to change or delete files there, and drops them right after each one.

5. Saved settings, backups and logs

Everything is in %LocalAppData%\NvidiaTelemetryReducer.

- settings.json: your settings. They save on their own.
- nvtr.log: the log. When it goes over 2 MB, the old one becomes nvtr.old.log.
- changes.json: the list of changes that Undo uses. Don't edit or delete it.
- backups: a copy of what NVTR changed, in one folder per run. "Backups"
  opens it.
- If you used a very old version, its backups in %Temp%\NvidiaLogReducer_Backup
  are copied here the first time you open NVTR. The old folder stays as it is.

6. Reporting an issue

Click "Report an issue" and tell us what happened and how to make it happen
again. Keep "Hide my Windows username in file paths" checked if you're going to
share the report in public. Save it and post it on:

- GitHub: https://github.com/NVTR-Dev/NVTR
- Guru3D: https://forums.guru3d.com/threads/nvidia-telemetry-logging-reducer.462827/

7. Support NVTR

NVTR is free and always will be. Like our work? You can buy us a coffee through
GitHub Sponsors. Donations are split between Exostenza and Brian.

- Sponsor: https://github.com/sponsors/Exostenza

8. Credits and disclaimer

Developed by Exostenza and Brian (indep-arg). Technical information by m_w_h.

- m_w_h's guide: https://www.reddit.com/r/nvidia/comments/1ya4riv/game_ready_studio_driver_62147_faqdiscussion/19u49wxxko6w2/

Provided "as is", without warranty, under the GNU GPL v3 (see LICENSE and
NOTICE). Always keep backups, and don't edit .INF files unless you're going to
re-sign NV_DISP.CAT.
""";

        // The ones inside section 3. The numbered ones are easy to tell.
        internal static readonly HashSet<string> Subheadings = new(StringComparer.Ordinal)
        {
            "For what's installed and for extracted installers",
            "Only for what's installed",
            "Only for extracted installers"
        };

        public UserGuideWindow()
        {
            Title = "User guide";
            OpenOverOwner();

            var guide = TextArea(new RichTextBox
            {
                Document = BuildGuideDocument(UserGuideText),
                IsReadOnly = true,
                IsUndoEnabled = false,
                // Or the links would need Ctrl to work
                IsDocumentEnabled = true,
                Padding = new Thickness(11, 0, 11, 0)
            }, "User guide");
            guide.AddHandler(Hyperlink.RequestNavigateEvent, new RequestNavigateEventHandler((_, e) => Open(e.Uri.AbsoluteUri)));

            var close = MakeButton("Close", Close);
            close.IsCancel = true;
            Content = Page(guide, Text("Offline copy, always matches this version.", "Ui.Small"),
                MakeButton("Copy", Copy), MakeButton("Save a copy...", Save), close);
        }

        private void Copy()
        {
            try
            {
                Clipboard.SetText(UserGuideText);
                AskWindow.Show(this, "User guide copied to clipboard.", "Copied",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                AskWindow.Show(this, $"Could not copy to clipboard: {ex.Message}", "Couldn't copy it",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Save()
        {
            var dlg = new SaveFileDialog
            {
                Title = "Save User Guide",
                Filter = "Text Files (*.txt)|*.txt|All Files (*.*)|*.*",
                FileName = $"NVTR_USER_GUIDE_{AppInfo.AppVersion}.txt"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllText(dlg.FileName, UserGuideText, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
            catch (Exception ex)
            {
                AskWindow.Show(this, $"Failed to save file: {ex.Message}", "Couldn't save it",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // The first line is the title and "1. " starts a section. An empty line ends a paragraph, "- " starts a point and
        // lines that begin with spaces go on with it. A link always ends its line.
        private static FlowDocument BuildGuideDocument(string text)
        {
            var doc = new FlowDocument { TextAlignment = TextAlignment.Left };
            var blocks = Roomy(doc).Blocks;
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            Paragraph? open = null;
            List? points = null;
            foreach (string line in lines)
            {
                if (line.Length == 0)
                {
                    (open, points) = (null, null);
                }
                else if (line == lines[0] || (char.IsDigit(line[0]) && line.Contains(". ", StringComparison.Ordinal) && open == null))
                {
                    blocks.Add(Heading(line, line == lines[0] ? 25 : 16, line == lines[0] ? 0 : 24));
                }
                else if (Subheadings.Contains(line))
                {
                    blocks.Add(Heading(line, 14, 14));
                }
                else if (line.StartsWith("- ", StringComparison.Ordinal))
                {
                    if (points == null)
                    {
                        points = new List { MarkerStyle = TextMarkerStyle.Disc, Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(18, 0, 0, 0) };
                        blocks.Add(points);
                    }
                    open = new Paragraph { Margin = new Thickness(0, 0, 0, 4) };
                    points.ListItems.Add(new ListItem(open));
                    Write(open, line[2..]);
                }
                else if (open != null)
                {
                    Write(open, " " + line.TrimStart());
                }
                else
                {
                    open = new Paragraph { Margin = new Thickness(0, 6, 0, 0) };
                    blocks.Add(open);
                    Write(open, line);
                }
            }
            return doc;
        }

        private static Paragraph Heading(string text, double size, double top) => new(new Run(text))
        {
            FontSize = size,
            LineHeight = size switch { 25 => 32, 16 => 26, _ => 20 },
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, top, 0, 0)
        };

        private static void Write(Paragraph paragraph, string text)
        {
            int at = text.IndexOf("https://", StringComparison.Ordinal);
            if (at != 0) paragraph.Inlines.Add(new Run(at < 0 ? text : text[..at]));
            if (at < 0) return;
            var link = new Hyperlink(new Run(text[at..])) { NavigateUri = new Uri(text[at..]) };
            link.SetResourceReference(TextElement.ForegroundProperty, "Ui.Text");
            paragraph.Inlines.Add(link);
        }
    }
}

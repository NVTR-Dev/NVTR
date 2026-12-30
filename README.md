# NVTR EXOSTENZA EDITION™ (v0.10.0) — User Guide & Features Overview

NVTR cuts down the logging and telemetry of the NVIDIA driver and NVIDIA App.
It keeps a backup of what it changes, so you can undo it. It follows
[m_w_h's guide](https://www.reddit.com/r/nvidia/comments/1ya4riv/game_ready_studio_driver_62147_faqdiscussion/19u49wxxko6w2/)
on r/nvidia.

You need 64-bit Windows and the .NET 10 Desktop Runtime (x64). Get NVTR from the
[latest release](https://github.com/NVTR-Dev/NVTR/releases/latest).

## 1. Quick start (Basic Mode)

1. Close NVIDIA App and NVIDIA Control Panel.
2. Run NVTR as administrator.
3. If you use Automatic Tuning in NVIDIA App, decide if you want to keep it: check
   "I use Automatic Tuning in NVIDIA App".
   [Both sides are here](#_nvtopps-and-automatic-tuning).
4. Click "Enable Basic Settings".

This runs the 7 tasks that are on by default. NVTR makes a restore point first,
unless you turn that off in Settings & About. NVIDIA's services stop while it
works and start again when it's done.

**After updating the driver or NVIDIA App**, run it again. Updates put NVIDIA's
files back.

**To go back**, click "Undo All Changes". The Activity Log shows what was
restored.

## 2. Tasks

**Tasks** lists every file and registry key NVTR would change on your PC, with
its value now and after. Uncheck what you don't want and click "Apply". Click a
task to read what it does, or leave the mouse on a row to see its full path.

"What to change" picks between your installed driver and app, an extracted
installer or both. For an NVIDIA installer you haven't installed yet:

1. Extract the installer to a folder, for example with 7-Zip.
2. Pick "Extracted" and that folder, and click "Apply".
3. Run `setup.exe` from the same folder.
4. Use Basic Mode afterwards. The telemetry plugins and the registry can only be
   changed once the driver is installed.

**Settings & About** has the theme (Light, Dark or Onyx, which is pure black for
OLED screens) and the text size.

## 3. Task reference

NVIDIA's log levels go from 0 to 6. At 0 it only logs the most serious errors.

| Task | What it does | Works on | Default |
|---|---|---|---|
| **#1** CONF files | Sets the log level to 0 in `.conf` files | Installed, installer | On |
| **#2** JSON files | Same for `.json` files. Adds `logLevel` where it's missing, and changes `debug` to `error` in `product-config.json` | Installed, installer | On |
| **#3** NVI files | Same for `.nvi` files | Installed, installer | On |
| **#4** arguments.txt | Sets the log level (`-l`) to 0 in `arguments.txt`, for the driver's container service | Installed, installer | On |
| **#5** AI server (MCP) | Removes NVIDIA App's AI server: `McpServerPlugin.dll` and `NvAppMcpServer.exe` | Installed | Off |
| **#6** Telemetry plugins | Stops `_NvGSTPlugin`, `_NvTopps` and `_DisplayDriverRAS` from loading | Installed | On |
| **#7** INF files | Sets the log levels to 0 in the driver's `.inf` files | Installer | Off |
| **#9** Registry | Sets the log levels to 0 in the registry, without touching `.inf` files | Installed | On |
| **#10** Telemetry endpoint | Replaces `prod.otel.kaizen.nvidia.com` with `0.0.0.0` in `NvTelemetry.json` and NVIDIA App's `www\assets\config\config.json` | Installed, installer | On |

Some details:

- **#6** keeps the DLLs by default. It can also delete them, or do both.
  It leaves `_NvMsgBusBroadcast.dll` and `NvProfileUpdaterPlugin.dll` alone,
  because NVIDIA uses them for other things.
- **#7** breaks the driver's signature. Only use it if you know how to re-sign
  `NV_DISP.CAT` before installing.
- **#10** doesn't touch `ops-gx.nvidia.com`, which doesn't seem to be telemetry.

### _NvTopps and Automatic Tuning

It's up to you:

- **Stopped (the default):** less telemetry, but Automatic Tuning in NVIDIA App
  might not work. In our tests with an RTX 3070 and driver 621.47 it never
  finished loading, and the Performance tab took about 10 seconds to show its
  numbers.
- **Left on:** both work as usual, but so does that plugin's telemetry, so leave
  #10 on. m_w_h's guide also says `_NvTopps` has caused high CPU use and too many
  disk writes in the past.

To keep Automatic Tuning:

1. Undo all changes, if you already ran NVTR.
2. Check "I use Automatic Tuning in NVIDIA App", on Basic Mode or in Tasks.
3. Apply again.

## 4. Service handling & TrustedInstaller (v0.10.0)

- **Services:** NVTR stops `NVDisplay.ContainerLocalSystem` and
  `NvContainerLocalSystem` before changing installed files, because they can keep
  those files locked. It starts them again afterwards.
- **TrustedInstaller:** Windows doesn't let administrators change the driver's
  files in `C:\Windows\System32\DriverStore\FileRepository`. NVTR uses
  TrustedInstaller rights to change or delete files there, and drops them right
  after each one.

## 5. Saved settings, backups & logs

Everything is in `%LocalAppData%\NvidiaTelemetryReducer`:

- `settings.json`: your settings. They save on their own.
- `nvtr.log`: the log. When it goes over 2 MB, the old one becomes `nvtr.old.log`.
- `changes.json`: the list of changes that Undo uses. Don't edit or delete it.
- `backups\`: a copy of what NVTR changed, in one folder per run.

If you used a very old version, its backups in `%Temp%\NvidiaLogReducer_Backup`
are copied here the first time you open NVTR.

## 6. Reporting an issue

1. Click "Report an issue".
2. Tell us what happened and how to make it happen again.
3. Keep "Hide my Windows username in file paths" checked if you're going to
   share the report in public.
4. Save the report and post it on
   [GitHub](https://github.com/NVTR-Dev/NVTR/issues) or
   [Guru3D](https://forums.guru3d.com/threads/nvidia-telemetry-logging-reducer.462827/).

For security problems, see [SECURITY.md](SECURITY.md).

## 7. Support NVTR

Like our work? You can [buy us a coffee](https://github.com/sponsors/Exostenza)
through GitHub Sponsors.

NVTR is free and always will be. Donations are split between Exostenza and Brian.

## 8. Attribution & disclaimer

Developed by Exostenza and Brian (indep-arg) | Technical information: m_w_h

Original source: https://www.reddit.com/r/nvidia/comments/1ya4riv/game_ready_studio_driver_62147_faqdiscussion/19u49wxxko6w2/

NVTR is free software under the GNU GPL v3 and comes with no warranty. See
[LICENSE](LICENSE) and [NOTICE](NOTICE).

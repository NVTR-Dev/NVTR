// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NvidiaTelemetryReducer
{
    internal static class PluginRegistry
    {
        internal const string ContainerServiceKey = @"SYSTEM\CurrentControlSet\Services\NVDisplay.ContainerLocalSystem";
        internal const string SessionConfigKey = ContainerServiceKey + @"\Parameters\Session";

        // Where the container reads plugin DisableLoad from. The first two are the guide's. The session container
        // (started by the watchdog with -cfg ...\Parameters\Session) only reads the third one, and on newer drivers
        // that's where _NvGSTPlugin loads from (issue #21).
        internal static readonly string[] PluginRegistryRoots =
        {
            ContainerServiceKey,
            ContainerServiceKey + @"\Parameters\LocalSystem",
            SessionConfigKey
        };

        // Older drivers (seen on 596.36) have the same keys right under the service, without Parameters.
        internal const string OldSessionConfigKey = ContainerServiceKey + @"\Session";

        internal static readonly string[] OldPluginRegistryRoots =
        {
            ContainerServiceKey,
            ContainerServiceKey + @"\LocalSystem",
            OldSessionConfigKey
        };

        // The service's own command line says which ones it reads. Looking for the keys isn't enough: going back to an
        // older driver leaves the ones from the newer driver there, and the other way around.
        internal static bool UsesOldKeys(RegistryKey hive)
        {
            using var service = hive.OpenSubKey(ContainerServiceKey);
            return service?.GetValue("ImagePath", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string command &&
                Regex.IsMatch(command, @"-cfg\s+""?NVDisplay\.ContainerLocalSystem\\LocalSystem\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        internal static string[] RootsFor(RegistryKey hive) => UsesOldKeys(hive) ? OldPluginRegistryRoots : PluginRegistryRoots;

        // Where the log levels of #9 are
        internal static string LocalSystemKey(RegistryKey hive) => RootsFor(hive)[1];

        internal static bool IsSessionKey(string key) =>
            key.Equals(SessionConfigKey, StringComparison.OrdinalIgnoreCase) || key.Equals(OldSessionConfigKey, StringComparison.OrdinalIgnoreCase);

        // A plugin key NVTR created, plus the session's if that's its parent, since NVTR creates that one too
        // when it's missing. Nothing else above it ever gets touched.
        internal static IEnumerable<string> EmptyKeysToRemove(string subKeyPath)
        {
            yield return subKeyPath;
            int cut = subKeyPath.LastIndexOf('\\');
            if (cut > 0 && IsSessionKey(subKeyPath[..cut]))
            {
                yield return subKeyPath[..cut];
            }
        }

        // _NvTopps is in the guide, so it's stopped by default. Side effects in NVIDIA App: Automatic Tuning never
        // finishes loading, and the Performance tab shows N/A for ~10 s. Users can keep it running.
        internal static string[] PluginsToStop(bool stopNvTopps) => stopNvTopps
            ? new[] { "_NvGSTPlugin", "_NvTopps", "_DisplayDriverRAS" }
            : new[] { "_NvGSTPlugin", "_DisplayDriverRAS" };
    }
}

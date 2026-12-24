// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace NvidiaTelemetryReducer
{
    internal static class SystemInfo
    {
        // Windows 11 still says "Windows 10" in ProductName. Build 22000 is the first 11 build.
        internal static string FixWindowsProductName(string product, string build)
        {
            if (int.TryParse(build, out int b) && b >= 22000 && product.StartsWith("Windows 10", StringComparison.OrdinalIgnoreCase))
            {
                return "Windows 11" + product["Windows 10".Length..];
            }
            return product;
        }

        internal static string ReadWindowsBuildInfo()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                if (key == null) return "(registry key unavailable)";
                string product = key.GetValue("ProductName")?.ToString() ?? "Windows";
                string displayVer = key.GetValue("DisplayVersion")?.ToString() ?? "";
                string build = key.GetValue("CurrentBuild")?.ToString() ?? "";
                string ubr = key.GetValue("UBR")?.ToString() ?? "";
                return $"{FixWindowsProductName(product, build)} {displayVer} (Build {build}.{ubr})".Trim();
            }
            catch (Exception ex)
            {
                return $"(error: {ex.Message})";
            }
        }

        internal static List<string> ReadNvidiaDriverInfo()
        {
            var results = new List<string>();
            try
            {
                foreach (var (desc, ver, date) in NvidiaAdapters(Registry.LocalMachine))
                {
                    results.Add($"{desc ?? "(unknown)"} | DriverVersion={ver ?? "(unknown)"} | DriverDate={date ?? "(unknown)"}");
                }
            }
            catch (Exception ex)
            {
                results.Add($"(error reading display adapter info: {ex.Message})");
            }

            if (results.Count == 0) results.Add("(no NVIDIA display adapter entry found)");
            return results;
        }

        // null if it can't tell. Sorted and without repeats: two cards usually share a driver, and the order can change.
        internal static string? ReadNvidiaDriverVersion(RegistryKey? hive = null)
        {
            try
            {
                var versions = NvidiaAdapters(hive ?? Registry.LocalMachine)
                    .Select(a => a.Version)
                    .Where(v => !string.IsNullOrWhiteSpace(v))
                    .Distinct()
                    .Order(StringComparer.Ordinal)
                    .ToList();
                return versions.Count == 0 ? null : string.Join(", ", versions);
            }
            catch
            {
                return null;
            }
        }

        // Without the "NVIDIA" in front. null if it can't tell.
        internal static string? ReadNvidiaCards(RegistryKey? hive = null)
        {
            try
            {
                var names = NvidiaAdapters(hive ?? Registry.LocalMachine)
                    .Select(a => a.Desc?.Replace("NVIDIA ", "", StringComparison.OrdinalIgnoreCase).Trim())
                    .Where(n => !string.IsNullOrEmpty(n))
                    .Distinct()
                    .ToList();
                return names.Count == 0 ? null : string.Join(", ", names);
            }
            catch
            {
                return null;
            }
        }

        // Windows says 32.0.16.2147 and NVIDIA says 621.47: it's the last five digits.
        internal static string NvidiaVersion(string windowsVersion) => string.Join(", ", windowsVersion.Split(", ").Select(v =>
        {
            string digits = string.Concat(v.Split('.').TakeLast(2));
            return v.Count(c => c == '.') == 3 && digits.Length >= 5 && digits.All(char.IsAsciiDigit)
                ? $"{digits[^5..^2]}.{digits[^2..]}"
                : v;
        }));

        private static List<(string? Desc, string? Version, string? Date)> NvidiaAdapters(RegistryKey hive)
        {
            const string displayClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
            var adapters = new List<(string?, string?, string?)>();
            using var root = hive.OpenSubKey(displayClass);
            if (root == null) return adapters;

            foreach (string subName in root.GetSubKeyNames())
            {
                if (subName.Length != 4 || !subName.All(char.IsDigit)) continue;
                using var dev = root.OpenSubKey(subName);
                if (dev == null) continue;
                string provider = dev.GetValue("ProviderName")?.ToString() ?? "";
                if (!provider.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) continue;
                adapters.Add((dev.GetValue("DriverDesc")?.ToString(), dev.GetValue("DriverVersion")?.ToString(),
                    dev.GetValue("DriverDate")?.ToString()));
            }
            return adapters;
        }
    }
}

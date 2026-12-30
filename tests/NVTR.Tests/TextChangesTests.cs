// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using NvidiaTelemetryReducer;

namespace NVTR.Tests;

public sealed class TextChangesTests
{
    [Fact]
    public void One_line_is_quick_with_a_lot_of_spaces()
    {
        Assert.Equal("a b c", TextChanges.OneLine(" a \r\n   b\n\n c "));
        var time = System.Diagnostics.Stopwatch.StartNew();
        TextChanges.OneLine("\"logLevel\"" + new string(' ', 200_000) + ": 0");
        Assert.True(time.Elapsed.TotalSeconds < 1, $"{time.Elapsed}");
    }

    private static string Edit(string id, string text) => id switch
    {
        "1" => TextEdits.Conf(text),
        "2" => TextEdits.Json(text, "x.json"),
        "2p" => TextEdits.Json(text, "product-config.json"),
        "3" => TextEdits.Nvi(text),
        "4" => TextEdits.Arguments(text),
        "7" => TextEdits.Inf(text),
        "10" => TextEdits.TelemetryEndpoint(text),
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    // Expected as "before -> after", "+ after" for an added line. Everything runs with LF and CRLF.
    public static TheoryData<string, string, string[]> Edits => new()
    {
        { "1", "{\n  \"LogLevel\": 4,\n  \"a\": 1\n}\n", ["\"LogLevel\": 4 -> \"LogLevel\": 0"] },
        { "1", "{\"a\":1,\"LogLevel\":6,\"b\":{\"LogLevel\" : 2}}", ["\"LogLevel\":6 -> \"LogLevel\":0", "\"LogLevel\" : 2 -> \"LogLevel\" : 0"] },
        { "1", "{ \"LogLevel\":\n    3 }", ["\"LogLevel\": 3 -> \"LogLevel\": 0"] },
        { "2", "{\n  \"logSizeLimit\": 10,\n  \"a\": 1\n}\n", ["+ \"logLevel\": 0"] },
        // The last line gets a comma, which nobody needs to see. Nor the space it adds.
        { "2", "{\n\t\"logSizeLimit\": 10\n}", ["+ \"logLevel\": 0"] },
        { "2", "{\n\t\"logSizeLimit\":10\n}", ["+ \"logLevel\": 0"] },
        { "2", "[\n{\n\"logSizeLimit\": 1,\n\"logLevel\": 5\n},\n{\n\"logSizeLimit\": 1\n},\n{\n\"logSizeLimit\": 1\n},\n{ \"LogLevel\": 2 }\n]\n",
            ["\"logLevel\": 5 -> \"logLevel\": 0", "+ \"logLevel\": 0", "+ \"logLevel\": 0", "\"LogLevel\": 2 -> \"LogLevel\": 0"] },
        // Added line right before a changed one.
        { "2", "{\n\"logSizeLimit\": 1\n}\n\"logLevel\": 4\n", ["+ \"logLevel\": 0", "\"logLevel\": 4 -> \"logLevel\": 0"] },
        { "2p", "{ \"level\": \"debug\", \"logLevel\": 3 }", ["\"level\": \"debug\" -> \"level\": \"error\"", "\"logLevel\": 3 -> \"logLevel\": 0"] },
        { "3", "<string name=\"LogLevel\" value=\"4\"/>\n<x \"LogLevel\" value = \"6\"/>\n",
            ["\"LogLevel\" value=\"4\" -> \"LogLevel\" value=\"0\"", "\"LogLevel\" value = \"6\" -> \"LogLevel\" value = \"0\""] },
        { "4", "-f\nx.log\n-l\n3\n-r\n", ["-l 3 -> -l 0"] },
        { "4", " -l \n 3 ", ["-l 3 -> -l 0"] },
        { "7", "  HKR,,LogLevel,%REG_DWORD%,0x00000004\nHKR,,P,,\"-r -l 3 -p 1\"\n",
            ["HKR,,LogLevel,%REG_DWORD%,0x00000004 -> HKR,,LogLevel,%REG_DWORD%,0x00000000", "-l 3 -> -l 0"] },
        { "7", "HKR,\"W\",LogFile,,\"x\"\nHKR,\"W\",P,,\"-r -l 3 -p\"\n",
            ["+ HKR,\"W\",LogLevel,%REG_DWORD%,0x00000000", "-l 3 -> -l 0"] },
        { "10", "{\"u\":\"https://PROD.otel.kaizen.nvidia.com/v1\",\"o\":\"prod.otel.kaizen.nvidia.com\"}",
            ["PROD.otel.kaizen.nvidia.com -> 0.0.0.0", "prod.otel.kaizen.nvidia.com -> 0.0.0.0"] },
        { "10", "{\n  \"u\": \"prod.otel.kaizen.nvidia.com:443\"\n}", ["prod.otel.kaizen.nvidia.com -> 0.0.0.0"] }
    };

    [Theory]
    [MemberData(nameof(Edits))]
    public void Shows_only_what_the_edit_changed(string id, string text, string[] expected)
    {
        foreach (string before in new[] { text, text.Replace("\n", "\r\n", StringComparison.Ordinal) })
        {
            Assert.Equal(expected, TextChanges.Between(before, Edit(id, before))
                .Select(v => v.Before == null ? "+ " + v.After : $"{v.Before} -> {v.After}"));
        }
    }

    [Fact]
    public void Also_works_on_a_single_registry_value() =>
        Assert.Equal(new PreviewValue("-l 3", "-l 0"),
            Assert.Single(TextChanges.Between(@"-f C:\x-l 5\a.log -r -l 3 -p 100", @"-f C:\x-l 5\a.log -r -l 0 -p 100")));

    [Fact]
    public void Edits_it_does_not_know_still_show_up() =>
        Assert.Equal(new[] { new PreviewValue("a b", "a b c"), new PreviewValue("x", null) }, TextChanges.Between("a b\nx", "a b c"));
}

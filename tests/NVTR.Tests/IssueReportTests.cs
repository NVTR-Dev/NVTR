using NvidiaTelemetryReducer;

namespace NVTR.Tests;

public class IssueReportTests
{
    [Theory]
    [InlineData(@"""PreInstallPath"": ""C:\\Users\\bob\\Downloads\\621.47""", @"""PreInstallPath"": ""C:\\Users\\<USER>\\Downloads\\621.47""")]
    [InlineData(@"D:\Users\Bob Smith\a.conf updated", @"D:\Users\<USER>\a.conf updated")]
    [InlineData(@"""C:\\Users\\bob""", @"""C:\\Users\\<USER>""")]
    [InlineData(@"C:\Users\Public\a.conf", @"C:\Users\Public\a.conf")]
    [InlineData(@"C:\Program Files\NVIDIA Corporation\a.conf", @"C:\Program Files\NVIDIA Corporation\a.conf")]
    public void Nobody_s_name_stays_in_a_path(string text, string expected) =>
        Assert.Equal(expected, IssueReport.ScrubSensitivePaths(text));

    [Fact]
    public void Neither_does_the_current_user_s()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (string path in new[] { profile, profile + @"\a.conf", profile.Replace(@"\", @"\\", StringComparison.Ordinal) + @"\\a.conf" })
            Assert.DoesNotContain(Environment.UserName, IssueReport.ScrubSensitivePaths(path), StringComparison.OrdinalIgnoreCase);
    }
}

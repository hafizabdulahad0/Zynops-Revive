using FluentAssertions;
using ZynOps.Revive.Core.Utilities;

namespace ZynOps.Revive.UnitTests;

public sealed class FormatHelperTests
{
    [Theory]
    [InlineData(512UL, "512 B")]
    [InlineData(1024UL, "1 KB")]
    [InlineData(1048576UL, "1 MB")]
    [InlineData(1073741824UL, "1 GB")]
    [InlineData(1099511627776UL, "1 TB")]
    public void FormatBytes_FormatsExpectedUnits(ulong input, string expected)
    {
        FormatHelper.FormatBytes(input).Should().Be(expected);
    }

    [Fact]
    public void FormatUptime_FormatsDaysHoursMinutes()
    {
        FormatHelper.FormatUptime(new TimeSpan(2, 5, 14, 0)).Should().Be("2d 5h 14m");
        FormatHelper.FormatUptime(new TimeSpan(0, 3, 22, 0)).Should().Be("3h 22m");
        FormatHelper.FormatUptime(new TimeSpan(0, 0, 12, 45)).Should().Be("12m 45s");
    }

    [Fact]
    public void FormatFrequencyMhz_FormatsGhzAndMhz()
    {
        FormatHelper.FormatFrequencyMhz(2800).Should().Be("2.80 GHz");
        FormatHelper.FormatFrequencyMhz(800).Should().Be("800 MHz");
        FormatHelper.FormatFrequencyMhz(0).Should().Be("Unknown");
    }
}

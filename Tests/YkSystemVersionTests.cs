using YK_Ethercat;

namespace Tests;

public sealed class YkSystemVersionTests
{
    [Theory]
    [InlineData(1533u, "V1.5.3.3")]
    [InlineData(1530u, "V1.5.3.0")]
    [InlineData(1000u, "V1.0.0.0")]
    [InlineData(1602u, "V1.6.0.2")]
    [InlineData(0u, "V0.0.0.0")]
    public void VersionEncoding_PreservesAllFourDecimalComponents(uint value, string expected)
    {
        Assert.Equal(expected, YkSystem.FormatVersion(value));
    }
}

using Hardware.Models;

namespace Tests;

public sealed class YkIoAddressTests
{
    [Theory]
    [InlineData("I0000.00", false, 0u)]
    [InlineData("I0001.00", false, 16u)]
    [InlineData("I0002.00", false, 100u)]
    [InlineData("I0002.31", false, 103u)]
    [InlineData("Q0000.00", true, 8u)]
    [InlineData("Q0001.00", true, 40u)]
    [InlineData("Q0002.00", true, 200u)]
    [InlineData("Q0002.31", true, 203u)]
    public void RuntimeAddress_NumbersInputAndOutputCardsIndependently(string id, bool output, uint expected)
    {
        var locations = new List<YkIoByteLocation>();
        for (uint offset = 0; offset < 4; offset++)
        {
            // 前两张仅输入、第三张仅输出；同一混合模块分别参与各自方向的编号。
            locations.Add(new(offset, false, 0, 1, 10, 0));
            locations.Add(new(16 + offset, false, 0, 1, 11, 0));
            locations.Add(new(8 + offset, true, 0, 1, 20, 0));
            locations.Add(new(100 + offset, false, 0, 1, 30, 0));
            locations.Add(new(40 + offset, true, 0, 1, 30, 0));
            locations.Add(new(200 + offset, true, 0, 1, 40, 0));
        }
        locations.Add(new(300, output, 0, 3, 1, 0)); // 驱动器 IO 不应占用任一方向的板卡号。
        locations.Reverse(); // 不能依赖 SDK 扫描结果的排列顺序。
        Assert.Equal(expected, YkIoAddress.ResolveRuntimeByte(locations, YkIoAddress.Parse(id, output), output));
        Assert.Throws<InvalidOperationException>(() => YkIoAddress.ResolveRuntimeByte(locations, new(3, 0, 0), output));
    }

    [Fact]
    public void HardwareLookup_DiscoversSparseAddressesAcrossFullSdkRangeAndCachesWithinConnection()
    {
        using var hardware = new SparseIoHardware();
        Assert.Equal(500u, hardware.ResolveIoByte(YkIoAddress.Parse("I0001.00", false), false));
        Assert.Equal(403u, hardware.ResolveIoByte(YkIoAddress.Parse("Q0001.31", true), true));
        Assert.Equal(1024, hardware.LocationReads);
        hardware.Disconnect(); // 无 SDK 连接，重新映射仍必须使缓存失效。
        Assert.Equal(100u, hardware.ResolveIoByte(YkIoAddress.Parse("I0000.00", false), false));
        Assert.Equal(2048, hardware.LocationReads);
    }

    private sealed class SparseIoHardware : Hardware.Controllers.YkEthercatHardware
    {
        public int LocationReads;
        protected override YkIoByteLocation? ReadIoLocation(uint index, bool output)
        {
            LocationReads++;
            uint[] starts = output ? [200, 400] : [100, 500];
            for (uint card = 0; card < starts.Length; card++)
                if (index >= starts[card] && index < starts[card] + 4)
                    return new(index, output, 0, 1, 10 + card, 0);
            // 驱动器 IO 不占用板卡编号，即使其物理从站顺序更靠前。
            return index == 0 ? new(index, output, 0, 3, 1, 0) : null;
        }
    }

    [Theory]
    [InlineData("I0000.00", false, 0, 0u, 0u)]
    [InlineData("I0000.07", false, 0, 0u, 7u)]
    [InlineData("I0000.08", false, 0, 1u, 0u)]
    [InlineData("I0000.16", false, 0, 2u, 0u)]
    [InlineData("I0000.24", false, 0, 3u, 0u)]
    [InlineData("I0000.31", false, 0, 3u, 7u)]
    [InlineData("I0001.00", false, 1, 0u, 0u)]
    [InlineData("Q0000.24", true, 0, 3u, 0u)]
    [InlineData("Q0000.31", true, 0, 3u, 7u)]
    [InlineData("Q0001.31", true, 1, 3u, 7u)]
    public void Parse_PreservesConfirmedBoardLocalAddressRules(string id, bool output, int board, uint bytes, uint bit)
        => Assert.Equal(new YkIoAddress(board, bytes, bit), YkIoAddress.Parse(id, output));

    [Fact]
    public void RuntimeAddress_UsesActualBoardLocationsAndSeparateInputOutputOffsets()
    {
        var locations = new List<YkIoByteLocation>();
        for (uint offset = 0; offset < 4; offset++)
        {
            locations.Add(new(offset, false, 0, 1, 10, 0));
            locations.Add(new(8 + offset, false, 0, 1, 11, 0));
            locations.Add(new(16 + offset, true, 0, 1, 10, 0));
            locations.Add(new(40 + offset, true, 0, 1, 11, 0));
        }
        Assert.Equal(3u, YkIoAddress.ResolveRuntimeByte(locations, YkIoAddress.Parse("I0000.31", false), false));
        Assert.Equal(8u, YkIoAddress.ResolveRuntimeByte(locations, YkIoAddress.Parse("I0001.00", false), false));
        Assert.Equal(40u, YkIoAddress.ResolveRuntimeByte(locations, YkIoAddress.Parse("Q0001.00", true), true));
        locations.RemoveAll(item => item.RuntimeByte == 3 && !item.IsOutput);
        Assert.Throws<InvalidOperationException>(() => YkIoAddress.ResolveRuntimeByte(locations, YkIoAddress.Parse("I0000.31", false), false));
        Assert.Throws<InvalidOperationException>(() => YkIoAddress.ResolveRuntimeByte(locations, new(8, 0, 0), false));
        Assert.Throws<ArgumentException>(() => YkIoAddress.Parse("I0000.32", false));
        Assert.Throws<ArgumentException>(() => YkIoAddress.Parse("Q0000.00", false));
    }
}

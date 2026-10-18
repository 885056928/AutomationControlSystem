using System.Globalization;
using YK_Ethercat.Library;

namespace Hardware.Models;

/// <summary>优易控配置中的板卡序号与卡内字节/位，不直接当作 Runtime 全局地址。</summary>
public sealed record YkIoAddress(int BoardNo, uint ByteIndex, uint BitOffset)
{
    public static YkIoAddress Parse(string id, bool output)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length != 8 || id[0] != (output ? 'Q' : 'I') || id[5] != '.'
            || !int.TryParse(id.AsSpan(1, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var board)
            || !uint.TryParse(id.AsSpan(6, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var point) || point > 31)
            throw new ArgumentException($"优易控 IO 编号无效：{id}，应为 {(output ? "Q" : "I")}0000.00～31。");
        // 用户确认的优易控卡内布局：0～7→字节0，8～15→1，16～23→2，24～31→4；字节3不使用。
        return new(board, point < 24 ? point / 8 : 4, point % 8);
    }
    public static uint ResolveRuntimeByte(IReadOnlyList<YkIoByteLocation> locations, YkIoAddress address, bool output)
    {
        var cardLocations = locations.Where(item => item.PhysicalType != (int)YKE_DIO_PHY.YKE_DIO_PHY_EBUS_DRV).ToArray();
        // 板卡按 Runtime 物理位置排序，输入/输出共用同一张卡的身份；不把驱动器 IO 算作 IO 板卡。
        var cards = cardLocations.Select(item => (item.Master, item.PhysicalType, item.Station, item.Module)).Distinct()
            .OrderBy(item => item.Master).ThenBy(item => item.PhysicalType).ThenBy(item => item.Station).ThenBy(item => item.Module).ToArray();
        if (address.BoardNo < 0 || address.BoardNo >= cards.Length) throw new InvalidOperationException($"Runtime 中找不到 IO 板卡 {address.BoardNo}。");
        var card = cards[address.BoardNo];
        var bytes = cardLocations.Where(item => (item.Master, item.PhysicalType, item.Station, item.Module) == card && item.IsOutput == output).ToArray();
        if (bytes.Length == 0) throw new InvalidOperationException($"IO 板卡 {address.BoardNo} 没有配置{(output ? "输出" : "输入")}映射。");
        var runtimeByte = checked(bytes.Min(item => item.RuntimeByte) + address.ByteIndex);
        // 目标必须仍属于同一张卡，禁止卡内偏移越界后落到下一张板卡。
        if (!bytes.Any(item => item.RuntimeByte == runtimeByte)) throw new InvalidOperationException($"IO 板卡 {address.BoardNo} 的卡内字节 {address.ByteIndex} 没有 Runtime 映射。");
        return runtimeByte;
    }
}

/// <summary>SDK 回读的一个全局 IO 字节及其物理归属。</summary>
public sealed record YkIoByteLocation(uint RuntimeByte, bool IsOutput, int Master, int PhysicalType, uint Station, uint Module);

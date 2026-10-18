using YK_Ethercat.Library;

namespace YK_Ethercat.Controls.Core;

internal static class YkValidation
{
    internal static void Axis(uint index)
    {
        if (index >= (uint)YKE_SYSTEM_DEFINE.YKE_AXIS_NUM) throw new ArgumentOutOfRangeException(nameof(index));
    }
    internal static void Finite(double value, string name)
    {
        if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(name, "数值必须有限。");
    }
    internal static void EnumValue<T>(T value, string name) where T : struct, Enum
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(name);
    }
    internal static void DigitalAddress(uint byteIndex, uint bitOffset)
    {
        if (byteIndex >= (uint)YKE_SYSTEM_DEFINE.YKE_DIGITAL_INPUT_NUM / 8) throw new ArgumentOutOfRangeException(nameof(byteIndex));
        if (bitOffset >= 8) throw new ArgumentOutOfRangeException(nameof(bitOffset));
    }
    internal static void ObjectAddress(uint index, uint subIndex)
    {
        if (index > ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(index));
        if (subIndex > byte.MaxValue) throw new ArgumentOutOfRangeException(nameof(subIndex));
    }
    internal static void SdoSize(uint byteCount)
    {
        // 官方 SDO 值使用 UInt32，禁止把更长的数据截断后发送。
        if (byteCount is < 1 or > 4) throw new ArgumentOutOfRangeException(nameof(byteCount));
    }
}

using YK_Ethercat.Controls.Core;
using YK_Ethercat.Library;

namespace YK_Ethercat.Controls.IO;

/// <summary>数字 IO 按字节地址及位偏移访问；不将配置 ID 或线标猜测为物理地址。</summary>
public sealed class YkIo
{
    private readonly YkClient _client;
    internal YkIo(YkClient client) => _client = client;
    /// <summary>读取输入字节的实际物理归属，不存在的序号由 valid 字段表示。</summary>
    public YKS_DigitalIOHardInfo ReadInputLocation(uint byteIndex)
    {
        YkValidation.DigitalAddress(byteIndex, 0);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadInputLocation", ProCon.YKM_ReadInputLocation(handle, byteIndex, out var location));
            return location;
        });
    }
    /// <summary>读取输出字节的实际物理归属。</summary>
    public YKS_DigitalIOHardInfo ReadOutputLocation(uint byteIndex)
    {
        YkValidation.DigitalAddress(byteIndex, 0);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadOutputLocation", ProCon.YKM_ReadOutputLocation(handle, byteIndex, out var location));
            return location;
        });
    }
    /// <summary>读取输入状态，不提供输入强制写入功能。</summary>
    public bool ReadInputBit(uint byteIndex, uint bitOffset)
    {
        YkValidation.DigitalAddress(byteIndex, bitOffset);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadDigitalInputBit", ProCon.YKM_ReadDigitalInputBit(handle, byteIndex, bitOffset, out var value));
            return value == YKE_BOOL.YKE_TRUE;
        });
    }
    /// <summary>读取输出实际值，不使用上次下发值模拟状态。</summary>
    public bool ReadOutputBit(uint byteIndex, uint bitOffset)
    {
        YkValidation.DigitalAddress(byteIndex, bitOffset);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadDigitalOutputBit", ProCon.YKM_ReadDigitalOutputBit(handle, byteIndex, bitOffset, out var value));
            return value == YKE_BOOL.YKE_TRUE;
        });
    }
    /// <summary>写输出位；调用成功仅表示指令被接受，状态须另行回读。</summary>
    public void WriteOutputBit(uint byteIndex, uint bitOffset, bool value)
    {
        YkValidation.DigitalAddress(byteIndex, bitOffset);
        _client.Execute(handle =>
        {
            YkException.Check("YKM_WriteDigitalOutputBit", ProCon.YKM_WriteDigitalOutputBit(handle, byteIndex, bitOffset, value ? YKE_BOOL.YKE_TRUE : YKE_BOOL.YKE_FALSE));
            return true;
        });
    }
    /// <summary>按字节读取八个输入点位。</summary>
    public byte ReadInputByte(uint byteIndex)
    {
        YkValidation.DigitalAddress(byteIndex, 0);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadDigitalInputByte", ProCon.YKM_ReadDigitalInputByte(handle, byteIndex, out var value));
            return value;
        });
    }
    /// <summary>按字节读取八个输出点位。</summary>
    public byte ReadOutputByte(uint byteIndex)
    {
        YkValidation.DigitalAddress(byteIndex, 0);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadDigitalOutputByte", ProCon.YKM_ReadDigitalOutputByte(handle, byteIndex, out var value));
            return value;
        });
    }
    /// <summary>写整字节输出，会影响该字节内全部八位。</summary>
    public void WriteOutputByte(uint byteIndex, byte value)
    {
        YkValidation.DigitalAddress(byteIndex, 0);
        _client.Execute(handle =>
        {
            YkException.Check("YKM_WriteDigitalOutputByte", ProCon.YKM_WriteDigitalOutputByte(handle, byteIndex, value));
            return true;
        });
    }
    /// <summary>按掩码修改输出，不在应用层读改写以免覆盖其他位。</summary>
    public void WriteOutputMask(uint byteIndex, byte mask, byte value)
    {
        YkValidation.DigitalAddress(byteIndex, 0);
        _client.Execute(handle =>
        {
            YkException.Check("YKM_WriteDigitalOutputMask", ProCon.YKM_WriteDigitalOutputMask(handle, byteIndex, mask, value));
            return true;
        });
    }
    /// <summary>读取模拟通道；通道方向及单位取决于现场配置。</summary>
    public double ReadAnalog(uint index)
    {
        if (index >= (uint)YKE_SYSTEM_DEFINE.YKE_ANALOG_IO_NUM) throw new ArgumentOutOfRangeException(nameof(index));
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetAnalogIOValue", ProCon.YKM_GetAnalogIOValue(handle, index, out var value));
            return value;
        });
    }
    /// <summary>写模拟通道；调用方须确认该通道在现场配置中为输出。</summary>
    public void WriteAnalog(uint index, double value)
    {
        if (index >= (uint)YKE_SYSTEM_DEFINE.YKE_ANALOG_IO_NUM) throw new ArgumentOutOfRangeException(nameof(index));
        YkValidation.Finite(value, nameof(value));
        _client.Execute(handle =>
        {
            YkException.Check("YKM_SetAnalogIOValue", ProCon.YKM_SetAnalogIOValue(handle, index, value));
            return true;
        });
    }

    /// <summary>读数字输入滤波时间(ms)。失败抛出 YkException。</summary>
    public double ReadDigitalInputFilter(uint byteIndex, uint bitOffset)
    {
        YkValidation.DigitalAddress(byteIndex, bitOffset);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadDigitalInputFilter", ProCon.YKM_ReadDigitalInputFilter(handle, byteIndex, bitOffset, out var filter));
            return filter;
        });
    }

    /// <summary>写数字输入滤波时间(ms) 支持API缓冲区。失败抛出 YkException。</summary>
    public void WriteDigitalInputFilter(uint byteIndex, uint bitOffset, double filter)
    {
        YkValidation.DigitalAddress(byteIndex, bitOffset);
        YkValidation.Finite(filter, nameof(filter));
        _client.Execute(handle =>
        {
            YkException.Check("YKM_WriteDigitalInputFilter", ProCon.YKM_WriteDigitalInputFilter(handle, byteIndex, bitOffset, filter));
            return true;
        });
    }

    /// <summary>读取数字输出在热复位时的保持行为。失败抛出 YkException。</summary>
    public YKE_BOOL GetDigitalOutputHold(uint byteIndex, uint bitOffset)
    {
        YkValidation.DigitalAddress(byteIndex, bitOffset);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetDigitalOutputHold", ProCon.YKM_GetDigitalOutputHold(handle, byteIndex, bitOffset, out var hold));
            return hold;
        });
    }

    /// <summary>按位设置数字输出在热复位时的保持行为 支持API缓冲区。失败抛出 YkException。</summary>
    public void SetDigitalOutputHold(uint byteIndex, uint bitOffset, YKE_BOOL hold)
    {
        YkValidation.DigitalAddress(byteIndex, bitOffset);
        YkValidation.EnumValue(hold, nameof(hold));
        _client.Execute(handle =>
        {
            YkException.Check("YKM_SetDigitalOutputHold", ProCon.YKM_SetDigitalOutputHold(handle, byteIndex, bitOffset, hold));
            return true;
        });
    }

    /// <summary>获取模拟IO配置。失败抛出 YkException。</summary>
    public YKS_AnalogIOHardInfo GetAnalogIOInfo(uint index)
    {
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetAnalogIOInfo", ProCon.YKM_GetAnalogIOInfo(handle, index, out var config));
            return config;
        });
    }

    /// <summary>配置模拟IO 支持API缓冲区。失败抛出 YkException。</summary>
    public void SetAnalogIOInfo(uint index, YKS_AnalogIOHardInfo config)
    {
        _client.Execute(handle =>
        {
            YkException.Check("YKM_SetAnalogIOInfo", ProCon.YKM_SetAnalogIOInfo(handle, index, config));
            return true;
        });
    }

    /// <summary>获取模拟IO数量。失败抛出 YkException。</summary>
    public uint GetAnalogIONumber()
    {
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetAnalogIONumber", ProCon.YKM_GetAnalogIONumber(handle, out var number));
            return number;
        });
    }
}

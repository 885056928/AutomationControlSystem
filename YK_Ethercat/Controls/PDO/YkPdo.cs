using YK_Ethercat.Controls.Core;
using YK_Ethercat.Library;

namespace YK_Ethercat.Controls.PDO;

/// <summary>PDO 读写长度统一为 ushort 元素数（16bit 单位），不是字节数；不自动改变 PDO 映射。</summary>
public sealed class YkPdo
{
    private readonly YkClient _client;
    internal YkPdo(YkClient client) => _client = client;
    /// <summary>按 G 索引读取 wordCount 个 16 位字；索引来自从站过程数据配置。</summary>
    public ushort[] ReadIndex(YKE_NODE master, uint slaveIndex, uint gIndex, int wordCount)
    {
        YkValidation.EnumValue(master, nameof(master));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(wordCount);
        return _client.Execute(handle =>
        {
            var data = new ushort[wordCount];
            YkException.Check("YKM_ReadPDOIndex", ProCon.YKM_ReadPDOIndex(handle, master, slaveIndex, gIndex, data, (uint)data.Length));
            return data;
        });
    }
    /// <summary>按 G 索引写入完整缓冲区，长度自动取数组元素数。</summary>
    public void WriteIndex(YKE_NODE master, uint slaveIndex, uint gIndex, ushort[] data)
    {
        Validate(master, data);
        var copy = (ushort[])data.Clone();
        _client.Execute(handle =>
        {
            YkException.Check("YKM_WritePDOIndex", ProCon.YKM_WritePDOIndex(handle, master, slaveIndex, gIndex, copy, (uint)copy.Length));
            return true;
        });
    }
    /// <summary>按对象字典索引读取 16 位字数组，不自行拆分或转换字节序。</summary>
    public ushort[] ReadObject(YKE_NODE master, uint slaveIndex, uint index, uint subIndex, int wordCount)
    {
        YkValidation.EnumValue(master, nameof(master)); YkValidation.ObjectAddress(index, subIndex);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(wordCount);
        return _client.Execute(handle =>
        {
            var data = new ushort[wordCount];
            YkException.Check("YKM_ReadPDOObject", ProCon.YKM_ReadPDOObject(handle, master, slaveIndex, index, subIndex, data, (uint)data.Length));
            return data;
        });
    }
    /// <summary>按对象字典索引写入，缓冲区在调用前复制以固定本次写入内容。</summary>
    public void WriteObject(YKE_NODE master, uint slaveIndex, uint index, uint subIndex, ushort[] data)
    {
        Validate(master, data); YkValidation.ObjectAddress(index, subIndex);
        var copy = (ushort[])data.Clone();
        _client.Execute(handle =>
        {
            YkException.Check("YKM_WritePDOObject", ProCon.YKM_WritePDOObject(handle, master, slaveIndex, index, subIndex, copy, (uint)copy.Length));
            return true;
        });
    }
    private static void Validate(YKE_NODE master, ushort[] data)
    {
        YkValidation.EnumValue(master, nameof(master)); ArgumentNullException.ThrowIfNull(data);
        if (data.Length == 0) throw new ArgumentException("PDO 缓冲区不能为空。", nameof(data));
    }

    /// <summary>读从站输出PDO数量。失败抛出 YkException。</summary>
    public uint GetSlaveTxPdoNumber(YKE_NODE master, uint slaveIndex)
    {
        YkValidation.EnumValue(master, nameof(master));
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetSlaveTxPdoNumber", ProCon.YKM_GetSlaveTxPdoNumber(handle, master, slaveIndex, out var number));
            return number;
        });
    }

    /// <summary>读从站输入PDO数量。失败抛出 YkException。</summary>
    public uint GetSlaveRxPdoNumber(YKE_NODE master, uint slaveIndex)
    {
        YkValidation.EnumValue(master, nameof(master));
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetSlaveRxPdoNumber", ProCon.YKM_GetSlaveRxPdoNumber(handle, master, slaveIndex, out var number));
            return number;
        });
    }

    /// <summary>读从站输出PDO配置。失败抛出 YkException。</summary>
    public YKS_SlavePdoConfig GetSlaveTxPdoConfig(YKE_NODE master, uint slaveIndex, uint pdoIndex)
    {
        YkValidation.EnumValue(master, nameof(master));
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetSlaveTxPdoConfig", ProCon.YKM_GetSlaveTxPdoConfig(handle, master, slaveIndex, pdoIndex, out var config));
            return config;
        });
    }

    /// <summary>读从站输入PDO配置。失败抛出 YkException。</summary>
    public YKS_SlavePdoConfig GetSlaveRxPdoConfig(YKE_NODE master, uint slaveIndex, uint pdoIndex)
    {
        YkValidation.EnumValue(master, nameof(master));
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetSlaveRxPdoConfig", ProCon.YKM_GetSlaveRxPdoConfig(handle, master, slaveIndex, pdoIndex, out var config));
            return config;
        });
    }

    /// <summary>获取系统保留PDO保护标志。失败抛出 YkException。</summary>
    public YKE_BOOL GetPDOProtect(YKE_NODE master, uint uIndex)
    {
        YkValidation.EnumValue(master, nameof(master));
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetPDOProtect", ProCon.YKM_GetPDOProtect(handle, master, uIndex, out var check));
            return check;
        });
    }

    /// <summary>设置系统保留PDO保护标志 支持API缓冲区。失败抛出 YkException。</summary>
    public void SetPDOProtect(YKE_NODE master, uint uIndex, YKE_BOOL check)
    {
        YkValidation.EnumValue(master, nameof(master));
        YkValidation.EnumValue(check, nameof(check));
        _client.Execute(handle =>
        {
            YkException.Check("YKM_SetPDOProtect", ProCon.YKM_SetPDOProtect(handle, master, uIndex, check));
            return true;
        });
    }
}

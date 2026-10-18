using YK_Ethercat.Controls.Core;
using YK_Ethercat.Library;

namespace YK_Ethercat.Controls.SDO;

/// <summary>SDO 队列接口。提交成功不代表传输完成，须使用返回的队列索引查询状态。</summary>
public sealed class YkSdo
{
    private readonly YkClient _client;
    internal YkSdo(YkClient client) => _client = client;
    /// <summary>提交 1–4 字节读取，返回厂商 SDO 队列索引；不等待或重试。</summary>
    public uint BeginRead(YKE_NODE master, uint slaveIndex, uint index, uint subIndex, uint byteCount)
    {
        Validate(master, index, subIndex, byteCount);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadSDOCmd", ProCon.YKM_ReadSDOCmd(handle, master, slaveIndex, index, subIndex, byteCount, out var queueIndex));
            return queueIndex;
        });
    }
    /// <summary>提交 1–4 字节写入，超出所选字节宽度的值拒绝发送，防止静默截断。</summary>
    public uint BeginWrite(YKE_NODE master, uint slaveIndex, uint index, uint subIndex, uint byteCount, uint value)
    {
        Validate(master, index, subIndex, byteCount);
        if (byteCount < 4 && value >= (1u << (int)(byteCount * 8))) throw new ArgumentOutOfRangeException(nameof(value));
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_WriteSDOCmd", ProCon.YKM_WriteSDOCmd(handle, master, slaveIndex, index, subIndex, byteCount, value, out var queueIndex));
            return queueIndex;
        });
    }
    /// <summary>查询原始 SDO 状态，只有 valid 为 YKE_TRUE 时数据才有效。索引仅限本连接本主站本次队列。</summary>
    public YKS_SdoStatus ReadStatus(YKE_NODE master, uint queueIndex)
    {
        YkValidation.EnumValue(master, nameof(master));
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadSDOStatus", ProCon.YKM_ReadSDOStatus(handle, master, queueIndex, out var status));
            return status;
        });
    }
    /// <summary>读取空闲队列数；不自动重试，避免重复写入。</summary>
    public uint GetIdleCount(YKE_NODE master)
    {
        YkValidation.EnumValue(master, nameof(master));
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetSDOIdel", ProCon.YKM_GetSDOIdel(handle, master, out var count));
            return count;
        });
    }
    private static void Validate(YKE_NODE master, uint index, uint subIndex, uint byteCount)
    {
        YkValidation.EnumValue(master, nameof(master)); YkValidation.ObjectAddress(index, subIndex); YkValidation.SdoSize(byteCount);
    }
}

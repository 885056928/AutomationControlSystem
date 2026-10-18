using YK_Ethercat.Library;

namespace YK_Ethercat.Controls.Core;

/// <summary>保留厂商函数与原始错误码，避免将 SDK 拒绝误报为成功。</summary>
public sealed class YkException(string operation, YKE_RESULT_CODE resultCode)
    : Exception($"优易控调用失败：{operation}，返回码 {resultCode} ({(int)resultCode})")
{
    public string Operation { get; } = operation;
    public YKE_RESULT_CODE ResultCode { get; } = resultCode;
    internal static void Check(string operation, YKE_RESULT_CODE code)
    {
        if (code != YKE_RESULT_CODE.YKE_RET_OK) throw new YkException(operation, code);
    }
}

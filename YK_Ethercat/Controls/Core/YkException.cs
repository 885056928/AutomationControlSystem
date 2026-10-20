
using System.ComponentModel;
using System.Reflection;
using YKCat2;

namespace YK_Ethercat.Controls.Core;

/// <summary>保留厂商函数与原始错误码，避免将 SDK 拒绝误报为成功。</summary>
public sealed class YkException(string operation, YKE_RESULT_CODE resultCode)
    : Exception($"优易控调用失败：{operation}，返回码 {(int)resultCode} ({resultCode})：{GetErrorDescription(resultCode)}")
{
    public string Operation { get; } = operation;
    public YKE_RESULT_CODE ResultCode { get; } = resultCode;
    /// <summary>以 SDK 枚举说明为唯一来源；未知返回码不猜测原因，仍保留原始码供定位。</summary>
    private static string GetErrorDescription(YKE_RESULT_CODE resultCode)
    {
        var name = Enum.GetName(resultCode);
        if (name is null) return "未知错误（SDK 未定义该返回码）";
        var description = typeof(YKE_RESULT_CODE).GetField(name)?.GetCustomAttribute<DescriptionAttribute>()?.Description;
        return string.IsNullOrWhiteSpace(description) ? "SDK 未提供该返回码的错误说明" : description;
    }

    internal static void Check(string operation, YKE_RESULT_CODE code)
    {
        if (code != YKE_RESULT_CODE.YKE_RET_OK) throw new YkException(operation, code);
    }
}

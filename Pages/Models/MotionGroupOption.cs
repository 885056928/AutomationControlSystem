namespace Pages.Models;

/// <summary>null 代表全部群组，空字符串代表未分组，避免与真实群组名称混淆。</summary>
public sealed record MotionGroupOption(string? Value, string DisplayName);

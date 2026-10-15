namespace Common.Data;

/// <summary>认证所需的密码验证数据，不向界面公开密码信息。</summary>
/// <param name="Hash">已存储的加盐密码哈希。</param>
/// <param name="Salt">密码哈希使用的随机盐。</param>
/// <param name="IsEnabled">账号是否启用。</param>
public sealed record UserAuthenticationData(
    string Hash,
    string Salt,
    bool IsEnabled);
namespace Common.Data;

public sealed record UserAuthenticationData(
    string Hash,
    string Salt,
    bool IsEnabled,
    int FailedLoginCount,
    DateTimeOffset? LockoutUntil);
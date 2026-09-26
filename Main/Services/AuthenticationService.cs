namespace Main.Services;

public sealed class AuthenticationService : IAuthenticationService
{
    private const string DemoUsername = "admin";
    private const string DemoPassword = "123456";

    public bool Authenticate(string username, string password)
    {
        return string.Equals(username.Trim(), DemoUsername, StringComparison.OrdinalIgnoreCase)
            && string.Equals(password, DemoPassword, StringComparison.Ordinal);
    }
}

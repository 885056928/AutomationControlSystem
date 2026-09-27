namespace Common.Services;

public sealed class AuthenticationService : IAuthenticationService
{
    private readonly IUserService _userService;

    public AuthenticationService(IUserService userService)
    {
        _userService = userService;
    }

    public bool Authenticate(string username, string password)
    {
        return _userService.Authenticate(username, password);
    }
}

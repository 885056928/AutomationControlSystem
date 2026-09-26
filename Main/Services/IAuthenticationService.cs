namespace Main.Services;

public interface IAuthenticationService
{
    bool Authenticate(string username, string password);
}

namespace Main.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    public MainViewModel(string username)
    {
        Username = string.IsNullOrWhiteSpace(username) ? "操作员" : username.Trim();
        WelcomeMessage = $"欢迎回来，{Username}";
    }

    public string Username { get; }

    public string WelcomeMessage { get; }
}

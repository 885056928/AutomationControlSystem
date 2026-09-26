using System.Windows.Threading;

namespace Main.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly DispatcherTimer _clockTimer;

    public MainViewModel(string username)
    {
        Username = string.IsNullOrWhiteSpace(username) ? "操作员" : username.Trim();
        WelcomeMessage = $"欢迎回来，{Username}";

        _clockTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _clockTimer.Tick += OnClockTick;
        _clockTimer.Start();
    }

    public string Username { get; }

    public string WelcomeMessage { get; }

    public string CurrentTime => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

    public void Dispose()
    {
        _clockTimer.Stop();
        _clockTimer.Tick -= OnClockTick;
    }

    private void OnClockTick(object? sender, EventArgs eventArgs)
    {
        OnPropertyChanged(nameof(CurrentTime));
    }
}

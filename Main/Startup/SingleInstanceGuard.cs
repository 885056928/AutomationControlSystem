using System.Threading;

namespace Main.Startup;

/// <summary>Keeps one Main process active across Windows sessions on this computer.</summary>
public sealed class SingleInstanceGuard : IDisposable
{
    public const string MainMutexName = @"Global\AutomationControlSystem.Main.82EC7ED6-AC47-48EA-9DA3-E2162F7880D1";

    private Mutex? _mutex;

    private SingleInstanceGuard(Mutex mutex) => _mutex = mutex;

    public static SingleInstanceGuard? TryAcquire(string name = MainMutexName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Mutex mutex;
        bool created;
        try
        {
            // Object existence is the lock. No thread owns it, so disposal may occur on any thread.
            mutex = new Mutex(initiallyOwned: false, name, out created);
        }
        catch (UnauthorizedAccessException)
        {
            // An existing instance in another Windows account may deny access to its global mutex.
            return null;
        }

        if (created) return new SingleInstanceGuard(mutex);
        // A rejected launch must not keep the mutex alive while its message is displayed.
        mutex.Dispose();
        return null;
    }

    public void Dispose() => Interlocked.Exchange(ref _mutex, null)?.Dispose();
}

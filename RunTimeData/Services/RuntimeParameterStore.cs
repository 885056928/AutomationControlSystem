using RunTimeData.Models;

namespace RunTimeData.Services;

/// <summary>Last successfully loaded or saved configuration shared by application modules.</summary>
public sealed class RuntimeParameterStore
{
    public static RuntimeParameterStore Shared { get; } = new();
    private readonly object _syncRoot = new();
    private DeviceConfigurationSnapshot? _device;
    private RecipeConfigurationSnapshot? _recipes;

    public DeviceConfigurationSnapshot? Device { get { lock (_syncRoot) return _device; } }
    public RecipeConfigurationSnapshot? Recipes { get { lock (_syncRoot) return _recipes; } }

    public void Publish(DeviceConfigurationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        lock (_syncRoot) _device = snapshot;
    }

    public void Publish(RecipeConfigurationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        lock (_syncRoot) _recipes = snapshot;
    }
}

using RunTimeData.Models;

namespace RunTimeData.Services;

public sealed class RuntimeDataStore
{
    private readonly object _syncRoot = new();
    private MotionRuntimeSnapshot _current = MotionRuntimeSnapshot.Empty;

    public event EventHandler<MotionRuntimeSnapshotChangedEventArgs>? SnapshotChanged;

    public MotionRuntimeSnapshot Current
    {
        get
        {
            lock (_syncRoot)
            {
                return _current;
            }
        }
    }

    public void Publish(MotionRuntimeSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        MotionRuntimeSnapshot previous;
        MotionRuntimeSnapshot current;
        lock (_syncRoot)
        {
            previous = _current;
            current = snapshot with
            {
                Sequence = Math.Max(previous.Sequence + 1, snapshot.Sequence),
                UpdatedAt = DateTimeOffset.UtcNow
            };
            _current = current;
        }

        SnapshotChanged?.Invoke(this, new MotionRuntimeSnapshotChangedEventArgs(previous, current));
    }

    public void UpdateAxis(AxisRuntimeState axis)
    {
        ArgumentNullException.ThrowIfNull(axis);

        MotionRuntimeSnapshot current;
        lock (_syncRoot)
        {
            var axes = _current.Axes.ToDictionary(item => item.AxisId, StringComparer.OrdinalIgnoreCase);
            axes[axis.AxisId] = axis;
            current = _current with
            {
                Axes = axes.Values.OrderBy(item => item.AxisId, StringComparer.OrdinalIgnoreCase).ToList()
            };
        }

        Publish(current);
    }
}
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

    public void Publish(MotionRuntimeSnapshot snapshot) => TryPublish(snapshot, static () => true);

    /// <summary>在更新快照的锁内检查回读是否仍有效，过期回读不发布通知。条件不得阻塞或修改状态。</summary>
    public bool TryPublish(MotionRuntimeSnapshot snapshot, Func<bool> isCurrent)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(isCurrent);

        MotionRuntimeSnapshot previous;
        MotionRuntimeSnapshot current;
        lock (_syncRoot)
        {
            if (!isCurrent()) return false;
            previous = _current;
            current = snapshot with
            {
                Sequence = Math.Max(previous.Sequence + 1, snapshot.Sequence),
                UpdatedAt = DateTimeOffset.UtcNow
            };
            _current = current;
        }

        RaiseSnapshotChanged(previous, current);
        return true;
    }

    public void UpdateAxis(AxisRuntimeState axis)
    {
        ArgumentNullException.ThrowIfNull(axis);

        MotionRuntimeSnapshot previous;
        MotionRuntimeSnapshot current;
        lock (_syncRoot)
        {
            previous = _current;
            var axes = previous.Axes.ToDictionary(item => item.AxisId, StringComparer.OrdinalIgnoreCase);
            axes[axis.AxisId] = axis;
            current = previous with
            {
                Axes = axes.Values.OrderBy(item => item.AxisId, StringComparer.OrdinalIgnoreCase).ToList(),
                Sequence = previous.Sequence + 1,
                UpdatedAt = DateTimeOffset.UtcNow
            };
            _current = current;
        }

        RaiseSnapshotChanged(previous, current);
    }

    private void RaiseSnapshotChanged(
        MotionRuntimeSnapshot previous,
        MotionRuntimeSnapshot current)
    {
        SnapshotChanged?.Invoke(this, new MotionRuntimeSnapshotChangedEventArgs(previous, current));
    }
}
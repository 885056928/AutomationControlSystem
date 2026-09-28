using RunTimeData.Models;
using RunTimeData.Services;

namespace Tests;

public sealed class RuntimeDataStoreTests
{
    [Fact]
    public void Publish_UpdatesSnapshotSequenceAndRaisesChangedEvent()
    {
        var store = new RuntimeDataStore();
        MotionRuntimeSnapshot? changedSnapshot = null;
        store.SnapshotChanged += (_, eventArgs) => changedSnapshot = eventArgs.Current;

        store.Publish(new MotionRuntimeSnapshot
        {
            ConnectionState = MotionConnectionState.Connected,
            Axes =
            [
                new AxisRuntimeState { AxisId = "X", DisplayName = "X轴" }
            ]
        });

        Assert.Equal(1, store.Current.Sequence);
        Assert.Equal(MotionConnectionState.Connected, store.Current.ConnectionState);
        Assert.Same(store.Current, changedSnapshot);
    }

    [Fact]
    public void UpdateAxis_MergesAxisIntoCurrentSnapshot()
    {
        var store = new RuntimeDataStore();
        store.Publish(new MotionRuntimeSnapshot
        {
            Axes =
            [
                new AxisRuntimeState { AxisId = "X", DisplayName = "X轴" }
            ]
        });

        store.UpdateAxis(new AxisRuntimeState
        {
            AxisId = "Y",
            DisplayName = "Y轴",
            Position = 25
        });

        Assert.Equal(2, store.Current.Axes.Count);
        Assert.Contains(store.Current.Axes, axis => axis.AxisId == "Y" && axis.Position == 25);
        Assert.Equal(2, store.Current.Sequence);
    }
}
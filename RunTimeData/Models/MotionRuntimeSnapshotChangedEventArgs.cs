namespace RunTimeData.Models;

public sealed class MotionRuntimeSnapshotChangedEventArgs : EventArgs
{
    public MotionRuntimeSnapshotChangedEventArgs(
        MotionRuntimeSnapshot previous,
        MotionRuntimeSnapshot current)
    {
        Previous = previous;
        Current = current;
    }

    public MotionRuntimeSnapshot Previous { get; }

    public MotionRuntimeSnapshot Current { get; }
}
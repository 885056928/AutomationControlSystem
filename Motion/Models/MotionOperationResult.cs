namespace Motion.Models;

public sealed record MotionOperationResult(
    bool Success,
    string Message,
    string? AxisId = null)
{
    public static MotionOperationResult Ok(string message, string? axisId = null)
    {
        return new MotionOperationResult(true, message, axisId);
    }

    public static MotionOperationResult Failed(string message, string? axisId = null)
    {
        return new MotionOperationResult(false, message, axisId);
    }
}
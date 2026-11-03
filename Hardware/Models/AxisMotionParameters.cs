namespace Hardware.Models;

/// <summary>本次单轴运动参数；空值保留控制器现有值，不写回默认曲线。</summary>
public sealed record AxisMotionParameters
{
    /// <summary>运行速度，必须为正值。</summary>
    public decimal? Velocity { get; init; }
    /// <summary>启动速度，不能为负。</summary>
    public decimal? StartVelocity { get; init; }
    /// <summary>停止速度，不能为负。</summary>
    public decimal? StopVelocity { get; init; }
    /// <summary>加速度，必须为正值。</summary>
    public decimal? Acceleration { get; init; }
    /// <summary>减速度，必须为正值。</summary>
    public decimal? Deceleration { get; init; }
    /// <summary>加速段变加速度，不能为负。</summary>
    public decimal? AccelerationJerk { get; init; }
    /// <summary>减速段变加速度，不能为负。</summary>
    public decimal? DecelerationJerk { get; init; }

    public void Validate()
    {
        if (Velocity is <= 0 || Acceleration is <= 0 || Deceleration is <= 0 ||
            StartVelocity is < 0 || StopVelocity is < 0 || AccelerationJerk is < 0 || DecelerationJerk is < 0)
            throw new ArgumentException("速度、加减速度须大于零，启动/停止速度和变加速度不能为负。");
    }
}

/// <summary>本次回原参数；空值沿用控制器当前设置，清逻辑坐标不等同于清编码器。</summary>
public sealed record AxisHomeParameters
{
    /// <summary>厂商支持的回原模式编号。</summary>
    public int? Mode { get; init; }
    /// <summary>搜索速度。</summary>
    public decimal? SearchVelocity { get; init; }
    /// <summary>爬行速度。</summary>
    public decimal? CrawlVelocity { get; init; }
    /// <summary>回原加速度。</summary>
    public decimal? Acceleration { get; init; }
    /// <summary>回原变加速度。</summary>
    public decimal? Jerk { get; init; }
    /// <summary>回原偏移。</summary>
    public decimal? Offset { get; init; }
    /// <summary>完成后是否清逻辑坐标；null 保留控制器设置。</summary>
    public bool? ClearPositionAfterHome { get; init; }

    public void Validate()
    {
        if (SearchVelocity is <= 0 || CrawlVelocity is <= 0 || Acceleration is <= 0)
            throw new ArgumentException("回原搜索、爬行速度及加速度必须大于零。");
    }
}

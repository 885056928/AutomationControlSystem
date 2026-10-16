using Hardware.Models;
using RunTimeData.Models;

namespace Motion.Models;

/// <summary>一个优易控点位的逻辑编号、方向和明确卡内地址。</summary>
public sealed record YkIoPointBinding(string PointId, DigitalIoDirection Direction, YkIoAddress Address);

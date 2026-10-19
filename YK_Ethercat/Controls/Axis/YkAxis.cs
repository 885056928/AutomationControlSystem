using YK_Ethercat.Controls.Core;
using YK_Ethercat.Library;

namespace YK_Ethercat.Controls.Axis;

/// <summary>轴参数与单轴命令；命令成功表示 SDK 接受，完成状态须通过回读确认。</summary>
public sealed class YkAxis
{
    private readonly YkClient _client;
    internal YkAxis(YkClient client) => _client = client;

    /// <summary>读取 Runtime 实际使用的轴号列表，不用最大轴容量伪造已配置轴。</summary>
    public uint[] GetAxisList()
    {
        return _client.Execute(handle =>
        {
            var axes = new uint[(int)YKE_SYSTEM_DEFINE.YKE_AXIS_NUM];
            YkException.Check("YKM_GetAxisList", ProCon.YKM_GetAxisList(handle, out var count, axes, (uint)axes.Length));
            if (count > axes.Length)
            {
                throw new InvalidOperationException("控制器返回的轴数量超出缓冲区容量。");
            }
            return axes.Take((int)count).ToArray();
        });
    }

    /// <summary>轴使能。失败抛出 YkException。</summary>
    public void PowerOn(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        _client.Execute(handle =>
        {
            YkException.Check("YKM_PowerOn", ProCon.YKM_PowerOn(handle, axisIndex));
            return true;
        });
    }

    /// <summary>轴去使能。失败抛出 YkException。</summary>
    public void PowerOff(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        _client.Execute(handle =>
        {
            YkException.Check("YKM_PowerOff", ProCon.YKM_PowerOff(handle, axisIndex));
            return true;
        });
    }

    /// <summary>复位轴状态，清除报警 支持API缓冲区。失败抛出 YkException。</summary>
    public void ClearAxisWarn(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        _client.Execute(handle =>
        {
            YkException.Check("YKM_ClearAxisWarn", ProCon.YKM_ClearAxisWarn(handle, axisIndex));
            return true;
        });
    }

    /// <summary>获得实际位置。失败抛出 YkException。</summary>
    public double ReadAxisActualPosition(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadAxisActualPosition", ProCon.YKM_ReadAxisActualPosition(handle, axisIndex, out var position));
            return position;
        });
    }

    /// <summary>获得规划位置。失败抛出 YkException。</summary>
    public double ReadAxisCommandPosition(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadAxisCommandPosition", ProCon.YKM_ReadAxisCommandPosition(handle, axisIndex, out var position));
            return position;
        });
    }

    /// <summary>获得目标位置。失败抛出 YkException。</summary>
    public double ReadAxisTargetPosition(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadAxisTargetPosition", ProCon.YKM_ReadAxisTargetPosition(handle, axisIndex, out var position));
            return position;
        });
    }

    /// <summary>获得实际速度。失败抛出 YkException。</summary>
    public double ReadAxisActualVelocity(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadAxisActualVelocity", ProCon.YKM_ReadAxisActualVelocity(handle, axisIndex, out var velocity));
            return velocity;
        });
    }

    /// <summary>获得规划速度。失败抛出 YkException。</summary>
    public double ReadAxisCommandVelocity(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadAxisCommandVelocity", ProCon.YKM_ReadAxisCommandVelocity(handle, axisIndex, out var velocity));
            return velocity;
        });
    }

    /// <summary>读轴基本状态。失败抛出 YkException。</summary>
    public YKS_AxisStatusBase ReadAxisStatusBase(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadAxisStatusBase", ProCon.YKM_ReadAxisStatusBase(handle, axisIndex, out var status));
            return status;
        });
    }

    /// <summary>读轴规划状态。失败抛出 YkException。</summary>
    public YKS_AxisStatusPlanner ReadAxisStatusPlanner(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadAxisStatusPlanner", ProCon.YKM_ReadAxisStatusPlanner(handle, axisIndex, out var status));
            return status;
        });
    }

    /// <summary>获得轴公共参数。失败抛出 YkException。</summary>
    public YKS_AxisProfileBase GetAxisProfileBase(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetAxisProfileBase", ProCon.YKM_GetAxisProfileBase(handle, axisIndex, out var config));
            return config;
        });
    }

    /// <summary>轴公共参数设置。失败抛出 YkException。</summary>
    public void SetAxisProfileBase(uint axisIndex, YKS_AxisProfileBase config)
    {
        YkValidation.Axis(axisIndex);
        _client.Execute(handle =>
        {
            YkException.Check("YKM_SetAxisProfileBase", ProCon.YKM_SetAxisProfileBase(handle, axisIndex, config));
            return true;
        });
    }

    /// <summary>获得运动参数。失败抛出 YkException。</summary>
    public YKS_AxisProfileMotion GetAxisProfileMotion(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetAxisProfileMotion", ProCon.YKM_GetAxisProfileMotion(handle, axisIndex, out var config));
            return config;
        });
    }

    /// <summary>运动参数设置 支持API缓冲区。失败抛出 YkException。</summary>
    public void SetAxisProfileMotion(uint axisIndex, YKS_AxisProfileMotion config)
    {
        YkValidation.Axis(axisIndex);
        _client.Execute(handle =>
        {
            YkException.Check("YKM_SetAxisProfileMotion", ProCon.YKM_SetAxisProfileMotion(handle, axisIndex, config));
            return true;
        });
    }

    /// <summary>获取软限位配置。失败抛出 YkException。</summary>
    public YKS_AxisSoftLimitConfig GetAxisSoftLimit(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetAxisSoftLimit", ProCon.YKM_GetAxisSoftLimit(handle, axisIndex, out var config));
            return config;
        });
    }

    /// <summary>设置软限位。失败抛出 YkException。</summary>
    public void SetAxisSoftLimit(uint axisIndex, YKS_AxisSoftLimitConfig config)
    {
        YkValidation.Axis(axisIndex);
        _client.Execute(handle =>
        {
            YkException.Check("YKM_SetAxisSoftLimit", ProCon.YKM_SetAxisSoftLimit(handle, axisIndex, config));
            return true;
        });
    }

    /// <summary>获取硬限位启用配置。失败抛出 YkException。</summary>
    public YKS_AxisHardLimitConfig GetAxisHardLimitEnable(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetAxisHardLimitEnable", ProCon.YKM_GetAxisHardLimitEnable(handle, axisIndex, out var config));
            return config;
        });
    }

    /// <summary>写入硬限位启用配置。失败抛出 YkException。</summary>
    public void SetAxisHardLimitEnable(uint axisIndex, YKS_AxisHardLimitConfig config)
    {
        YkValidation.Axis(axisIndex);
        _client.Execute(handle =>
        {
            YkException.Check("YKM_SetAxisHardLimitEnable", ProCon.YKM_SetAxisHardLimitEnable(handle, axisIndex, config));
            return true;
        });
    }

    /// <summary>获取回原点配置。失败抛出 YkException。</summary>
    public YKS_AxisHomeConfig GetHomeConfig(uint axisIndex)
    {
        YkValidation.Axis(axisIndex);
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetHomeConfig", ProCon.YKM_GetHomeConfig(handle, axisIndex, out var config));
            return config;
        });
    }

    /// <summary>启动回原点。失败抛出 YkException。</summary>
    public void StartHome(uint axisIndex, YKS_AxisHomeConfig config)
    {
        YkValidation.Axis(axisIndex);
        _client.Execute(handle =>
        {
            YkException.Check("YKM_StartHome", ProCon.YKM_StartHome(handle, axisIndex, config));
            return true;
        });
    }

    /// <summary>绝对运动 支持API缓冲区。失败抛出 YkException。</summary>
    public void MoveAbsolute(uint axisIndex, double position)
    {
        YkValidation.Axis(axisIndex);
        YkValidation.Finite(position, nameof(position));
        _client.Execute(handle =>
        {
            YkException.Check("YKM_MoveAbsolute", ProCon.YKM_MoveAbsolute(handle, axisIndex, position));
            return true;
        });
    }

    /// <summary>相对运动 支持API缓冲区。失败抛出 YkException。</summary>
    public void MoveRelative(uint axisIndex, double distance)
    {
        YkValidation.Axis(axisIndex);
        YkValidation.Finite(distance, nameof(distance));
        _client.Execute(handle =>
        {
            YkException.Check("YKM_MoveRelative", ProCon.YKM_MoveRelative(handle, axisIndex, distance));
            return true;
        });
    }

    /// <summary>绝对运动(带运动参数) 支持API缓冲区。失败抛出 YkException。</summary>
    public void MoveAbsoluteEx(uint axisIndex, YKS_MoveAbsoluteConfig config)
    {
        YkValidation.Axis(axisIndex);
        _client.Execute(handle =>
        {
            YkException.Check("YKM_MoveAbsoluteEx", ProCon.YKM_MoveAbsoluteEx(handle, axisIndex, config));
            return true;
        });
    }

    /// <summary>相对运动(带运动参数) 支持API缓冲区。失败抛出 YkException。</summary>
    public void MoveRelativeEx(uint axisIndex, YKS_MoveRelativeConfig config)
    {
        YkValidation.Axis(axisIndex);
        _client.Execute(handle =>
        {
            YkException.Check("YKM_MoveRelativeEx", ProCon.YKM_MoveRelativeEx(handle, axisIndex, config));
            return true;
        });
    }

    /// <summary>速度运动随本次指令传入完整曲线，不改写轴的默认运动参数。</summary>
    public void MoveVelocityEx(uint axisIndex, YKS_MoveVelocityConfig config)
    {
        YkValidation.Axis(axisIndex);
        _client.Execute(handle =>
        {
            YkException.Check("YKM_MoveVelocityEx", ProCon.YKM_MoveVelocityEx(handle, axisIndex, config));
            return true;
        });
    }

    /// <summary>速度运动 支持API缓冲区。失败抛出 YkException。</summary>
    public void MoveVelocity(uint axisIndex, double velocity, YKE_DIRECTION direction)
    {
        YkValidation.Axis(axisIndex);
        YkValidation.Finite(velocity, nameof(velocity));
        YkValidation.EnumValue(direction, nameof(direction));
        _client.Execute(handle =>
        {
            YkException.Check("YKM_MoveVelocity", ProCon.YKM_MoveVelocity(handle, axisIndex, velocity, direction));
            return true;
        });
    }

    /// <summary>单轴停止 支持API缓冲区。失败抛出 YkException。</summary>
    public void StopAxis(uint axisIndex, YKE_STOP_DEC dec_sel)
    {
        YkValidation.Axis(axisIndex);
        YkValidation.EnumValue(dec_sel, nameof(dec_sel));
        _client.Execute(handle =>
        {
            YkException.Check("YKM_StopAxis", ProCon.YKM_StopAxis(handle, axisIndex, dec_sel));
            return true;
        });
    }

    /// <summary>设置当前位置，将当前位置设置为指定值 支持API缓冲区 会清除IsHomed信号。失败抛出 YkException。</summary>
    public void SetAxisPosition(uint axisIndex, double position)
    {
        YkValidation.Axis(axisIndex);
        YkValidation.Finite(position, nameof(position));
        _client.Execute(handle =>
        {
            YkException.Check("YKM_SetAxisPosition", ProCon.YKM_SetAxisPosition(handle, axisIndex, position));
            return true;
        });
    }

}

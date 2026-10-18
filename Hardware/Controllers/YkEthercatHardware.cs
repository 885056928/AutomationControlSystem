using Hardware.Models;
using YK_Ethercat.Controls.Core;
using YK_Ethercat.Library;

namespace Hardware.Controllers;

/// <summary>优易控本机 Runtime 硬件入口。仅负责同步 SDK 调用；连接和任务生命周期由 Motion 管理。</summary>
public class YkEthercatHardware : IDisposable
{
    private readonly YkClient _client = new();
    private IReadOnlyList<YkIoByteLocation>? _ioLocations;
    public virtual bool IsConnected => _client.IsConnected;
    public static uint AxisCapacity => (uint)YKE_SYSTEM_DEFINE.YKE_AXIS_NUM;
    public static uint DigitalByteCapacity => (uint)YKE_SYSTEM_DEFINE.YKE_DIGITAL_INPUT_NUM / 8;
    public virtual void ConnectLocal() { _client.ConnectLocal(); _ioLocations = null; }
    public virtual void Disconnect() { _client.Disconnect(); _ioLocations = null; }
    public virtual YkAxisReadback ReadAxis(uint number)
    {
        var state = _client.Axis.ReadAxisStatusBase(number);
        return new(state.power_on == YKE_BOOL.YKE_TRUE, state.is_homed == YKE_BOOL.YKE_TRUE, state.active != 0,
            checked((decimal)_client.Axis.ReadAxisActualPosition(number)), checked((decimal)_client.Axis.ReadAxisActualVelocity(number)),
            state.warnning, (uint)state.axis_warn_id, state.drv_error_id, state.offline == YKE_BOOL.YKE_TRUE,
            state.limit_switch_pos == YKE_BOOL.YKE_TRUE, state.limit_switch_neg == YKE_BOOL.YKE_TRUE,
            state.home_switch == YKE_BOOL.YKE_TRUE, state.soft_emg, state.hard_emg);
    }
    public virtual void EnableAxis(uint number, bool enabled)
    {
        if (enabled) _client.Axis.PowerOn(number); else _client.Axis.PowerOff(number);
    }
    public virtual void Home(uint number) => _client.Axis.StartHome(number, _client.Axis.GetHomeConfig(number));
    public virtual void MoveAbsolute(uint number, decimal position, decimal velocity)
    {
        // 沿用现场曲线，只替换本次输入速度，不持久化修改控制器运动参数。
        var motion = _client.Axis.GetAxisProfileMotion(number); motion.velocity = (double)velocity;
        _client.Axis.MoveAbsoluteEx(number, new() { position = (double)position, motion = motion, res = new double[4] });
    }
    public virtual void MoveRelative(uint number, decimal distance, decimal velocity)
    {
        var motion = _client.Axis.GetAxisProfileMotion(number); motion.velocity = (double)velocity;
        _client.Axis.MoveRelativeEx(number, new() { distance = (double)distance, motion = motion, res = new double[4] });
    }
    public virtual void MoveVelocity(uint number, decimal velocity)
        => _client.Axis.MoveVelocity(number, (double)Math.Abs(velocity), velocity > 0 ? YKE_DIRECTION.YKE_DIRECTION_POSITIVE : YKE_DIRECTION.YKE_DIRECTION_NEGATIVE);
    public virtual void Stop(uint number, bool emergency)
        => _client.Axis.StopAxis(number, emergency ? YKE_STOP_DEC.YKE_STOP_SEL_EMG : YKE_STOP_DEC.YKE_STOP_SEL_SMOOTH);
    /// <summary>把板卡内地址解析为 Runtime 全局字节；同一连接固定映射，断开后重新回读。</summary>
    public virtual uint ResolveIoByte(YkIoAddress address, bool output)
    {
        _ioLocations ??= ReadIoLocations();
        return YkIoAddress.ResolveRuntimeByte(_ioLocations, address, output);
    }
    private IReadOnlyList<YkIoByteLocation> ReadIoLocations()
    {
        var result = new List<YkIoByteLocation>();
        // Runtime 可为各卡设置稀疏的全局起始字节；组数量不能当作最高地址，须扫描 SDK 支持的完整范围。
        foreach (var output in new[] { false, true })
        {
            var count = output ? (uint)YKE_SYSTEM_DEFINE.YKE_DIGITAL_OUTPUT_NUM / 8 : DigitalByteCapacity;
            for (uint index = 0; index < count; index++)
            {
                var location = ReadIoLocation(index, output);
                if (location is not null) result.Add(location);
            }
        }
        return result;
    }
    /// <summary>仅读取 SDK 物理归属；未映射字节返回 null，通信错误继续向上传播。</summary>
    protected virtual YkIoByteLocation? ReadIoLocation(uint index, bool output)
    {
        var location = output ? _client.Io.ReadOutputLocation(index) : _client.Io.ReadInputLocation(index);
        return location.valid == YKE_BOOL.YKE_TRUE
            ? new(index, output, (int)location.master, (int)location.type, location.index1, location.index2) : null;
    }
    public virtual bool ReadInput(uint byteIndex, uint bitOffset) => _client.Io.ReadInputBit(byteIndex, bitOffset);
    public virtual bool ReadOutput(uint byteIndex, uint bitOffset) => _client.Io.ReadOutputBit(byteIndex, bitOffset);
    public virtual void WriteOutput(uint byteIndex, uint bitOffset, bool value) => _client.Io.WriteOutputBit(byteIndex, bitOffset, value);
    public virtual void Dispose() => _client.Dispose();
}

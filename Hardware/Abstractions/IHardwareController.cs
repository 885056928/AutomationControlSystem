using Hardware.Diagnostics;

namespace Hardware.Abstractions;

/// <summary>硬件管控调用控制器的统一边界；实现类负责厂商指令、连接状态及资源回收。</summary>
public interface IHardwareController : IDisposable
{
    string ControllerId { get; }
    bool IsConnected { get; }
    bool IsControllerConnected { get; }
    uint AxisCapacity { get; }
    /// <summary>数字输入地址空间的位容量，非实际通道数；0 表示未提供扫描边界。</summary>
    uint DigitalInputBitCapacity => 0;
    /// <summary>数字输出地址空间的位容量，非实际通道数；0 表示未提供扫描边界。</summary>
    uint DigitalOutputBitCapacity => 0;
    IReadOnlyList<YkDiagnosticCommand> Commands { get; }

    void AttachLocalController();
    void OpenRuntimeChannel();
    void CloseRuntimeChannel();
    void ConnectLocal();
    void Disconnect();

    /// <summary>执行该控制器目录内的指令，返回序列化结果；参数或设备错误向调用方传播。</summary>
    string ExecuteCommand(string key, string json);

    /// <summary>停止指定轴；指令返回不代表轴已停止，释放资源前由实现类回读确认。</summary>
    void StopAxis(uint axisIndex);
}

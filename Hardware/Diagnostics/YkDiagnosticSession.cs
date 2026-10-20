using Hardware.Controllers;
using Hardware.Services;

namespace Hardware.Diagnostics;

/// <summary>工具侧的硬件会话：固定控制器标识，所有操作经 HardwareManager 路由，不直接调用厂商 SDK。</summary>
public class YkDiagnosticSession : IDisposable
{
    public YkDiagnosticSession() : this(CreateDefaultManager(), "YK_Ethercat")
    {
    }

    public YkDiagnosticSession(HardwareManager hardwareManager, string controllerId)
    {
        _hardwareManager = hardwareManager ?? throw new ArgumentNullException(nameof(hardwareManager));
        ArgumentException.ThrowIfNullOrWhiteSpace(controllerId);
        ControllerId = controllerId;
        // 构造时确认标识已注册，禁止未知标识静默切到默认设备。
        _hardwareManager.GetControllerCommands(ControllerId);
        UpdateConnectionState();
    }

    private readonly HardwareManager _hardwareManager;
    private readonly object _gate = new();
    private volatile bool _connected;
    private volatile bool _controllerConnected;
    private bool _disposed;

    public string ControllerId { get; }
    public IReadOnlyList<YkDiagnosticCommand> Commands => _hardwareManager.GetControllerCommands(ControllerId);
    public virtual uint AxisCapacity => _hardwareManager.GetControllerAxisCapacity(ControllerId);
    public virtual uint DigitalInputBitCapacity => _hardwareManager.GetControllerDigitalIoCapacity(ControllerId).InputBits;
    public virtual uint DigitalOutputBitCapacity => _hardwareManager.GetControllerDigitalIoCapacity(ControllerId).OutputBits;
    // 界面读取生命周期快照，不等待设备指令持有的原生调用锁。
    public virtual bool IsConnected => _connected;
    public virtual bool IsControllerConnected => _controllerConnected;

    /// <summary>由 Hardware 组装默认控制器，工具程序只依赖硬件会话。</summary>
    private static HardwareManager CreateDefaultManager()
    {
        var manager = new HardwareManager();
        manager.RegisterController(new YkEthercatHardware());
        return manager;
    }

    /// <summary>为当前控制器选择本机连接，尚不打开 Runtime 通道。</summary>
    public virtual void AttachLocalController()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                _hardwareManager.AttachLocalController(ControllerId);
            }
            finally
            {
                UpdateConnectionState();
            }
        }
    }

    /// <summary>通过硬件管控打开当前控制器的 Runtime 通道。</summary>
    public virtual void OpenRuntimeChannel()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                _hardwareManager.OpenRuntimeChannel(ControllerId);
            }
            finally
            {
                UpdateConnectionState();
            }
        }
    }

    /// <summary>由控制器确认其启动的运动已停止后释放通道，失败时保留资源以供重试。</summary>
    public virtual void CloseRuntimeChannel()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                _hardwareManager.CloseRuntimeChannel(ControllerId);
            }
            finally
            {
                UpdateConnectionState();
            }
        }
    }

    /// <summary>通过当前控制器的一体连接入口建立本机 Runtime 连接。</summary>
    public virtual void ConnectLocal()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                _hardwareManager.ConnectLocalController(ControllerId);
            }
            finally
            {
                UpdateConnectionState();
            }
        }
    }

    /// <summary>携带会话控制器标识与原始参数向硬件管控提交指令，原样返回执行结果。</summary>
    public virtual string Execute(string key, string json)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                return _hardwareManager.ExecuteControllerCommand(ControllerId, key, json);
            }
            finally
            {
                // 指令可能改变控制器生命周期，例如冷复位后必须立即禁止继续下发。
                UpdateConnectionState();
            }
        }
    }

    /// <summary>将停止请求发送给当前会话控制器，不读取其他控制器的状态。</summary>
    public virtual void StopAxis(uint axisIndex)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _hardwareManager.StopControllerAxis(ControllerId, axisIndex);
        }
    }

    /// <summary>通过硬件管控断开当前控制器；实际停止与释放顺序由其实现负责。</summary>
    public virtual void Disconnect()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                _hardwareManager.DisconnectController(ControllerId);
            }
            finally
            {
                UpdateConnectionState();
            }
        }
    }

    /// <summary>仅在生命周期操作返回后更新界面快照，避免状态查询进入活动 SDK 调用。</summary>
    private void UpdateConnectionState()
    {
        var state = _hardwareManager.GetControllerConnectionSnapshot(ControllerId);
        _controllerConnected = state.ControllerConnected;
        _connected = state.RuntimeConnected;
    }

    /// <summary>只回收当前会话所属控制器，保留管理器中其他控制器；释放失败时允许重试。</summary>
    public virtual void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            try
            {
                _hardwareManager.DisposeController(ControllerId);
            }
            catch
            {
                UpdateConnectionState();
                throw;
            }
            _disposed = true;
            _connected = false;
            _controllerConnected = false;
        }
    }
}

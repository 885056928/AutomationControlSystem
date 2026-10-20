using System.Collections.Concurrent;
using Hardware.Abstractions;
using Hardware.Diagnostics;

namespace Hardware.Services;

public sealed class HardwareManager : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, IHardwareConnection> _connections =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, IHardwareController> _controllers =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly object _controllerGate = new();
    private bool _controllerClosing;
    private bool _disposed;

    public IReadOnlyList<IHardwareConnection> Connections =>
        _connections.Values.OrderBy(connection => connection.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public void Register(IHardwareConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_connections.TryAdd(connection.Name, connection))
        {
            throw new InvalidOperationException($"硬件连接已存在：{connection.Name}");
        }
    }

    public bool Remove(string name)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _connections.TryRemove(name, out _);
    }

    public IHardwareConnection? Get(string name)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _connections.TryGetValue(name, out var connection) ? connection : null;
    }

    public async Task ConnectAsync(string name, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var connection = Get(name) ?? throw new KeyNotFoundException($"未找到硬件连接：{name}");
        await connection.ConnectAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DisconnectAsync(string name, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var connection = Get(name) ?? throw new KeyNotFoundException($"未找到硬件连接：{name}");
        await connection.DisconnectAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task ConnectAllAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return ExecuteForAllAsync(
            Connections,
            connection => connection.ConnectAsync(cancellationToken),
            "部分硬件连接失败");
    }

    public Task DisconnectAllAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return ExecuteForAllAsync(
            Connections.Reverse(),
            connection => connection.DisconnectAsync(cancellationToken),
            "部分硬件断开失败");
    }

    /// <summary>已注册的控制器实例，不包含串口、网口等普通连接。</summary>
    public IReadOnlyList<IHardwareController> Controllers =>
        _controllers.Values.OrderBy(controller => controller.ControllerId, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>注册由硬件管控拥有的控制器；重复标识必须拒绝，避免指令被路由到错误设备。</summary>
    public void RegisterController(IHardwareController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentException.ThrowIfNullOrWhiteSpace(controller.ControllerId);
        lock (_controllerGate)
        {
            EnsureControllersAvailable();
            if (!_controllers.TryAdd(controller.ControllerId, controller))
            {
                throw new InvalidOperationException($"控制器标识已存在：{controller.ControllerId}");
            }
        }
    }

    /// <summary>按标识查找控制器；未注册时返回空值，不使用默认控制器替代。</summary>
    public IHardwareController? GetController(string controllerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(controllerId);
        lock (_controllerGate)
        {
            EnsureControllersAvailable();
            return _controllers.TryGetValue(controllerId, out var controller) ? controller : null;
        }
    }

    /// <summary>读取指定控制器的指令目录，不调用设备或切换其他控制器。</summary>
    public IReadOnlyList<YkDiagnosticCommand> GetControllerCommands(string controllerId) => GetRequiredController(controllerId).Commands;

    /// <summary>返回指定控制器的轴编号容量，由启动程序据此校验输入。</summary>
    public uint GetControllerAxisCapacity(string controllerId) => GetRequiredController(controllerId).AxisCapacity;

    /// <summary>返回该控制器的数字输入/输出位地址容量，不探测设备或回退到其他控制器。</summary>
    public (uint InputBits, uint OutputBits) GetControllerDigitalIoCapacity(string controllerId)
    {
        var controller = GetRequiredController(controllerId);
        return (controller.DigitalInputBitCapacity, controller.DigitalOutputBitCapacity);
    }

    /// <summary>读取指定控制器的连接状态。</summary>
    public bool IsControllerConnected(string controllerId) => GetRequiredController(controllerId).IsControllerConnected;

    /// <summary>读取指定控制器的 Runtime 通道状态。</summary>
    public bool IsRuntimeConnected(string controllerId) => GetRequiredController(controllerId).IsConnected;

    /// <summary>供生命周期收尾读取缓存状态；关闭期间仍可读，已移除的控制器视为断开。</summary>
    internal (bool ControllerConnected, bool RuntimeConnected) GetControllerConnectionSnapshot(string controllerId)
    {
        // 此处不经过请求入口的关闭校验，避免 finally 刷新覆盖原始设备异常。
        return _controllers.TryGetValue(controllerId, out var controller)
            ? (controller.IsControllerConnected, controller.IsConnected)
            : (false, false);
    }

    /// <summary>通过接口选择指定控制器的本机连接。</summary>
    public void AttachLocalController(string controllerId) => GetRequiredController(controllerId).AttachLocalController();

    /// <summary>通过接口打开指定控制器的 Runtime 通道。</summary>
    public void OpenRuntimeChannel(string controllerId) => GetRequiredController(controllerId).OpenRuntimeChannel();

    /// <summary>由指定控制器确认停止并释放通道；异常向调用方传播以供重试。</summary>
    public void CloseRuntimeChannel(string controllerId) => GetRequiredController(controllerId).CloseRuntimeChannel();

    /// <summary>通过接口执行指定控制器的一体本机连接。</summary>
    public void ConnectLocalController(string controllerId) => GetRequiredController(controllerId).ConnectLocal();

    /// <summary>只断开标识对应的控制器，不影响同一管理器内其他实例。</summary>
    public void DisconnectController(string controllerId) => GetRequiredController(controllerId).Disconnect();

    /// <summary>按控制器标识路由指令和参数，保持实现类的原始结果及异常。</summary>
    public string ExecuteControllerCommand(string controllerId, string key, string json) =>
        GetRequiredController(controllerId).ExecuteCommand(key, json);

    /// <summary>将指定轴停止请求路由至所选控制器。</summary>
    public void StopControllerAxis(string controllerId, uint axisIndex) => GetRequiredController(controllerId).StopAxis(axisIndex);

    /// <summary>释放成功后才移除注册；失败保留原实例和资源所有权，以便再次释放。</summary>
    public void DisposeController(string controllerId)
    {
        var controller = GetRequiredController(controllerId);
        DisposeControllerCore(controllerId, controller);
    }

    /// <summary>验证注册表仍可用于新请求；关闭流程中不能注册或下发新控制器操作。</summary>
    private void EnsureControllersAvailable()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_controllerClosing) throw new InvalidOperationException("硬件控制器正在释放，请等待释放完成。");
    }

    /// <summary>统一处理未知控制器标识，禁止回退到首个或默认实例。</summary>
    private IHardwareController GetRequiredController(string controllerId) =>
        GetController(controllerId) ?? throw new KeyNotFoundException($"未找到硬件控制器：{controllerId}");

    /// <summary>只移除成功释放的同一个实例，避免并发重新注册后误移除新控制器。</summary>
    private void DisposeControllerCore(string controllerId, IHardwareController controller)
    {
        controller.Dispose();
        _controllers.TryRemove(new KeyValuePair<string, IHardwareController>(controllerId, controller));
    }

    public async ValueTask DisposeAsync()
    {
        lock (_controllerGate)
        {
            if (_disposed) return;
            if (_controllerClosing) throw new InvalidOperationException("硬件控制器正在释放，请等待释放完成。");
            _controllerClosing = true;
        }

        try
        {
            var errors = new List<Exception>();
            foreach (var connection in Connections)
            {
                try
                {
                    await connection.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    errors.Add(exception);
                }
            }
            _connections.Clear();

            foreach (var item in _controllers.ToArray())
            {
                try
                {
                    DisposeControllerCore(item.Key, item.Value);
                }
                catch (Exception exception)
                {
                    errors.Add(exception);
                }
            }

            lock (_controllerGate)
            {
                // 失败的控制器仍注册在管理器中，保留下一次 DisposeAsync 重试入口。
                _disposed = _controllers.IsEmpty;
            }
            if (_disposed) GC.SuppressFinalize(this);
            if (errors.Count > 0) throw new AggregateException("部分硬件资源释放失败", errors);
        }
        finally
        {
            lock (_controllerGate)
            {
                _controllerClosing = false;
            }
        }
    }

    private static async Task ExecuteForAllAsync(
        IEnumerable<IHardwareConnection> connections,
        Func<IHardwareConnection, Task> operation,
        string errorMessage)
    {
        var errors = new List<Exception>();
        foreach (var connection in connections)
        {
            try
            {
                await operation(connection).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }

        if (errors.Count > 0)
        {
            throw new AggregateException(errorMessage, errors);
        }
    }
}

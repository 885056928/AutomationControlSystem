using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using YK_Ethercat.Controls.Axis;
using YK_Ethercat.Controls.Core;
using YK_Ethercat.Controls.IO;
using YK_Ethercat.Controls.PDO;
using YK_Ethercat.Controls.SDO;
using YK_Ethercat.Controls.System;
using YK_Ethercat.Library;

namespace Hardware.Diagnostics;

/// <summary>工程测试会话。复用五类已封装接口，持有连接并回收本会话启动的运动；不调用任意原生函数。</summary>
public class YkDiagnosticSession : IDisposable
{
    private readonly YkClient _client;
    private volatile bool _connected;
    private volatile bool _controllerConnected;
    private readonly object _gate = new();
    private readonly HashSet<uint> _movingAxes = [];
    private bool _disposed;
    private static readonly IReadOnlyList<YkDiagnosticCommand> Catalog =
        new[] { ("Axis", typeof(YkAxis)), ("Io", typeof(YkIo)), ("System", typeof(YkSystem)), ("Pdo", typeof(YkPdo)), ("Sdo", typeof(YkSdo)) }
        .SelectMany(group => group.Item2.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName).OrderBy(method => method.Name, StringComparer.Ordinal)
            .Select(method => new YkDiagnosticCommand(group.Item1, method))).ToArray();
    public IReadOnlyList<YkDiagnosticCommand> Commands => Catalog;
    public YkDiagnosticSession() : this(new YkClient()) { }
    protected YkDiagnosticSession(YkClient client) => _client = client;
    // UI 状态不得取得原生调用锁；只在连接生命周期边界更新快照。
    public virtual bool IsConnected => _connected;
    public virtual bool IsControllerConnected => _controllerConnected;
    /// <summary>选择本机控制器句柄，Runtime 通道由系统页单独打开。</summary>
    public virtual void AttachLocalController()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try { _client.AttachLocalController(); } finally { UpdateConnectionState(); }
        }
    }
    /// <summary>仅连接远程控制器，保留通讯句柄供后续打开 Runtime 通道。</summary>
    public virtual void ConnectController(string address, uint port)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try { _client.ConnectController(address, port); } finally { UpdateConnectionState(); }
        }
    }
    /// <summary>打开当前控制器的 Runtime 通讯通道。</summary>
    public virtual void OpenRuntimeChannel()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try { _client.OpenRuntimeChannel(); } finally { UpdateConnectionState(); }
        }
    }
    /// <summary>确认本会话启动的轴已停止，再释放 Runtime 资源；保留控制器供重新打开。</summary>
    public virtual void CloseRuntimeChannel()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                EnsureOwnedAxesStopped();
                _client.CloseRuntimeChannel();
                _movingAxes.Clear();
            }
            finally { UpdateConnectionState(); }
        }
    }
    public virtual void ConnectLocal()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try { _client.ConnectLocal(); } finally { UpdateConnectionState(); }
        }
    }
    public virtual void Connect(string address, uint port)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try { _client.Connect(address, port); } finally { UpdateConnectionState(); }
        }
    }

    public virtual string Execute(string key, string json)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            // 库版本由 DLL 本身提供，可以在 Runtime 通道打开之前查询。
            if (!IsConnected && key != "System.GetSysVersion") throw new InvalidOperationException("请先连接优易控 Runtime。");
            var command = Catalog.SingleOrDefault(item => item.Key == key) ?? throw new ArgumentException("不支持的测试指令：" + key);
            var arguments = command.ParseParameters(json);
            object target = command.Group switch
            {
                "Axis" => _client.Axis, "Io" => _client.Io, "System" => _client.System,
                "Pdo" => _client.Pdo, "Sdo" => _client.Sdo, _ => throw new ArgumentException("未知分类")
            };
            object? result;
            try { result = command.Method.Invoke(target, arguments); }
            catch (TargetInvocationException error) when (error.InnerException is not null)
            { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
            if (command.Group == "Axis" && command.Name is "StartHome" or "MoveAbsolute" or "MoveRelative" or "MoveAbsoluteEx" or "MoveRelativeEx" or "MoveVelocity")
                _movingAxes.Add((uint)arguments[0]!);
            return command.Method.ReturnType == typeof(void)
                ? "SDK 已接受指令，请使用相应读取指令确认实际状态。"
                : JsonSerializer.Serialize(result, command.Method.ReturnType, YkDiagnosticCommand.JsonOptions);
        }
    }
    /// <summary>停止按明确轴号执行，不依赖当前指令选择或 JSON 编辑状态。</summary>
    public virtual void StopAxis(uint axisIndex)
    {
        lock (_gate) { ObjectDisposedException.ThrowIf(_disposed, this); _client.Axis.StopAxis(axisIndex, YKE_STOP_DEC.YKE_STOP_SEL_EMG); }
    }
    public virtual void Disconnect()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                EnsureOwnedAxesStopped();
                _client.Disconnect();
                _movingAxes.Clear();
            }
            finally { UpdateConnectionState(); }
        }
    }
    private void UpdateConnectionState()
    {
        _controllerConnected = _client.IsControllerConnected;
        _connected = _client.IsConnected;
    }
    private void EnsureOwnedAxesStopped()
    {
        var errors = new List<Exception>();
        if (_client.IsConnected)
        {
            // 先向所有本工具启动过的轴尝试停止，状态读取失败不能导致漏发停止。
            foreach (var axis in _movingAxes)
                try { StopOwnedAxis(axis); }
                catch (Exception error) { errors.Add(new InvalidOperationException($"轴 {axis} 停止失败", error)); }
            foreach (var axis in _movingAxes)
                try
                {
                    var elapsed = Stopwatch.StartNew();
                    while (IsOwnedAxisMoving(axis))
                    {
                        if (elapsed.Elapsed > TimeSpan.FromSeconds(3)) throw new TimeoutException($"轴 {axis} 停止确认超时。");
                        Thread.Sleep(25); // SDK 同步边界内有界回读，仅状态确认后才认为已停止。
                    }
                }
                catch (Exception error) { errors.Add(error); }
        }
        // 停止未确认时保留通道与轴归属，不能先释放资源后才报告失败。
        if (errors.Count > 0) throw new AggregateException("停止确认失败，连接已保留，请重试停止或关闭。", errors);
    }
    protected virtual void StopOwnedAxis(uint axis) => _client.Axis.StopAxis(axis, YKE_STOP_DEC.YKE_STOP_SEL_SMOOTH);
    protected virtual bool IsOwnedAxisMoving(uint axis) => _client.Axis.ReadAxisStatusBase(axis).active != 0;
    public virtual void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            Disconnect();
            _client.Dispose(); _disposed = true; _connected = _controllerConnected = false;
        }
    }
}

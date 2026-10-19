using System.Runtime.CompilerServices;
using YK_Ethercat.Library;
using YK_Ethercat.Controls.Axis;
using YK_Ethercat.Controls.SDO;
using YK_Ethercat.Controls.System;
using YK_Ethercat.Controls.PDO;
using YK_Ethercat.Controls.IO;

[assembly: InternalsVisibleTo("Tests")]
namespace YK_Ethercat.Controls.Core;

/// <summary>一个客户端拥有一个 SDK 连接；不自动连接、复位或启动设备。使用后须释放。</summary>
public sealed class YkClient : IDisposable
{
    private readonly object _gate = new();
    private readonly YkConnectionApi _api;
    private int? _handle;
    private bool _loaded, _disposed, _disconnecting, _runtimeRestartRequired;
    public YkAxis Axis { get; }
    public YkIo Io { get; }
    public YkSystem System { get; }
    public YkPdo Pdo { get; }
    public YkSdo Sdo { get; }
    public bool IsControllerConnected { get { lock (_gate) return _handle.HasValue && !_disposed && !_disconnecting; } }
    public bool IsConnected { get { lock (_gate) return _loaded && !_disposed && !_disconnecting && !_runtimeRestartRequired; } }
    public YkClient() : this(new YkConnectionApi()) { }
    internal YkClient(YkConnectionApi api)
    {
        _api = api;
        Axis = new(this); Io = new(this); System = new(this); Pdo = new(this); Sdo = new(this);
    }
    /// <summary>选择本机共享内存句柄 0；仅建立控制器阶段，不打开 Runtime 通道。</summary>
    public void AttachLocalController()
    {
        lock (_gate)
        {
            EnsureCanConnect();
            _handle = 0; _disconnecting = false;
        }
    }
    /// <summary>打开已选控制器的 Runtime 通道；失败保留通讯句柄，可重试。</summary>
    public void OpenRuntimeChannel()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_handle.HasValue || _disconnecting) throw new InvalidOperationException("优易控控制器未连接或正在释放。" );
            if (_loaded) throw new InvalidOperationException("优易控 Runtime 通道已经打开。" );
            YkException.Check("YKM_SysLoadLib", _api.Load(_handle.Value));
            _loaded = true;
            _runtimeRestartRequired = false;
        }
    }
    /// <summary>释放 Runtime 资源并保留控制器通讯句柄；失败保留通道状态，可重试。</summary>
    public void CloseRuntimeChannel()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_loaded || !_handle.HasValue || _disconnecting) throw new InvalidOperationException("优易控 Runtime 未连接。" );
            // 仅在 SDK 确认释放成功后清除状态，确保失败时仍可重试同一份资源。
            YkException.Check("YKM_SysUnloadLib", _api.Unload(_handle.Value));
            _loaded = false;
        }
    }
    /// <summary>使用本机 Runtime 的共享内存句柄 0；同一 Runtime 应复用一个客户端。</summary>
    public void ConnectLocal()
    {
        lock (_gate)
        {
            EnsureCanConnect();
            YkException.Check("YKM_SysLoadLib", _api.Load(0));
            _handle = 0; _loaded = true; _disconnecting = false; _runtimeRestartRequired = false;
        }
    }
    private void EnsureCanConnect()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_handle.HasValue) throw new InvalidOperationException("已有连接或待释放句柄，请先断开。" );
    }
    internal T Execute<T>(Func<int, T> operation)
    {
        // 单次 SDK 调用串行；不持锁等待运动或 SDO 完成，不在底层创建轮询线程。
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_loaded || !_handle.HasValue || _disconnecting || _runtimeRestartRequired) throw new InvalidOperationException("优易控 Runtime 未连接。" );
            return operation(_handle.Value);
        }
    }
    /// <summary>冷复位成功后通道不再代表可用 Runtime，但保留待卸载资源以供显式断开。</summary>
    internal void ColdReset(double delay)
    {
        Execute(handle =>
        {
            YkException.Check("YKM_SysColdReset", _api.ColdReset(handle, delay));
            _runtimeRestartRequired = true;
            return true;
        });
    }

    /// <summary>热复位沿用当前通道；返回成功仅说明 SDK 接受，完成状态由后续回读确认。</summary>
    internal void WarmReset(YKE_NODE master)
    {
        Execute(handle =>
        {
            YkException.Check("YKM_SysWarmReset", _api.WarmReset(handle, master));
            return true;
        });
    }

    internal T ExecuteLibrary<T>(Func<int, T> operation)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_disconnecting) throw new InvalidOperationException("优易控控制器资源尚未释放完成。" );
            // 库版本允许在打开 Runtime 前读取；没有选定控制器时查询本机库。
            return operation(_handle.GetValueOrDefault());
        }
    }
    public void Disconnect() { lock (_gate) { ObjectDisposedException.ThrowIf(_disposed, this); DisconnectCore(); } }
    private void DisconnectCore()
    {
        if (!_handle.HasValue) return;
        // 释放开始后状态不可再用于业务调用；失败仅保留资源所有权供重试。
        _disconnecting = true;
        var errors = new List<Exception>();
        if (_loaded)
        {
            try
            {
                YkException.Check("YKM_SysUnloadLib", _api.Unload(_handle.Value));
                _loaded = false;
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }
        if (!_loaded) _handle = null;
        if (!_handle.HasValue) _disconnecting = false;
        if (errors.Count > 0) throw new AggregateException("优易控连接释放失败。", errors);
    }
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            DisconnectCore(); _disposed = true;
        }
    }
}

// 隔离连接及会改变 Runtime 生命周期的复位调用，便于离线验证资源与状态变化。
internal class YkConnectionApi
{
    public virtual YKE_RESULT_CODE Load(int handle) => ProCon.YKM_SysLoadLib(handle);
    public virtual YKE_RESULT_CODE Unload(int handle) => ProCon.YKM_SysUnloadLib(handle);
    public virtual YKE_RESULT_CODE ColdReset(int handle, double delay) => ProCon.YKM_SysColdReset(handle, delay);
    public virtual YKE_RESULT_CODE WarmReset(int handle, YKE_NODE master) => ProCon.YKM_SysWarmReset(handle, master);
}

using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows.Threading;
using Common.Mvvm;
using Hardware.Diagnostics;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>IO 页扫描硬件映射并监控点位状态，所有读取与输出切换复用主窗口任务边界。</summary>
public sealed class IoViewModel : ObservableObject
{
    internal IoViewModel(MainWindowViewModel owner, YkDiagnosticSession session)
    {
        _owner = owner;
        _session = session;
        InputPoints = new ReadOnlyObservableCollection<IoPointViewModel>(_inputPoints);
        OutputPoints = new ReadOnlyObservableCollection<IoPointViewModel>(_outputPoints);
        RemovePointCommand = new RelayCommand(ExecuteRemovePoint, CanRemovePoint);
        TogglePointOutputCommand = new AsyncRelayCommand(ExecuteTogglePointOutput, CanTogglePointOutput, _owner.ReportError);
        ScanHardwareCommand = new AsyncRelayCommand(ExecuteScanHardware, CanScanHardware, _owner.ReportError);
        CancelScanCommand = new RelayCommand(ExecuteCancelScan, CanCancelScan);
        _readTimer.Tick += OnReadTimerTick;
    }

    #region 属性
    private readonly MainWindowViewModel _owner;
    private readonly YkDiagnosticSession _session;
    private readonly ObservableCollection<IoPointViewModel> _inputPoints = [];
    private readonly ObservableCollection<IoPointViewModel> _outputPoints = [];
    private const uint BitsPerByte = 8;
    private CancellationTokenSource? _scanCancellation;
    private bool _scanning;
    private string _scanStatus = "扫描有效字节并展开为位地址；映射容量不等同于实际物理通道数。";
    public string ScanStatus { get => _scanStatus; private set => SetProperty(ref _scanStatus, value); }
    private sealed record MappingScanResult(IReadOnlyList<uint> Inputs, IReadOnlyList<uint> Outputs, bool Cancelled);
    public ReadOnlyObservableCollection<IoPointViewModel> InputPoints { get; }
    public ReadOnlyObservableCollection<IoPointViewModel> OutputPoints { get; }
    public int InputPointCount => InputPoints.Count;
    public int OutputPointCount => OutputPoints.Count;
    // 与轴页一致采用 500ms；每轮真实返回后再计时，兼顾状态响应和控制器通讯负载。
    private static readonly TimeSpan ReadInterval = TimeSpan.FromMilliseconds(500);
    private readonly DispatcherTimer _readTimer = new(DispatcherPriority.Background) { Interval = ReadInterval };
    private bool _pageActive;
    private bool _reading;
    private bool _manualPending;
    private Task _automaticReadTask = Task.CompletedTask;
    private Task _pageEntryTask = Task.CompletedTask;
    // 只读轮询不反复禁用本页控件；输出操作一旦被接收，立即锁定列表直到实际执行完毕。
    public bool IsEditable => !_manualPending && !_owner.IsClosing && !_owner.IsConfirmationPending
        && (!_owner.IsBusy || _reading);
    public bool IsConnected => _session.IsConnected;
    #endregion

    #region 命令
    public RelayCommand RemovePointCommand { get; }
    public AsyncRelayCommand TogglePointOutputCommand { get; }
    public AsyncRelayCommand ScanHardwareCommand { get; }
    public RelayCommand CancelScanCommand { get; }
    #endregion

    #region 方法
    private bool CanScanHardware(object? parameter) => IsEditable && IsConnected
        && Supports("Io.ReadInputLocation") && Supports("Io.ReadOutputLocation")
        && _session.DigitalInputBitCapacity > 0 && _session.DigitalOutputBitCapacity > 0;

    private bool CanCancelScan(object? parameter) => _scanning && _scanCancellation is { IsCancellationRequested: false };
    private void ExecuteCancelScan(object? parameter) => CancelScan();

    /// <summary>取消只阻止后续查询；在途 SDK 调用仍由主窗口等待其真实返回。</summary>
    internal void CancelScan()
    {
        if (!CanCancelScan(null)) return;
        _scanCancellation!.Cancel();
        ScanStatus = "正在取消扫描，等待当前读取返回；监控列表未更改。";
        CancelScanCommand.RaiseCanExecuteChanged();
    }

    /// <summary>扫描优先于后续轮询，完整成功才合并结果；失败或取消不留下半套点位。</summary>
    private async Task ExecuteScanHardware(object? parameter)
    {
        using var cancellation = new CancellationTokenSource();
        _scanCancellation = cancellation;
        _scanning = true;
        _manualPending = true;
        ScanStatus = "正在扫描输入/输出硬件映射，请稍候；可取消后续查询。";
        RefreshState();
        try
        {
            await _automaticReadTask;
            if (cancellation.IsCancellationRequested || _owner.IsClosing || !IsConnected)
            {
                ScanStatus = "扫描已取消，监控列表未更改。";
                return;
            }
            if (!_owner.IsEditable) throw new InvalidOperationException("当前有其他操作正在执行，未扫描 IO 映射。");
            MappingScanResult? result = null;
            await _owner.RunAsync("扫描 IO 硬件映射", () => ReadHardwareMappings(cancellation.Token, out result),
                completed: _ => MergeHardwareMappings(result!, cancellation.IsCancellationRequested),
                reportStatus: false, failed: ReportScanFailure);
        }
        catch
        {
            ReportScanFailure();
            throw;
        }
        finally
        {
            _scanning = false;
            _manualPending = false;
            _scanCancellation = null;
            RefreshState();
        }
    }

    private string ReadHardwareMappings(CancellationToken cancellation, out MappingScanResult result)
    {
        var inputs = new List<uint>();
        var outputs = new List<uint>();
        ReadMappedBytes(false, _session.DigitalInputBitCapacity / BitsPerByte, inputs, cancellation);
        ReadMappedBytes(true, _session.DigitalOutputBitCapacity / BitsPerByte, outputs, cancellation);
        result = new MappingScanResult(inputs, outputs, cancellation.IsCancellationRequested);
        return "IO 硬件映射扫描已结束。";
    }

    /// <summary>无效字节是地址空洞，必须继续扫描；SDK 错误或异常 valid 不可伪装成空洞。</summary>
    private void ReadMappedBytes(bool output, uint capacity, List<uint> mapped, CancellationToken cancellation)
    {
        var key = output ? "Io.ReadOutputLocation" : "Io.ReadInputLocation";
        for (uint index = 0; index < capacity; index++)
        {
            if (cancellation.IsCancellationRequested) return;
            var json = JsonSerializer.Serialize(new { byteIndex = index });
            using var document = JsonDocument.Parse(_session.Execute(key, json));
            if (!document.RootElement.TryGetProperty("valid", out var flag))
                throw new InvalidOperationException($"{(output ? "输出" : "输入")}字节 {index} 的映射缺少有效标志。");
            var valid = flag.ValueKind switch
            {
                JsonValueKind.String when flag.GetString() == "YKE_TRUE" => true,
                JsonValueKind.String when flag.GetString() == "YKE_FALSE" => false,
                JsonValueKind.Number when flag.TryGetInt32(out var number) && number == 1 => true,
                JsonValueKind.Number when flag.TryGetInt32(out var number) && number == 0 => false,
                _ => throw new InvalidOperationException($"{(output ? "输出" : "输入")}字节 {index} 的映射有效标志无效。")
            };
            if (valid) mapped.Add(index);
        }
    }

    private void MergeHardwareMappings(MappingScanResult result, bool cancelled)
    {
        if (result.Cancelled || cancelled || _owner.IsClosing)
        {
            ScanStatus = "扫描已取消，监控列表未更改。";
            return;
        }
        var inputs = MergeMappedBytes(result.Inputs, _inputPoints, false);
        var outputs = MergeMappedBytes(result.Outputs, _outputPoints, true);
        ScanStatus = $"扫描完成：输入 {result.Inputs.Count} 个有效字节，输出 {result.Outputs.Count} 个有效字节；新增输入 {inputs} 个位地址，新增输出 {outputs} 个位地址。";
    }

    /// <summary>保留已有对象及状态，仅补齐未监控的位地址；不据此声明模块在线或物理通道数。</summary>
    private static int MergeMappedBytes(IReadOnlyList<uint> bytes, ObservableCollection<IoPointViewModel> points, bool output)
    {
        var existing = points.Select(point => (point.ByteIndex, point.BitOffset)).ToHashSet();
        var added = 0;
        foreach (var index in bytes)
        {
            for (uint bit = 0; bit < BitsPerByte; bit++)
            {
                if (!existing.Add((index, bit))) continue;
                points.Add(new IoPointViewModel(index, bit, output) { SequenceNumber = points.Count + 1 });
                added++;
            }
        }
        return added;
    }

    private void ReportScanFailure() => ScanStatus = "扫描失败，监控列表未更改，请查看底栏错误信息。";

    private bool ContainsPoint(IoPointViewModel point) => (point.IsOutput ? _outputPoints : _inputPoints).Contains(point);
    private bool CanRemovePoint(object? parameter) => IsEditable && parameter is IoPointViewModel point && ContainsPoint(point);
    private void ExecuteRemovePoint(object? parameter)
    {
        if (!CanRemovePoint(parameter)) return;
        var point = (IoPointViewModel)parameter!;
        var points = point.IsOutput ? _outputPoints : _inputPoints;
        points.Remove(point);
        // 序号表示当前显示顺序；移除只重排编号，硬件地址及已有点位对象保持不变。
        for (var index = 0; index < points.Count; index++) points[index].SequenceNumber = index + 1;
        point.SetState(null);
        RefreshState();
    }

    private bool CanTogglePointOutput(object? parameter) => IsEditable && IsConnected && parameter is IoPointViewModel { IsOutput: true } point
        && ContainsPoint(point) && Supports("Io.ReadOutputBit") && Supports("Io.WriteOutputBit");

    private Task ExecuteTogglePointOutput(object? parameter)
    {
        if (!CanTogglePointOutput(parameter)) return Task.CompletedTask;
        var point = (IoPointViewModel)parameter!;
        return ToggleOutputAsync(point.ByteIndex, point.BitOffset);
    }

    private bool Supports(string key) => _session.Commands.Any(command => command.Key == key);

    private string ReadState(bool output, uint index, uint bit, out bool readback)
    {
        readback = ReadBit(output, index, bit);
        return $"{(output ? "输出" : "输入")}字节 {index} 位 {bit} 实际状态：{StateText(readback)}。";
    }

    private bool ReadBit(bool output, uint index, uint bit)
    {
        var key = output ? "Io.ReadOutputBit" : "Io.ReadInputBit";
        return JsonSerializer.Deserialize<bool>(_session.Execute(key, JsonSerializer.Serialize(new { byteIndex = index, bitOffset = bit })));
    }

    /// <summary>固定表格输出地址，等待当前读取完成后串行切换，避免并发写入。</summary>
    private async Task ToggleOutputAsync(uint index, uint bit)
    {
        _manualPending = true;
        RefreshState();
        try
        {
            await _automaticReadTask;
            if (_owner.IsClosing || !IsConnected) return;
            if (!_owner.IsEditable)
                throw new InvalidOperationException("当前有其他操作正在执行，未切换输出状态。");
            bool readback = false;
            await _owner.RunAsync("切换输出状态",
                () => ToggleAndReadOutput(index, bit, out readback),
                completed: _ => SetRegisteredState(true, index, bit, readback), failed: () => SetRegisteredState(true, index, bit, null));
        }
        finally
        {
            _manualPending = false;
            RefreshState();
        }
    }

    /// <summary>在同一个受跟踪操作中完成读取、反转和回读，轮询不能插入切换步骤之间。</summary>
    private string ToggleAndReadOutput(uint index, uint bit, out bool readback)
    {
        var value = !ReadBit(true, index, bit);
        var json = JsonSerializer.Serialize(new { byteIndex = index, bitOffset = bit, value });
        _session.Commands.Single(command => command.Key == "Io.WriteOutputBit").ValidateParameters(json);
        return WriteAndReadOutput(index, bit, value, json, out readback);
    }

    /// <summary>只写指定输出位并回读；不一致则报告失败，不用目标值模拟成功。</summary>
    private string WriteAndReadOutput(uint index, uint bit, bool value, string json, out bool readback)
    {
        _session.Execute("Io.WriteOutputBit", json);
        readback = ReadBit(true, index, bit);
        if (readback != value)
            throw new InvalidOperationException($"输出字节 {index} 位 {bit} 回读与目标值不一致，请检查控制器。");
        return $"输出字节 {index} 位 {bit} 已切换，实际回读 {StateText(readback)}。";
    }

    private static string StateText(bool? state) => state.HasValue ? state.Value ? "ON" : "OFF" : "未知";

    private void SetRegisteredState(bool output, uint index, uint bit, bool? state)
    {
        foreach (var point in (output ? _outputPoints : _inputPoints).Where(point => point.ByteIndex == index && point.BitOffset == bit))
            point.SetState(state);
    }

    private void ClearSnapshot()
    {
        foreach (var point in _inputPoints.Concat(_outputPoints)) point.SetState(null);
    }

    /// <summary>每次进入时扫描硬件映射；扫描命令负责排队、取消及完整结果合并。</summary>
    internal Task EnterPageAsync()
    {
        if (_pageActive) return _pageEntryTask;
        SetPageActive(true);
        return _pageEntryTask = ScanHardwareCommand.ExecuteAsync(null);
    }

    /// <summary>只在可见页面轮询；切页、确认和忙碌期间暂停，不自动写输出。</summary>
    internal void SetPageActive(bool active)
    {
        _pageActive = active;
        UpdateReadSchedule();
    }

    private async void OnReadTimerTick(object? sender, EventArgs args)
    {
        try
        {
            await ReadAutomaticallyAsync();
        }
        catch (Exception error)
        {
            ClearSnapshot();
            _owner.ReportError(error);
        }
    }

    internal Task ReadAutomaticallyAsync()
    {
        if (!_pageActive || _reading || !HasReadableTargets()) return Task.CompletedTask;
        _automaticReadTask = ReadAutomaticCoreAsync();
        return _automaticReadTask;
    }

    /// <summary>当前轮询任务供手动操作等待；手动请求排队后不再启动本轮剩余读取。</summary>
    private async Task ReadAutomaticCoreAsync()
    {
        _reading = true;
        _readTimer.Stop();
        var points = _inputPoints.Concat(_outputPoints).ToArray();
        try
        {
            // 使用当前轮次的列表快照；移除中的点位不再回填，新增点位在下一轮读取。
            foreach (var point in points)
            {
                if (!CanContinueReading()) break;
                if (!ContainsPoint(point) || !Supports(point.IsOutput ? "Io.ReadOutputBit" : "Io.ReadInputBit")) continue;
                bool readback = false;
                await _owner.RunAsync("读取监控 IO 状态", () => ReadState(point.IsOutput, point.ByteIndex, point.BitOffset, out readback),
                    completed: _ => ApplyPointState(point, readback), reportStatus: false, failed: () => ApplyPointState(point, null));
            }
        }
        finally
        {
            _reading = false;
            RefreshState();
        }
    }

    private bool CanContinueReading() => _pageActive && !_manualPending && _owner.IsEditable && IsConnected;
    private bool HasReadableTargets() => !_manualPending && _owner.IsEditable && IsConnected
        && (_inputPoints.Count > 0 && Supports("Io.ReadInputBit") || _outputPoints.Count > 0 && Supports("Io.ReadOutputBit"));

    private void ApplyPointState(IoPointViewModel point, bool? state)
    {
        if (ContainsPoint(point)) point.SetState(state);
    }

    private void UpdateReadSchedule()
    {
        if (_pageActive && !_reading && HasReadableTargets()) _readTimer.Start();
        else _readTimer.Stop();
    }

    /// <summary>活动请求已由主窗口等待返回，关闭成功后解除计时订阅。</summary>
    internal void StopAutomaticReading()
    {
        _pageActive = false;
        _readTimer.Stop();
        _readTimer.Tick -= OnReadTimerTick;
    }

    internal void RefreshState()
    {
        if (!IsConnected) ClearSnapshot();
        foreach (var name in new[] { nameof(IsEditable), nameof(IsConnected), nameof(InputPointCount), nameof(OutputPointCount) })
            OnPropertyChanged(name);
        RemovePointCommand.RaiseCanExecuteChanged();
        TogglePointOutputCommand.RaiseCanExecuteChanged();
        ScanHardwareCommand.RaiseCanExecuteChanged();
        CancelScanCommand.RaiseCanExecuteChanged();
        UpdateReadSchedule();
    }
    #endregion
}

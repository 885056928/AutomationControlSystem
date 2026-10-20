using System.Globalization;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows.Threading;
using Common.Mvvm;
using Hardware.Diagnostics;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>IO 页按字节/位测试及添加监控点，所有读取与输出切换复用主窗口任务边界。</summary>
public sealed class IoViewModel : ObservableObject
{
    internal IoViewModel(MainWindowViewModel owner, YkDiagnosticSession session)
    {
        _owner = owner;
        _session = session;
        ReadInputCommand = new AsyncRelayCommand(ExecuteReadInput, CanReadInput, _owner.ReportError);
        ReadOutputCommand = new AsyncRelayCommand(ExecuteReadOutput, CanReadOutput, _owner.ReportError);
        ToggleOutputCommand = new AsyncRelayCommand(ExecuteToggleOutput, CanToggleOutput, _owner.ReportError);
        InputPoints = new ReadOnlyObservableCollection<IoPointViewModel>(_inputPoints);
        OutputPoints = new ReadOnlyObservableCollection<IoPointViewModel>(_outputPoints);
        AddInputCommand = new RelayCommand(ExecuteAddInput, CanAddInput);
        AddOutputCommand = new RelayCommand(ExecuteAddOutput, CanAddOutput);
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
    public string InputAddHint => IsAddressValid(false) && HasAddress(false) ? "该输入地址已添加。" : "";
    public string OutputAddHint => IsAddressValid(true) && HasAddress(true) ? "该输出地址已添加。" : "";
    // 与轴页一致采用 500ms；每轮真实返回后再计时，兼顾状态响应和控制器通讯负载。
    private static readonly TimeSpan ReadInterval = TimeSpan.FromMilliseconds(500);
    private readonly DispatcherTimer _readTimer = new(DispatcherPriority.Background) { Interval = ReadInterval };
    private bool _pageActive;
    private bool _reading;
    private bool _manualPending;
    private Task _automaticReadTask = Task.CompletedTask;
    private long _inputAddressVersion;
    private long _outputAddressVersion;
    private bool _editing;
    private string _inputByteIndex = "0";
    private string _outputByteIndex = "0";
    private string _inputBitOffset = "0";
    private string _outputBitOffset = "0";
    private bool? _inputState;
    private bool? _outputState;
    public bool? InputState => _inputState;
    public bool? OutputState => _outputState;
    public string InputStateText => StateText(InputState);
    public string OutputStateText => StateText(OutputState);
    // 只读轮询不反复禁用本页控件；手动操作一旦被接收，立即锁定地址直到实际执行完毕。
    public bool IsEditable => !_manualPending && !_owner.IsClosing && !_owner.IsConfirmationPending
        && (!_owner.IsBusy || _reading);
    public bool IsConnected => _session.IsConnected;
    public string InputByteIndex
    {
        get => _inputByteIndex;
        set => SetAddress(ref _inputByteIndex, value, nameof(InputByteIndex), false);
    }
    public string OutputByteIndex
    {
        get => _outputByteIndex;
        set => SetAddress(ref _outputByteIndex, value, nameof(OutputByteIndex), true);
    }
    public string InputBitOffset
    {
        get => _inputBitOffset;
        set => SetAddress(ref _inputBitOffset, value, nameof(InputBitOffset), false);
    }
    public string OutputBitOffset
    {
        get => _outputBitOffset;
        set => SetAddress(ref _outputBitOffset, value, nameof(OutputBitOffset), true);
    }
    public string InputValidationMessage => IsAddressValid(false) ? "" : "字节序号必须为非负整数，位偏移必须为 0～7。";
    public string OutputValidationMessage => IsAddressValid(true) ? "" : "字节序号必须为非负整数，位偏移必须为 0～7。";
    #endregion

    #region 命令
    public AsyncRelayCommand ReadInputCommand { get; }
    public AsyncRelayCommand ReadOutputCommand { get; }
    public AsyncRelayCommand ToggleOutputCommand { get; }
    public RelayCommand AddInputCommand { get; }
    public RelayCommand AddOutputCommand { get; }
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
                points.Add(new IoPointViewModel(index, bit, output));
                added++;
            }
        }
        return added;
    }

    private void ReportScanFailure() => ScanStatus = "扫描失败，监控列表未更改，请查看底栏错误信息。";

    private bool HasAddress(bool output)
    {
        if (!TryReadIndex(output ? OutputByteIndex : InputByteIndex, out var index)
            || !TryReadIndex(output ? OutputBitOffset : InputBitOffset, out var bit)) return false;
        return (output ? _outputPoints : _inputPoints).Any(point => point.ByteIndex == index && point.BitOffset == bit);
    }

    private bool CanAddInput(object? parameter) => CanAddPoint(false);
    private bool CanAddOutput(object? parameter) => CanAddPoint(true);
    private bool CanAddPoint(bool output) => IsEditable && IsAddressValid(output) && !HasAddress(output);
    private void ExecuteAddInput(object? parameter) => AddPoint(false);
    private void ExecuteAddOutput(object? parameter) => AddPoint(true);

    /// <summary>添加只修改本次会话列表，不连接设备、写输出或覆盖 Main 的 IO 配置。</summary>
    private void AddPoint(bool output)
    {
        if (!CanAddPoint(output)) return;
        var point = new IoPointViewModel(uint.Parse(output ? OutputByteIndex : InputByteIndex, CultureInfo.InvariantCulture),
            uint.Parse(output ? OutputBitOffset : InputBitOffset, CultureInfo.InvariantCulture), output);
        (output ? _outputPoints : _inputPoints).Add(point);
        RefreshState();
    }

    private bool ContainsPoint(IoPointViewModel point) => (point.IsOutput ? _outputPoints : _inputPoints).Contains(point);
    private bool CanRemovePoint(object? parameter) => IsEditable && parameter is IoPointViewModel point && ContainsPoint(point);
    private void ExecuteRemovePoint(object? parameter)
    {
        if (!CanRemovePoint(parameter)) return;
        var point = (IoPointViewModel)parameter!;
        (point.IsOutput ? _outputPoints : _inputPoints).Remove(point);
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

    /// <summary>地址改变即废弃该列旧值，确认及执行期间禁止切换请求目标。</summary>
    private void SetAddress(ref string field, string value, string name, bool output)
    {
        if (!IsEditable || !SetProperty(ref field, value, name)) return;
        if (output) _outputAddressVersion++;
        else _inputAddressVersion++;
        SetState(output, null);
        RefreshState();
    }

    private static bool TryReadIndex(string text, out uint index)
    {
        return uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out index);
    }

    private bool Supports(string key) => _session.Commands.Any(command => command.Key == key);

    private bool IsAddressValid(bool output)
    {
        return TryReadIndex(output ? OutputByteIndex : InputByteIndex, out _)
            && TryReadIndex(output ? OutputBitOffset : InputBitOffset, out var bit) && bit < 8;
    }

    private bool CanReadInput(object? parameter) => CanRead(false);
    private bool CanReadOutput(object? parameter) => CanRead(true);
    private bool CanRead(bool output)
    {
        return !_manualPending && _owner.IsEditable && IsConnected && IsAddressValid(output)
            && Supports(output ? "Io.ReadOutputBit" : "Io.ReadInputBit");
    }

    private Task ExecuteReadInput(object? parameter) => ReadStateAsync(false, true);
    private Task ExecuteReadOutput(object? parameter) => ReadStateAsync(true, true);

    /// <summary>两侧独立校验和读取；一侧地址无效不阻止另一侧的有效操作。</summary>
    private Task ReadStateAsync(bool output, bool reportStatus)
    {
        var index = uint.Parse(output ? OutputByteIndex : InputByteIndex, CultureInfo.InvariantCulture);
        var bit = uint.Parse(output ? OutputBitOffset : InputBitOffset, CultureInfo.InvariantCulture);
        var version = output ? _outputAddressVersion : _inputAddressVersion;
        bool readback = false;
        return _owner.RunAsync(output ? "读取输出状态" : "读取输入状态",
            () => ReadState(output, index, bit, out readback),
            completed: _ => ApplyReadState(output, readback, version, index, bit), reportStatus: reportStatus,
            failed: () => ApplyReadState(output, null, version, index, bit));
    }

    /// <summary>编辑地址可以与在途只读查询共存，但旧地址的结果或失败不得覆盖新地址状态。</summary>
    private void ApplyReadState(bool output, bool? state, long version, uint index, uint bit)
    {
        if (version == (output ? _outputAddressVersion : _inputAddressVersion)) SetState(output, state);
        SetRegisteredState(output, index, bit, state);
    }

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

    private bool CanToggleOutput(object? parameter)
    {
        return IsEditable && IsConnected && IsAddressValid(true)
            && Supports("Io.ReadOutputBit") && Supports("Io.WriteOutputBit");
    }

    /// <summary>接收一次点击后先等待当前轮询结束；目标在等待前固定，期间禁止改址或重复提交。</summary>
    private Task ExecuteToggleOutput(object? parameter)
    {
        var index = uint.Parse(OutputByteIndex, CultureInfo.InvariantCulture);
        var bit = uint.Parse(OutputBitOffset, CultureInfo.InvariantCulture);
        return ToggleOutputAsync(index, bit);
    }

    /// <summary>快速测试与列表输出共用同一排队、读取、切换及回读流程，避免并发写入。</summary>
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
                completed: _ => ApplyOutputResult(index, bit, readback), failed: () => ApplyOutputResult(index, bit, null));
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

    private void ApplyOutputResult(uint index, uint bit, bool? state)
    {
        if (TryReadIndex(OutputByteIndex, out var currentIndex) && TryReadIndex(OutputBitOffset, out var currentBit)
            && currentIndex == index && currentBit == bit) SetState(true, state);
        SetRegisteredState(true, index, bit, state);
    }

    private void SetRegisteredState(bool output, uint index, uint bit, bool? state)
    {
        foreach (var point in (output ? _outputPoints : _inputPoints).Where(point => point.ByteIndex == index && point.BitOffset == bit))
            point.SetState(state);
    }

    private void SetState(bool output, bool? value)
    {
        if (output)
        {
            if (!SetProperty(ref _outputState, value, nameof(OutputState))) return;
            OnPropertyChanged(nameof(OutputStateText));
        }
        else
        {
            if (!SetProperty(ref _inputState, value, nameof(InputState))) return;
            OnPropertyChanged(nameof(InputStateText));
        }
    }

    private void ClearOutputs() => SetState(true, null);
    private void ClearSnapshot()
    {
        SetState(false, null);
        ClearOutputs();
        foreach (var point in _inputPoints.Concat(_outputPoints)) point.SetState(null);
    }

    /// <summary>只在可见页面轮询；切页、编辑、确认和忙碌期间暂停，不自动写输出。</summary>
    internal void SetPageActive(bool active)
    {
        _pageActive = active;
        if (!active) _editing = false;
        UpdateReadSchedule();
    }

    internal void SetAddressEditing(bool editing)
    {
        _editing = editing;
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
        if (!_pageActive || _reading || _editing || !HasReadableTargets()) return Task.CompletedTask;
        _automaticReadTask = ReadAutomaticCoreAsync();
        return _automaticReadTask;
    }

    /// <summary>当前轮询任务供手动操作等待；手动请求排队后不再启动本轮剩余读取。</summary>
    private async Task ReadAutomaticCoreAsync()
    {
        _reading = true;
        _readTimer.Stop();
        var points = _inputPoints.Concat(_outputPoints).ToArray();
        var readAddresses = new HashSet<(bool Output, uint Index, uint Bit)>();
        try
        {
            if (CanRead(false))
            {
                readAddresses.Add((false, uint.Parse(InputByteIndex, CultureInfo.InvariantCulture), uint.Parse(InputBitOffset, CultureInfo.InvariantCulture)));
                await ReadStateAsync(false, false);
            }
            if (CanContinueReading() && CanRead(true))
            {
                readAddresses.Add((true, uint.Parse(OutputByteIndex, CultureInfo.InvariantCulture), uint.Parse(OutputBitOffset, CultureInfo.InvariantCulture)));
                await ReadStateAsync(true, false);
            }
            // 使用当前轮次的列表快照；移除中的点位不再回填，新增点位在下一轮读取。
            foreach (var point in points)
            {
                if (!CanContinueReading()) break;
                if (!ContainsPoint(point) || !Supports(point.IsOutput ? "Io.ReadOutputBit" : "Io.ReadInputBit")) continue;
                // 快速测试已读取同一地址时复用其回填，不在同一轮重复请求。
                if (readAddresses.Contains((point.IsOutput, point.ByteIndex, point.BitOffset))) continue;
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

    private bool CanContinueReading() => _pageActive && !_editing && !_manualPending && _owner.IsEditable && IsConnected;
    private bool HasReadableTargets() => CanRead(false) || CanRead(true) || !_manualPending && _owner.IsEditable && IsConnected
        && (_inputPoints.Count > 0 && Supports("Io.ReadInputBit") || _outputPoints.Count > 0 && Supports("Io.ReadOutputBit"));

    private void ApplyPointState(IoPointViewModel point, bool? state)
    {
        if (ContainsPoint(point)) point.SetState(state);
    }

    private void UpdateReadSchedule()
    {
        if (_pageActive && !_reading && !_editing && HasReadableTargets()) _readTimer.Start();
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
        foreach (var name in new[] { nameof(IsEditable), nameof(IsConnected), nameof(InputValidationMessage), nameof(OutputValidationMessage),
            nameof(InputPointCount), nameof(OutputPointCount), nameof(InputAddHint), nameof(OutputAddHint) })
            OnPropertyChanged(name);
        ReadInputCommand.RaiseCanExecuteChanged();
        ReadOutputCommand.RaiseCanExecuteChanged();
        ToggleOutputCommand.RaiseCanExecuteChanged();
        AddInputCommand.RaiseCanExecuteChanged();
        AddOutputCommand.RaiseCanExecuteChanged();
        RemovePointCommand.RaiseCanExecuteChanged();
        TogglePointOutputCommand.RaiseCanExecuteChanged();
        ScanHardwareCommand.RaiseCanExecuteChanged();
        CancelScanCommand.RaiseCanExecuteChanged();
        UpdateReadSchedule();
    }
    #endregion
}

using System.Globalization;
using System.Text.Json;
using System.Windows.Threading;
using Common.Mvvm;
using Hardware.Diagnostics;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>IO 页按字节序号及位偏移读写单个位，复用主窗口任务和确认边界。</summary>
public sealed class IoViewModel : ObservableObject
{
    internal IoViewModel(MainWindowViewModel owner, YkDiagnosticSession session)
    {
        _owner = owner;
        _session = session;
        ReadInputCommand = new AsyncRelayCommand(ExecuteReadInput, CanReadInput, _owner.ReportError);
        ReadOutputCommand = new AsyncRelayCommand(ExecuteReadOutput, CanReadOutput, _owner.ReportError);
        ToggleOutputCommand = new AsyncRelayCommand(ExecuteToggleOutput, CanToggleOutput, _owner.ReportError);
        _readTimer.Tick += OnReadTimerTick;
    }

    #region 属性
    private readonly MainWindowViewModel _owner;
    private readonly YkDiagnosticSession _session;
    // 与轴页一致采用 500ms；每轮真实返回后再计时，兼顾状态响应和控制器通讯负载。
    private static readonly TimeSpan ReadInterval = TimeSpan.FromMilliseconds(500);
    private readonly DispatcherTimer _readTimer = new(DispatcherPriority.Background) { Interval = ReadInterval };
    private bool _pageActive;
    private bool _reading;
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
    public bool IsEditable => _owner.IsEditable;
    public bool IsConnected => _session.IsConnected;
    public bool IsConfirmationPending => _owner.IsConfirmationPending;
    public string PendingSummary => _owner.PendingSummary;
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
    public AsyncRelayCommand ConfirmCommand => _owner.ConfirmCommand;
    public RelayCommand CancelCommand => _owner.CancelCommand;
    #endregion

    #region 方法
    /// <summary>地址改变即废弃该列旧值，确认及执行期间禁止切换请求目标。</summary>
    private void SetAddress(ref string field, string value, string name, bool output)
    {
        if (!IsEditable || !SetProperty(ref field, value, name)) return;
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
        return IsEditable && IsConnected && IsAddressValid(output)
            && Supports(output ? "Io.ReadOutputBit" : "Io.ReadInputBit");
    }

    private Task ExecuteReadInput(object? parameter) => ReadStateAsync(false, true);
    private Task ExecuteReadOutput(object? parameter) => ReadStateAsync(true, true);

    /// <summary>两侧独立校验和读取；一侧地址无效不阻止另一侧的有效操作。</summary>
    private Task ReadStateAsync(bool output, bool reportStatus)
    {
        var index = uint.Parse(output ? OutputByteIndex : InputByteIndex, CultureInfo.InvariantCulture);
        var bit = uint.Parse(output ? OutputBitOffset : InputBitOffset, CultureInfo.InvariantCulture);
        bool readback = false;
        return _owner.RunAsync(output ? "读取输出状态" : "读取输入状态",
            () => ReadState(output, index, bit, out readback),
            completed: _ => SetState(output, readback), reportStatus: reportStatus, failed: () => SetState(output, null));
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
        return CanRead(true) && Supports("Io.WriteOutputBit");
    }

    /// <summary>切换前重新读取实际状态，避免将旧快照或未知状态当作当前值；确认前不写输出。</summary>
    private async Task ExecuteToggleOutput(object? parameter)
    {
        var index = uint.Parse(OutputByteIndex, CultureInfo.InvariantCulture);
        var bit = uint.Parse(OutputBitOffset, CultureInfo.InvariantCulture);
        bool readback = false;
        bool? current = null;
        await _owner.RunAsync("读取待切换的输出状态",
            () => ReadState(true, index, bit, out readback),
            completed: CompleteRead, failed: ClearOutputs);
        if (!current.HasValue || !IsEditable || !IsConnected) return;
        var value = !current.Value;
        var json = JsonSerializer.Serialize(new { byteIndex = index, bitOffset = bit, value });
        _session.Commands.Single(command => command.Key == "Io.WriteOutputBit").ValidateParameters(json);
        var title = $"输出字节 {index} 位 {bit}：{StateText(current)} → {StateText(value)}";
        await _owner.RequestConfirmedOperation(title, json, () => WriteOutputAsync(index, bit, value, json));

        // 仅在读取真实成功后允许生成切换请求，异常不能被默认 false 掩盖。
        void CompleteRead(string result)
        {
            current = readback;
            SetState(true, readback);
        }
    }

    private Task WriteOutputAsync(uint index, uint bit, bool value, string json)
    {
        bool readback = false;
        return _owner.RunAsync("切换输出状态",
            () => WriteAndReadOutput(index, bit, value, json, out readback),
            completed: _ => SetState(true, readback), failed: ClearOutputs);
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

    internal async Task ReadAutomaticallyAsync()
    {
        if (!_pageActive || _reading || _editing || !(CanRead(false) || CanRead(true))) return;
        _reading = true;
        _readTimer.Stop();
        try
        {
            if (CanRead(false)) await ReadStateAsync(false, false);
            if (CanRead(true)) await ReadStateAsync(true, false);
        }
        finally
        {
            _reading = false;
            UpdateReadSchedule();
        }
    }

    private void UpdateReadSchedule()
    {
        if (_pageActive && !_reading && !_editing && (CanRead(false) || CanRead(true))) _readTimer.Start();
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
        foreach (var name in new[] { nameof(IsEditable), nameof(IsConnected), nameof(IsConfirmationPending), nameof(PendingSummary), nameof(InputValidationMessage), nameof(OutputValidationMessage) })
            OnPropertyChanged(name);
        ReadInputCommand.RaiseCanExecuteChanged();
        ReadOutputCommand.RaiseCanExecuteChanged();
        ToggleOutputCommand.RaiseCanExecuteChanged();
        UpdateReadSchedule();
    }
    #endregion
}

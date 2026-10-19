using System.Globalization;
using System.Text.Json;
using System.Windows.Threading;
using Common.Mvvm;
using Hardware.Diagnostics;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>IO 页按 Runtime 全局字节读状态、按位写输出，复用主窗口任务和确认边界。</summary>
public sealed class IoViewModel : ObservableObject
{
    internal IoViewModel(MainWindowViewModel owner, YkDiagnosticSession session)
    {
        _owner = owner;
        _session = session;
        Inputs = Enumerable.Range(0, 8).Select(bit => new IoPointViewModel((uint)bit)).ToArray();
        Outputs = Enumerable.Range(0, 8).Select(bit => new IoPointViewModel((uint)bit)).ToArray();
        RefreshCommand = new AsyncRelayCommand(ExecuteRefresh, CanRefresh, _owner.ReportError);
        SetOutputOnCommand = new AsyncRelayCommand(ExecuteSetOutputOn, CanWriteOutput, _owner.ReportError);
        SetOutputOffCommand = new AsyncRelayCommand(ExecuteSetOutputOff, CanWriteOutput, _owner.ReportError);
        _readTimer.Tick += OnReadTimerTick;
    }

    #region 属性
    private readonly MainWindowViewModel _owner;
    private readonly YkDiagnosticSession _session;
    private static readonly TimeSpan ReadInterval = TimeSpan.FromMilliseconds(500);
    private readonly DispatcherTimer _readTimer = new(DispatcherPriority.Background) { Interval = ReadInterval };
    private bool _pageActive;
    private bool _reading;
    private bool _editing;
    private string _inputByteIndex = "0";
    private string _outputByteIndex = "0";
    public IReadOnlyList<IoPointViewModel> Inputs { get; }
    public IReadOnlyList<IoPointViewModel> Outputs { get; }
    public bool IsEditable => _owner.IsEditable;
    public bool IsConnected => _session.IsConnected;
    public bool IsConfirmationPending => _owner.IsConfirmationPending;
    public string PendingSummary => _owner.PendingSummary;
    public string InputByteIndex
    {
        get => _inputByteIndex;
        set => SetAddress(ref _inputByteIndex, value, nameof(InputByteIndex), Inputs);
    }
    public string OutputByteIndex
    {
        get => _outputByteIndex;
        set => SetAddress(ref _outputByteIndex, value, nameof(OutputByteIndex), Outputs);
    }
    public string AddressValidationMessage => TryReadIndex(InputByteIndex, out _) && TryReadIndex(OutputByteIndex, out _)
        ? "" : "Runtime 字节索引必须为非负整数；有效地址以控制器实际配置为准。";
    #endregion

    #region 命令
    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand SetOutputOnCommand { get; }
    public AsyncRelayCommand SetOutputOffCommand { get; }
    public AsyncRelayCommand ConfirmCommand => _owner.ConfirmCommand;
    public RelayCommand CancelCommand => _owner.CancelCommand;
    #endregion

    #region 方法
    /// <summary>地址改变即废弃该列旧值，确认及执行期间禁止切换请求目标。</summary>
    private void SetAddress(ref string field, string value, string name, IReadOnlyList<IoPointViewModel> points)
    {
        if (!IsEditable || !SetProperty(ref field, value, name)) return;
        UpdatePoints(points, null);
        RefreshState();
    }

    private static bool TryReadIndex(string text, out uint index)
    {
        return uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out index);
    }

    private bool Supports(string key) => _session.Commands.Any(command => command.Key == key);

    private bool CanRefresh(object? parameter)
    {
        return IsEditable && IsConnected && AddressValidationMessage.Length == 0
            && Supports("Io.ReadInputByte") && Supports("Io.ReadOutputByte");
    }

    private Task ExecuteRefresh(object? parameter) => ReadSnapshotAsync(true);

    /// <summary>两列读取串行完成后再更新，避免一次失败留下半组旧值。</summary>
    private Task ReadSnapshotAsync(bool reportStatus)
    {
        var input = uint.Parse(InputByteIndex, CultureInfo.InvariantCulture);
        var output = uint.Parse(OutputByteIndex, CultureInfo.InvariantCulture);
        byte inputValue = 0;
        byte outputValue = 0;
        return _owner.RunAsync("读取 IO 状态",
            () => ReadSnapshot(input, output, out inputValue, out outputValue),
            completed: _ => UpdateSnapshot(inputValue, outputValue), reportStatus: reportStatus, failed: ClearSnapshot);
    }

    private string ReadSnapshot(uint input, uint output, out byte inputValue, out byte outputValue)
    {
        inputValue = ReadByte("Io.ReadInputByte", input);
        outputValue = ReadByte("Io.ReadOutputByte", output);
        return $"IO 状态已读取：输入字节 {input} = {inputValue}，输出字节 {output} = {outputValue}。";
    }

    private byte ReadByte(string key, uint index)
    {
        return JsonSerializer.Deserialize<byte>(_session.Execute(key, JsonSerializer.Serialize(new { byteIndex = index })));
    }

    private bool CanWriteOutput(object? parameter)
    {
        return IsEditable && IsConnected && TryReadIndex(OutputByteIndex, out _)
            && parameter is IoPointViewModel point && Outputs.Contains(point)
            && Supports("Io.WriteOutputBit") && Supports("Io.ReadOutputByte");
    }

    private Task ExecuteSetOutputOn(object? parameter) => RequestOutput((IoPointViewModel)parameter!, true);
    private Task ExecuteSetOutputOff(object? parameter) => RequestOutput((IoPointViewModel)parameter!, false);

    /// <summary>只允许修改本页输出位，确认快照固定字节、位及目标值，不做整字节读改写。</summary>
    private Task RequestOutput(IoPointViewModel point, bool value)
    {
        var index = uint.Parse(OutputByteIndex, CultureInfo.InvariantCulture);
        var json = JsonSerializer.Serialize(new { byteIndex = index, bitOffset = point.BitOffset, value });
        _session.Commands.Single(command => command.Key == "Io.WriteOutputBit").ValidateParameters(json);
        var title = $"输出字节 {index} 位 {point.BitOffset} {(value ? "置位（ON）" : "复位（OFF）")}";
        return _owner.RequestConfirmedOperation(title, json, () => WriteOutputAsync(index, point.BitOffset, value, json));
    }

    private Task WriteOutputAsync(uint index, uint bit, bool value, string json)
    {
        byte readback = 0;
        return _owner.RunAsync("写入输出位",
            () => WriteAndReadOutput(index, bit, value, json, out readback),
            completed: _ => UpdatePoints(Outputs, readback), failed: ClearOutputs);
    }

    /// <summary>写后回读实际输出；值不一致视为失败，不用目标值模拟成功。</summary>
    private string WriteAndReadOutput(uint index, uint bit, bool value, string json, out byte readback)
    {
        _session.Execute("Io.WriteOutputBit", json);
        readback = ReadByte("Io.ReadOutputByte", index);
        if (((readback >> (int)bit & 1) != 0) != value)
            throw new InvalidOperationException($"输出字节 {index} 位 {bit} 回读与目标值不一致，请检查控制器。");
        return $"输出字节 {index} 位 {bit} 已{(value ? "置位" : "复位")}，实际回读 {(value ? "ON" : "OFF")}。";
    }

    private static void UpdatePoints(IReadOnlyList<IoPointViewModel> points, byte? value)
    {
        foreach (var point in points)
            point.Update(value.HasValue ? (value.Value & 1 << (int)point.BitOffset) != 0 : null);
    }

    private void UpdateSnapshot(byte input, byte output)
    {
        UpdatePoints(Inputs, input);
        UpdatePoints(Outputs, output);
    }

    private void ClearOutputs() => UpdatePoints(Outputs, null);
    private void ClearSnapshot()
    {
        UpdatePoints(Inputs, null);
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
        if (!_pageActive || _reading || _editing || !CanRefresh(null)) return;
        _reading = true;
        _readTimer.Stop();
        try
        {
            await ReadSnapshotAsync(false);
        }
        finally
        {
            _reading = false;
            UpdateReadSchedule();
        }
    }

    private void UpdateReadSchedule()
    {
        if (_pageActive && !_reading && !_editing && CanRefresh(null)) _readTimer.Start();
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
        foreach (var name in new[] { nameof(IsEditable), nameof(IsConnected), nameof(IsConfirmationPending), nameof(PendingSummary), nameof(AddressValidationMessage) })
            OnPropertyChanged(name);
        RefreshCommand.RaiseCanExecuteChanged();
        SetOutputOnCommand.RaiseCanExecuteChanged();
        SetOutputOffCommand.RaiseCanExecuteChanged();
        UpdateReadSchedule();
    }
    #endregion
}

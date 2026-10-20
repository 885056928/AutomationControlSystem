using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Common.Mvvm;
using Hardware.Diagnostics;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>PDO/SDO 诊断页：固定读写参数并经 Hardware 会话执行，SDO 提交与完成分开显示。</summary>
public sealed class PdoSdoViewModel : ObservableObject
{
    internal PdoSdoViewModel(MainWindowViewModel owner, YkDiagnosticSession session)
    {
        _owner = owner;
        _session = session;
        ReadPdoCommand = new AsyncRelayCommand(ExecuteReadPdo, CanReadPdo, _owner.ReportError);
        WritePdoCommand = new AsyncRelayCommand(ExecuteWritePdo, CanWritePdo, _owner.ReportError);
        ReadSdoCommand = new AsyncRelayCommand(ExecuteReadSdo, CanReadSdo, _owner.ReportError);
        WriteSdoCommand = new AsyncRelayCommand(ExecuteWriteSdo, CanWriteSdo, _owner.ReportError);
        QuerySdoCommand = new AsyncRelayCommand(ExecuteQuerySdo, CanQuerySdo, _owner.ReportError);
        ReadIdleCountCommand = new AsyncRelayCommand(ExecuteReadIdleCount, CanReadIdleCount, _owner.ReportError);
    }

    #region 属性
    private readonly MainWindowViewModel _owner;
    private readonly YkDiagnosticSession _session;
    // 这是工具单次缓冲区的上限，避免误输巨大长度；不代表控制器 PDO 映射容量。
    private const int MaximumPdoWords = 4096;
    private string _master = "YKE_ECAT_A";
    private string _slaveIndex = "0";
    private string _pdoAddressMode = "G 索引";
    private string _pdoGIndex = "0";
    private string _pdoIndex = "0x6040";
    private string _pdoSubIndex = "0";
    private string _pdoWordCount = "1";
    private string _pdoData = "0";
    private string _sdoIndex = "0x1000";
    private string _sdoSubIndex = "0";
    private string _sdoByteCount = "4";
    private string _sdoValue = "0";
    private uint? _queueIndex;
    private string? _queueMaster;
    private bool _queueWrite;
    private string _queueInfo = "尚未提交 SDO 请求。";
    private string _pdoResult = "尚未执行 PDO 操作。";
    private string _sdoResult = "提交后查询队列状态，完成前数据不可用。";
    private string _idleCount = "--";
    private int _selectedTab;
    public bool IsEditable => _owner.IsEditable;
    public bool IsConnected => _session.IsConnected;
    public IReadOnlyDictionary<string, string> Masters { get; } = new Dictionary<string, string>
    {
        ["YKE_ECAT_A"] = "主站 A", ["YKE_ECAT_B"] = "主站 B",
        ["YKE_ECAT_C"] = "主站 C", ["YKE_ECAT_D"] = "主站 D",
        ["YKE_NODE_E"] = "节点 E", ["YKE_NODE_F"] = "节点 F",
        ["YKE_NODE_G"] = "节点 G", ["YKE_NODE_H"] = "节点 H"
    };
    public IReadOnlyList<string> PdoAddressModes { get; } = ["G 索引", "对象索引"];
    public string Master { get => _master; set => SetInput(ref _master, value, nameof(Master), true); }
    public string SlaveIndex { get => _slaveIndex; set => SetInput(ref _slaveIndex, value, nameof(SlaveIndex), true); }
    public string PdoAddressMode { get => _pdoAddressMode; set => SetInput(ref _pdoAddressMode, value, nameof(PdoAddressMode)); }
    public bool IsGIndexMode => PdoAddressMode == "G 索引";
    public bool IsObjectMode => PdoAddressMode == "对象索引";
    public string PdoGIndex { get => _pdoGIndex; set => SetInput(ref _pdoGIndex, value, nameof(PdoGIndex)); }
    public string PdoIndex { get => _pdoIndex; set => SetInput(ref _pdoIndex, value, nameof(PdoIndex)); }
    public string PdoSubIndex { get => _pdoSubIndex; set => SetInput(ref _pdoSubIndex, value, nameof(PdoSubIndex)); }
    public string PdoWordCount { get => _pdoWordCount; set => SetInput(ref _pdoWordCount, value, nameof(PdoWordCount)); }
    public string PdoData { get => _pdoData; set => SetInput(ref _pdoData, value, nameof(PdoData)); }
    public string SdoIndex { get => _sdoIndex; set => SetInput(ref _sdoIndex, value, nameof(SdoIndex)); }
    public string SdoSubIndex { get => _sdoSubIndex; set => SetInput(ref _sdoSubIndex, value, nameof(SdoSubIndex)); }
    public string SdoByteCount { get => _sdoByteCount; set => SetInput(ref _sdoByteCount, value, nameof(SdoByteCount)); }
    public string SdoValue { get => _sdoValue; set => SetInput(ref _sdoValue, value, nameof(SdoValue)); }
    public int SelectedTab { get => _selectedTab; set { if (IsEditable) SetProperty(ref _selectedTab, value); } }
    public string PdoResult { get => _pdoResult; private set => SetProperty(ref _pdoResult, value); }
    public string SdoResult { get => _sdoResult; private set => SetProperty(ref _sdoResult, value); }
    public string SdoQueueInfo { get => _queueInfo; private set => SetProperty(ref _queueInfo, value); }
    public string IdleCount { get => _idleCount; private set => SetProperty(ref _idleCount, value); }
    public string CommonValidationMessage => Masters.ContainsKey(Master) && TryNumber(SlaveIndex, out _) ? "" : "请选择有效主站，从站序号须为非负整数。";
    public string PdoAddressValidationMessage => IsGIndexMode ? TryNumber(PdoGIndex, out _) ? "" : "G 索引须为非负整数。"
        : IsObjectMode && ValidObject(PdoIndex, PdoSubIndex) ? "" : "对象索引范围 0～65535，子索引范围 0～255。";
    public string PdoReadValidationMessage => TryNumber(PdoWordCount, out var count) && count is > 0 and <= MaximumPdoWords ? "" : "读取字数须为 1～4096，每字为 16 位。";
    public string PdoWriteValidationMessage => TryWords(PdoData, out _) ? "" : "写入数据须为 1～4096 个 0～65535 的整数，以空格或逗号分隔。";
    public string SdoAddressValidationMessage => ValidObject(SdoIndex, SdoSubIndex) && TryNumber(SdoByteCount, out var size) && size is >= 1 and <= 4
        ? "" : "对象索引范围 0～65535，子索引 0～255，传输长度为 1～4 字节。";
    public string SdoWriteValidationMessage => TryNumber(SdoValue, out var value) && TryNumber(SdoByteCount, out var size)
        && size is >= 1 and <= 4 && (size == 4 || value < (1u << (int)(size * 8))) ? "" : "写入值必须为非负整数，且不能超出所选字节长度。";
    #endregion

    #region 命令
    public AsyncRelayCommand ReadPdoCommand { get; }
    public AsyncRelayCommand WritePdoCommand { get; }
    public AsyncRelayCommand ReadSdoCommand { get; }
    public AsyncRelayCommand WriteSdoCommand { get; }
    public AsyncRelayCommand QuerySdoCommand { get; }
    public AsyncRelayCommand ReadIdleCountCommand { get; }
    #endregion

    #region 方法
    private void SetInput(ref string field, string value, string name, bool changeTarget = false)
    {
        if (!IsEditable || !SetProperty(ref field, value ?? "", name)) return;
        if (changeTarget)
        {
            InvalidateSdoQueue();
            IdleCount = "--";
        }
        if (changeTarget || name.StartsWith("Pdo", StringComparison.Ordinal)) PdoResult = "参数已更改，请重新执行 PDO 操作。";
        RefreshState();
    }

    /// <summary>同时接受十进制及显式 0x 十六进制，拒绝负数、浮点和溢出值。</summary>
    private static bool TryNumber(string text, out uint value)
    {
        var input = text.Trim();
        return input.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? uint.TryParse(input.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value)
            : uint.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static uint Number(string text) => TryNumber(text, out var value) ? value : throw new ArgumentException("数值无效：" + text);
    private static bool ValidObject(string index, string subIndex) => TryNumber(index, out var item) && item <= ushort.MaxValue
        && TryNumber(subIndex, out var sub) && sub <= byte.MaxValue;

    private static bool TryWords(string text, out ushort[] data)
    {
        var items = text.Split([' ', ',', ';', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        data = [];
        if (items.Length is 0 or > MaximumPdoWords) return false;
        var words = new ushort[items.Length];
        for (var i = 0; i < items.Length; i++)
        {
            if (!TryNumber(items[i], out var value) || value > ushort.MaxValue) return false;
            words[i] = (ushort)value;
        }
        data = words;
        return true;
    }

    private bool CanUse(string key) => IsEditable && IsConnected && CommonValidationMessage.Length == 0
        && _session.Commands.Any(command => command.Key == key);
    private string PdoKey(bool write) => "Pdo." + (write ? "Write" : "Read") + (IsGIndexMode ? "Index" : "Object");
    private bool CanReadPdo(object? parameter) => CanUse(PdoKey(false)) && PdoAddressValidationMessage.Length == 0 && PdoReadValidationMessage.Length == 0;
    private bool CanWritePdo(object? parameter) => CanUse(PdoKey(true)) && PdoAddressValidationMessage.Length == 0 && PdoWriteValidationMessage.Length == 0;
    private bool CanReadSdo(object? parameter) => CanUse("Sdo.BeginRead") && SdoAddressValidationMessage.Length == 0;
    private bool CanWriteSdo(object? parameter) => CanUse("Sdo.BeginWrite") && SdoAddressValidationMessage.Length == 0 && SdoWriteValidationMessage.Length == 0;
    private bool CanQuerySdo(object? parameter) => CanUse("Sdo.ReadStatus") && _queueIndex.HasValue && _queueMaster == Master;
    private bool CanReadIdleCount(object? parameter) => IsEditable && IsConnected && Masters.ContainsKey(Master)
        && _session.Commands.Any(command => command.Key == "Sdo.GetIdleCount");

    private JsonObject CommonRequest() => new() { ["master"] = Master, ["slaveIndex"] = Number(SlaveIndex) };

    private JsonObject PdoRequest(bool write)
    {
        var request = CommonRequest();
        if (IsGIndexMode) request["gIndex"] = Number(PdoGIndex);
        else
        {
            request["index"] = Number(PdoIndex);
            request["subIndex"] = Number(PdoSubIndex);
        }
        if (write)
        {
            if (!TryWords(PdoData, out var words)) throw new ArgumentException(PdoWriteValidationMessage);
            request["data"] = JsonSerializer.SerializeToNode(words);
        }
        else request["wordCount"] = (int)Number(PdoWordCount);
        return request;
    }

    private Task ExecuteReadPdo(object? parameter)
    {
        PdoResult = "正在读取 PDO…";
        return Send("读取 PDO", PdoKey(false), PdoRequest(false), UpdatePdoReadResult, ClearPdoResult);
    }

    private Task ExecuteWritePdo(object? parameter)
    {
        PdoResult = "正在写入 PDO…";
        return Send("写入 PDO", PdoKey(true), PdoRequest(true), UpdatePdoWriteResult, ClearPdoResult);
    }

    /// <summary>PDO 长度按 16 位字计数，读取数量必须与请求一致，不补零或猜测字节序。</summary>
    private void UpdatePdoReadResult(string result)
    {
        var data = JsonSerializer.Deserialize<ushort[]>(result) ?? throw new InvalidOperationException("PDO 返回数据无效。");
        if (data.Length != Number(PdoWordCount)) throw new InvalidOperationException("PDO 返回字数与请求不一致。");
        PdoResult = $"已读取 {data.Length} 个 16 位字。\n十进制：{string.Join(", ", data)}\n十六进制：{string.Join(", ", data.Select(value => "0x" + value.ToString("X4", CultureInfo.InvariantCulture)))}";
    }

    private void UpdatePdoWriteResult(string result) => PdoResult = result;
    private void ClearPdoResult() => PdoResult = "PDO 操作失败，请查看底栏错误信息。";

    private Task ExecuteReadSdo(object? parameter) => SubmitSdo(false);
    private Task ExecuteWriteSdo(object? parameter) => SubmitSdo(true);

    /// <summary>提交只记录最新请求的队列索引及原始目标，不将 SDK 接受误认为传输完成。</summary>
    private Task SubmitSdo(bool write)
    {
        var request = CommonRequest();
        request["index"] = Number(SdoIndex);
        request["subIndex"] = Number(SdoSubIndex);
        request["byteCount"] = Number(SdoByteCount);
        if (write) request["value"] = Number(SdoValue);
        var master = Master;
        var description = $"{Masters[master]} / 从站 {Number(SlaveIndex)} / 对象 0x{Number(SdoIndex):X4}:{Number(SdoSubIndex)} / {(write ? "写入" : "读取")} {Number(SdoByteCount)} 字节";
        InvalidateSdoQueue();
        SdoResult = "正在提交 SDO 请求…";
        return Send(write ? "提交 SDO 写入" : "提交 SDO 读取", write ? "Sdo.BeginWrite" : "Sdo.BeginRead", request,
            result => CaptureSdoQueue(result, write, master, description), ClearSdoResult);
    }

    private void CaptureSdoQueue(string result, bool write, string master, string description)
    {
        _queueIndex = JsonSerializer.Deserialize<uint>(result);
        _queueMaster = master;
        _queueWrite = write;
        SdoQueueInfo = $"队列 {_queueIndex} · {description}";
        SdoResult = "请求已提交，尚未确认完成；请查询状态。";
        QuerySdoCommand.RaiseCanExecuteChanged();
    }

    private Task ExecuteQuerySdo(object? parameter)
    {
        var request = new JsonObject { ["master"] = _queueMaster, ["queueIndex"] = _queueIndex!.Value };
        return Send("查询 SDO 状态", "Sdo.ReadStatus", request, UpdateSdoStatus, ClearSdoResult);
    }

    /// <summary>只有 valid 明确为真才显示读取数据；写入状态不冒充读取回验。</summary>
    private void UpdateSdoStatus(string result)
    {
        using var document = JsonDocument.Parse(result);
        var status = document.RootElement;
        var valid = status.GetProperty("valid");
        var completed = valid.ValueKind switch
        {
            JsonValueKind.String when valid.GetString() == "YKE_TRUE" => true,
            JsonValueKind.String when valid.GetString() == "YKE_FALSE" => false,
            JsonValueKind.Number when valid.GetInt32() == 1 => true,
            JsonValueKind.Number when valid.GetInt32() == 0 => false,
            _ => throw new InvalidOperationException("SDO 返回的 valid 状态无效。")
        };
        if (!completed)
        {
            SdoResult = "请求尚未完成，数据暂不可用。";
            return;
        }
        var time = status.GetProperty("tim").GetDouble();
        if (!double.IsFinite(time) || time < 0) throw new InvalidOperationException("SDO 返回的耗时无效。");
        SdoResult = _queueWrite ? $"写入请求已完成，耗时 {time.ToString("0.###", CultureInfo.InvariantCulture)} ms；未进行对象回读验证。"
            : $"读取已完成，数据有效：{status.GetProperty("data").GetUInt32()} (0x{status.GetProperty("data").GetUInt32():X8})\n耗时：{time.ToString("0.###", CultureInfo.InvariantCulture)} ms。";
    }

    private Task ExecuteReadIdleCount(object? parameter)
    {
        return Send("查询 SDO 空闲队列数", "Sdo.GetIdleCount", new JsonObject { ["master"] = Master }, UpdateIdleCount, ClearIdleCount);
    }

    private void UpdateIdleCount(string result) => IdleCount = JsonSerializer.Deserialize<uint>(result).ToString(CultureInfo.InvariantCulture);
    private void ClearIdleCount() => IdleCount = "--";
    private void ClearSdoResult() => SdoResult = "SDO 操作失败，请查看底栏错误信息。";

    /// <summary>索引只属于本连接本主站的队列；断开、复位及切换目标后禁止沿用旧索引。</summary>
    internal void InvalidateSdoQueue()
    {
        _queueIndex = null;
        _queueMaster = null;
        SdoQueueInfo = "尚未提交 SDO 请求。";
        SdoResult = "提交后查询队列状态，完成前数据不可用。";
        QuerySdoCommand.RaiseCanExecuteChanged();
    }

    private Task Send(string title, string key, JsonObject request, Action<string> completed, Action failed)
    {
        var json = request.ToJsonString();
        _session.Commands.Single(command => command.Key == key).ValidateParameters(json);
        return _owner.RunAsync(title, () => _session.Execute(key, json), completed: completed, failed: failed);
    }

    internal void RefreshState()
    {
        if (!IsConnected)
        {
            InvalidateSdoQueue();
            IdleCount = "--";
            PdoResult = "请先在系统页连接控制器。";
        }
        foreach (var name in new[] { nameof(IsEditable), nameof(IsConnected), nameof(IsGIndexMode), nameof(IsObjectMode),
            nameof(CommonValidationMessage), nameof(PdoAddressValidationMessage), nameof(PdoReadValidationMessage),
            nameof(PdoWriteValidationMessage), nameof(SdoAddressValidationMessage), nameof(SdoWriteValidationMessage) }) OnPropertyChanged(name);
        ReadPdoCommand.RaiseCanExecuteChanged();
        WritePdoCommand.RaiseCanExecuteChanged();
        ReadSdoCommand.RaiseCanExecuteChanged();
        WriteSdoCommand.RaiseCanExecuteChanged();
        QuerySdoCommand.RaiseCanExecuteChanged();
        ReadIdleCountCommand.RaiseCanExecuteChanged();
    }
    #endregion
}

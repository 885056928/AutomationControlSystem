using Common.Mvvm;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>本次工具会话的监控点；地址固定，避免读取和输出切换期间改变目标。</summary>
public sealed class IoPointViewModel : ObservableObject
{
    internal IoPointViewModel(uint byteIndex, uint bitOffset, bool output)
    {
        ByteIndex = byteIndex;
        BitOffset = bitOffset;
        IsOutput = output;
    }

    #region 属性
    private bool? _state;
    private int _sequenceNumber;
    /// <summary>当前方向列表内从 1 开始的显示序号，不参与硬件寻址。</summary>
    public int SequenceNumber { get => _sequenceNumber; internal set => SetProperty(ref _sequenceNumber, value); }
    public uint ByteIndex { get; }
    public uint BitOffset { get; }
    public bool IsOutput { get; }
    public string AddressText => $"字节 {ByteIndex} · 位 {BitOffset}";
    public bool? State => _state;
    public string StateText => State.HasValue ? State.Value ? "ON" : "OFF" : "未知";
    #endregion

    #region 命令
    #endregion

    #region 方法
    /// <summary>只接受真实读取状态；断开或失败时使用未知，不能默认显示 OFF。</summary>
    internal void SetState(bool? state)
    {
        if (!SetProperty(ref _state, state, nameof(State))) return;
        OnPropertyChanged(nameof(StateText));
    }
    #endregion
}

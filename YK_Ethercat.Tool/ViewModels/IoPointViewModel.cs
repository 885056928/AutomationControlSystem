using Common.Mvvm;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>一个 Runtime 字节中的位状态；未知值与 OFF 分开显示。</summary>
public sealed class IoPointViewModel : ObservableObject
{
    internal IoPointViewModel(uint bitOffset)
    {
        BitOffset = bitOffset;
    }

    #region 属性
    private bool? _state;
    public uint BitOffset { get; }
    public string Name => "位 " + BitOffset;
    public bool? State => _state;
    public string StateText => State.HasValue ? State.Value ? "ON" : "OFF" : "未知";
    #endregion

    #region 命令
    #endregion

    #region 方法
    /// <summary>仅由实际回读更新状态，输出写入成功不直接模拟灯状态。</summary>
    internal void Update(bool? state)
    {
        if (!SetProperty(ref _state, state, nameof(State))) return;
        OnPropertyChanged(nameof(StateText));
    }
    #endregion
}

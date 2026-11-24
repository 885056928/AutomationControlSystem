using System.Globalization;
using BasicConfig.Models;

namespace Tool.ViewModels;

/// <summary>编辑草稿保留超时输入原文，取消编辑时可直接丢弃草稿。</summary>
public sealed class SolenoidValveDraft
{
    public SolenoidValveDraft(SolenoidValveConfiguration source)
    {
        Id = source.Id ?? string.Empty;
        Name = source.Name ?? string.Empty;
        OutputId = source.OutputId ?? string.Empty;
        ExtendedInputId = source.ExtendedInputId ?? string.Empty;
        RetractedInputId = source.RetractedInputId ?? string.Empty;
        ExtendOn = source.ExtendOn;
        TimeoutText = source.TimeoutMs.ToString(CultureInfo.InvariantCulture);
        IsEnabled = source.IsEnabled;
    }

    public string Id { get; set; }
    public string Name { get; set; }
    public string OutputId { get; set; }
    public string ExtendedInputId { get; set; }
    public string RetractedInputId { get; set; }
    public bool? ExtendOn { get; set; }
    public int ExtendOnIndex
    {
        get => ExtendOn switch { true => 1, false => 2, null => 0 };
        set => ExtendOn = value switch { 1 => true, 2 => false, _ => null };
    }
    public string TimeoutText { get; set; }
    public bool IsEnabled { get; set; }
}

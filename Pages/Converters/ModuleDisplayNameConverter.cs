using System.Globalization;
using System.Windows.Data;
using Motion.Models;

namespace Pages.Converters;

/// <summary>只转换界面显示名称，未登记的模块沿用原标识。</summary>
public sealed class ModuleDisplayNameConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value switch
        {
            ModuleNames.MainModule => "整机模块",
            ModuleNames.AlignerChipModule => "校正模块",
            ModuleNames.BraidModule => "编带模块",
            ModuleNames.ClearModule => "清料模块",
            ModuleNames.CutBraidModule => "切带模块",
            ModuleNames.DebugModule => "调试模块",
            ModuleNames.DropChipModule => "放料模块",
            ModuleNames.FTMeasureHigh => "副塔测高模块",
            ModuleNames.FTNozzleCheck => "副塔吸嘴检测模块",
            ModuleNames.FlipperModule => "副塔模块",
            ModuleNames.FlipperToMainModule => "副塔向主塔交接模块",
            ModuleNames.IDBModule => "正面检测模块",
            ModuleNames.LoadBraid => "放卷模块",
            ModuleNames.MTMeasureHigh => "主塔测高模块",
            ModuleNames.MTNozzleCheck => "主塔吸嘴检测模块",
            ModuleNames.MainToFlipperModule => "主塔向副塔交接模块",
            ModuleNames.MainTowerModule => "主塔模块",
            ModuleNames.MonitorModule => "硬件监控模块",
            ModuleNames.PDBModule => "背面检测模块",
            ModuleNames.PickChipModule => "挑料模块",
            ModuleNames.SD5SModule => "SD5S模块",
            ModuleNames.SDBModule => "封合检测模块",
            ModuleNames.SealingFilm => "封合模块",
            ModuleNames.UnLoadBraid => "收卷模块",
            ModuleNames.WaferLoadUnLoad => "晶圆上下料模块",
            _ => value as string ?? string.Empty
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

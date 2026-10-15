using System.Data;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Tool.Views;

public partial class DatabaseView : UserControl
{
    public DatabaseView() => InitializeComponent();
    private void OnAutoGeneratingColumn(object? sender, DataGridAutoGeneratingColumnEventArgs args)
    {
        if (DataContext is not ViewModels.DatabaseViewModel vm || vm.Rows?.Table?.Columns[args.PropertyName] is not { } column) return;
        if (column.ExtendedProperties["ToolInternal"] is true) { args.Cancel = true; return; }
        args.Column = CreateDataColumn(args.PropertyName);
    }
    private static DataGridTextColumn CreateDataColumn(string columnName)
    {
        // 纯显示转换不依赖字段名路径语法，支持带方括号、空格等名称及 BLOB/NULL。
        return new DataGridTextColumn
        {
            Header = columnName,
            // 显示绑定指向整行对象，排序必须显式使用真实字段名，不能沿用绑定路径“.”。
            SortMemberPath = columnName,
            // DataView 排序表达式将字段名包在方括号中，含括号的字段不支持原生排序。
            CanUserSort = !columnName.Contains('[') && !columnName.Contains(']'),
            Binding = new Binding(".") { Converter = new RowValueConverter(columnName) },
            MinWidth = 110
        };
    }
    private sealed class RowValueConverter(string columnName) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is not DataRowView row) return string.Empty;
            var cell = row[columnName];
            return cell is DBNull ? "(NULL)" : cell is byte[] bytes ? System.Convert.ToHexString(bytes) : System.Convert.ToString(cell, culture) ?? string.Empty;
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => DependencyProperty.UnsetValue;
    }
}

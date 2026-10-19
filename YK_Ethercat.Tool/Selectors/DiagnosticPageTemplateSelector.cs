using System.Windows;
using System.Windows.Controls;
using YK_Ethercat.Tool.ViewModels;

namespace YK_Ethercat.Tool.Selectors;

/// <summary>按菜单指定的模板填充主页面容器，未选择页面时保持容器为空。</summary>
public sealed class DiagnosticPageTemplateSelector : DataTemplateSelector
{
    public override DataTemplate? SelectTemplate(object item, DependencyObject container)
    {
        if (item is not DiagnosticGroup page) return null;
        return ((FrameworkElement)container).TryFindResource(page.PageTemplateKey) as DataTemplate
            ?? throw new InvalidOperationException($"未找到页面模板：{page.PageTemplateKey}");
    }
}

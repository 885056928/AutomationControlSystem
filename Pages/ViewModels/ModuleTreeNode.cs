using Common.Mvvm;
using Motion.Abstractions;

namespace Pages.ViewModels;

/// <summary>模块导航节点，保留真实模块引用与界面展开状态。</summary>
public sealed class ModuleTreeNode : ObservableObject
{
    internal ModuleTreeNode(ModuleBase module, ModuleTreeNode? parent)
    {
        Module = module;
        Parent = parent;
        var parentPrefix = parent?.Module.Name + ".";
        DisplayName = parent is not null && module.Name.StartsWith(parentPrefix, StringComparison.Ordinal)
            ? module.Name[parentPrefix.Length..]
            : module.Name;
    }

    private bool _isExpanded;
    private bool _isSelected;
    internal ModuleTreeNode? Parent { get; }
    public ModuleBase Module { get; }
    public string DisplayName { get; }
    public IReadOnlyList<ModuleTreeNode> Children { get; internal set; } = [];
    public bool IsExpanded { get => _isExpanded; set => SetProperty(ref _isExpanded, value); }
    public bool IsSelected { get => _isSelected; internal set => SetProperty(ref _isSelected, value); }
}

using System.Collections.ObjectModel;
using Common.Mvvm;

namespace RecipeConfig.Models;

public sealed class RecipeDefinition : ObservableObject
{
    public Guid Id { get; set; } = Guid.NewGuid();

    private string _name = string.Empty;
    public string Name { get => _name; set => SetProperty(ref _name, value); }

    public string Code { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Version { get; set; } = "1.0.0";

    public bool IsEnabled { get; set; } = true;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ObservableCollection<RecipeParameter> Parameters { get; set; } = [];
}
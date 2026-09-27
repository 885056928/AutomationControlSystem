using System.Collections.ObjectModel;

namespace RecipeConfig.Models;

public sealed class RecipeDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Version { get; set; } = "1.0.0";

    public bool IsEnabled { get; set; } = true;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ObservableCollection<RecipeParameter> Parameters { get; set; } = [];
}
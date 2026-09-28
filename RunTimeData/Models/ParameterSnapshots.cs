using System.Collections.Immutable;

namespace RunTimeData.Models;

// Immutable committed values, never the editable objects owned by a parameter window.
public sealed record DeviceParameterSnapshot(
    Guid Id, string Key, string DisplayName, string Category, string ValueType,
    string Value, string DefaultValue, string Unit, decimal? Minimum, decimal? Maximum,
    string Description, bool IsEnabled);

public sealed record DeviceConfigurationSnapshot(
    int SchemaVersion, DateTimeOffset ModifiedAt, ImmutableArray<DeviceParameterSnapshot> Parameters);

public sealed record RecipeParameterSnapshot(
    Guid Id, string Key, string DisplayName, string Value, string Unit, string Description);

public sealed record RecipeSnapshot(
    Guid Id, string Name, string Code, string Description, string Version, bool IsEnabled,
    DateTimeOffset UpdatedAt, ImmutableArray<RecipeParameterSnapshot> Parameters);

public sealed record RecipeConfigurationSnapshot(
    int SchemaVersion, Guid? ActiveRecipeId, DateTimeOffset ModifiedAt, ImmutableArray<RecipeSnapshot> Recipes);

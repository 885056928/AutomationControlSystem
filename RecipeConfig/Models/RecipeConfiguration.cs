namespace RecipeConfig.Models;

public sealed class RecipeConfiguration
{
    public int SchemaVersion { get; set; } = 1;

    public Guid? ActiveRecipeId { get; set; }

    public DateTimeOffset ModifiedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<RecipeDefinition> Recipes { get; set; } = [];
}
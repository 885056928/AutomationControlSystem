using System.IO;

namespace Common.Configuration;

public static class AppPaths
{
    public static string BaseDirectory => AppContext.BaseDirectory;

    public static string AppConfigFile => Path.Combine(BaseDirectory, "Config", "App", "SystemConfig.json");

    public static string BasicConfigFile => Path.Combine(BaseDirectory, "Config", "Machine", "SystemConfig.json");

    public static string RecipeConfigFile => Path.Combine(BaseDirectory, "Config", "Recipe", "RecipeConfig1.json");

    public static string PreviousBasicConfigFile => Path.Combine(BaseDirectory, "Config", "App", "Machine", "SystemConfig.json");
    public static string PreviousRecipeConfigFile => Path.Combine(BaseDirectory, "Config", "App", "Recipe", "RecipeConfig1.json");

    public static string LegacyAppConfigFile => Path.Combine(BaseDirectory, "Config", "App", "SystemConfig");
    public static string LegacyBasicConfigFile => Path.Combine(BaseDirectory, "Config", "BasicConfig", "DeviceParameters.json");
    public static string LegacyRecipeConfigFile => Path.Combine(BaseDirectory, "Config", "RecipeConfig", "Recipes.json");

    public static string DefaultLogDirectory => Path.Combine(BaseDirectory, "Logs");
}

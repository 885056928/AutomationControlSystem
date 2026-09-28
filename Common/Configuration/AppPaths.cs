using System.IO;

namespace Common.Configuration;

public static class AppPaths
{
    public static string BaseDirectory => AppContext.BaseDirectory;

    public static string AppConfigFile => Path.Combine(BaseDirectory, "Config", "App", "SystemConfig");

    public static string BasicConfigFile => Path.Combine(BaseDirectory, "Config", "BasicConfig", "DeviceParameters.json");

    public static string RecipeConfigFile => Path.Combine(BaseDirectory, "Config", "RecipeConfig", "Recipes.json");

    public static string DefaultLogDirectory => Path.Combine(BaseDirectory, "Logs");
}

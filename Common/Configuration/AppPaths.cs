using System.IO;

namespace Common.Configuration;

public static class AppPaths
{
    public static string BaseDirectory => AppContext.BaseDirectory;

    public static string AppConfigFile => Path.Combine(BaseDirectory, "Config", "App", "SystemConfig.json");

    public static string BasicConfigFile => Path.Combine(BaseDirectory, "Config", "Machine", "SystemConfig.json");

    /// <summary>程序目录下的输入 IO 配置文件。</summary>
    public static string InputConfigFile => Path.Combine(BaseDirectory, "Config", "Machine", "InputConfig.json");

    /// <summary>程序目录下的输出 IO 配置文件。</summary>
    public static string OutputConfigFile => Path.Combine(BaseDirectory, "Config", "Machine", "OutputConfig.json");

    /// <summary>程序目录下的电磁阀配置文件。</summary>
    public static string SolenoidValveConfigFile => Path.Combine(BaseDirectory, "Config", "Machine", "SolenoidValveConfig.json");

    public static string TeachPointConfigFile => Path.Combine(BaseDirectory, "Config", "Machine", "TeachPointConfig.json");

    /// <summary>程序目录下的轴参数配置文件。</summary>
    public static string AxisConfigFile => Path.Combine(BaseDirectory, "Config", "Machine", "AxisConfig.json");

    public static string RecipeConfigFile => Path.Combine(BaseDirectory, "Config", "Recipe", "RecipeConfig1.json");

    public static string PreviousBasicConfigFile => Path.Combine(BaseDirectory, "Config", "App", "Machine", "SystemConfig.json");
    public static string PreviousRecipeConfigFile => Path.Combine(BaseDirectory, "Config", "App", "Recipe", "RecipeConfig1.json");

    public static string LegacyAppConfigFile => Path.Combine(BaseDirectory, "Config", "App", "SystemConfig");
    public static string LegacyBasicConfigFile => Path.Combine(BaseDirectory, "Config", "BasicConfig", "DeviceParameters.json");
    public static string LegacyRecipeConfigFile => Path.Combine(BaseDirectory, "Config", "RecipeConfig", "Recipes.json");

    public static string DefaultLogDirectory => Path.Combine(BaseDirectory, "Logs");
}

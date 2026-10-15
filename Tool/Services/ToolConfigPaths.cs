using System.IO;

namespace Tool.Services;

/// <summary>Tool 的设备配置目录定位，开发环境与 Main 共用同一运行配置目录。</summary>
internal static class ToolConfigPaths
{
    public static string MachineDirectory
    {
        get
        {
            var program = new DirectoryInfo(AppContext.BaseDirectory);
            if (program.Parent?.Parent?.Parent?.Name == "Tool" && program.Parent.Parent.Parent.Parent is { } solution)
                return Path.Combine(solution.FullName, "Main", "bin", program.Parent.Name, program.Name, "Config", "Machine");
            return Path.Combine(AppContext.BaseDirectory, "Config", "Machine");
        }
    }
}

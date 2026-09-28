using Common.Models;

namespace Common.Security;

public sealed record FeaturePermission(string Key, string ResourceKey, string GroupKey);

public static class PermissionCatalog
{
    private static readonly HashSet<string> OperationalFeatures = new(StringComparer.Ordinal)
    {
        "DeviceParameters",
        "RecipeParameters",
        "Start",
        "Reset"
    };

    public static IReadOnlyList<FeaturePermission> Features { get; } = Array.AsReadOnly(new[]
    {
        new FeaturePermission("ProductInfo", "Sub_Home_ProductInfo", "Menu_Home"),
        new FeaturePermission("HeightMeasurement", "Sub_Home_HeightMeasurement", "Menu_Home"),
        new FeaturePermission("MapOverview", "Sub_Home_MapOverview", "Menu_Home"),
        new FeaturePermission("Consumables", "Sub_Home_Consumables", "Menu_Home"),
        new FeaturePermission("VisionInfo", "Sub_Home_VisionInfo", "Menu_Home"),
        new FeaturePermission("AxisControl", "Sub_Motion_AxisControl", "Menu_MotionControl"),
        new FeaturePermission("IOControl", "Sub_Motion_IOControl", "Menu_MotionControl"),
        new FeaturePermission("SolenoidValve", "Sub_Motion_SolenoidValve", "Menu_MotionControl"),
        new FeaturePermission("TeachControl", "Sub_Motion_TeachControl", "Menu_MotionControl"),
        new FeaturePermission("AIAO", "Sub_Motion_AIAO", "Menu_MotionControl"),
        new FeaturePermission("ConditionConfig", "Sub_Motion_ConditionConfig", "Menu_MotionControl"),
        new FeaturePermission("LogManagement", "Sub_System_LogManagement", "Menu_SystemSettings"),
        new FeaturePermission("LogSettings", "Log_Settings", "Menu_SystemSettings"),
        new FeaturePermission("DeviceParametersView", "Permission_ViewDeviceParameters", "Right_ParameterWindows"),
        new FeaturePermission("DeviceParameters", "Permission_EditDeviceParameters", "Right_ParameterWindows"),
        new FeaturePermission("RecipeParametersView", "Permission_ViewRecipeParameters", "Right_ParameterWindows"),
        new FeaturePermission("RecipeParameters", "Permission_EditRecipeParameters", "Right_ParameterWindows"),
        new FeaturePermission("Start", "Right_Start", "Right_SpecialFunctions"),
        new FeaturePermission("Reset", "Right_Reset", "Right_SpecialFunctions")
    });

    public static bool IsKnown(string key) => Features.Any(feature => feature.Key == key);

    // Account administration and permission delegation are fixed hierarchy rules, never grants.
    public static bool CanManage(UserRole actor, UserRole target) => Enum.IsDefined(target) &&
        (actor == UserRole.Developer ||
         actor == UserRole.Administrator && target is UserRole.Engineer or UserRole.Operator);

    public static bool CanConfigure(UserRole actor, UserRole target) =>
        target != UserRole.Developer && CanManage(actor, target);

    public static bool DefaultAllowed(UserRole role, string key)
    {
        if (!Enum.IsDefined(role) || !IsKnown(key))
        {
            return false;
        }

        if (role == UserRole.Developer)
        {
            return true;
        }

        if (key == "LogSettings")
        {
            return role == UserRole.Administrator;
        }

        if (OperationalFeatures.Contains(key))
        {
            return role is UserRole.Administrator or UserRole.Engineer;
        }

        return true;
    }
}
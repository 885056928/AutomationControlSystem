using Common.Models;

namespace Common.Security;

public sealed record FeaturePermission(string Key, string ResourceKey, string GroupKey);

public static class PermissionCatalog
{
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
        new FeaturePermission("DeviceParameters", "Right_DeviceParameters", "Right_ParameterWindows"),
        new FeaturePermission("RecipeParameters", "Right_RecipeParameters", "Right_ParameterWindows"),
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

    public static bool DefaultAllowed(UserRole role, string key) =>
        Enum.IsDefined(role) && IsKnown(key) && (key != "LogSettings" || role is UserRole.Developer or UserRole.Administrator);
}

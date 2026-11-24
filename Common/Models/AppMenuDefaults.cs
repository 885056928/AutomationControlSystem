namespace Common.Models;

/// <summary>两套程序共用菜单契约；仅首次无配置时使用各自默认菜单。</summary>
public static class AppMenuDefaults
{
    public static AppMenuConfig CreateTool() => new()
    {
        Menus =
        [
            new AppMenuItem { Title = "数据库", Name = "Database", Remark = "SQLite 数据查看与维护" },
            new AppMenuItem { Title = "菜单配置", Name = "MainMenuConfig", Remark = "Main / Tool 菜单维护" },
            new AppMenuItem { Title = "IO配置", Name = "IoConfig", Remark = "输入与输出 IO 配置维护" },
            new AppMenuItem { Title = "电磁阀配置", Name = "SolenoidValveConfig", Remark = "维护电磁阀输出和伸出、缩回到位点位" },
            new AppMenuItem { Title = "示教配置", Name = "TeachPointConfig", Remark = "维护轴的绝对位置和示教速度" },
            new AppMenuItem { Title = "轴配置", Name = "AxisConfig", Remark = "轴参数配置维护" },
            new AppMenuItem { Title = "速度配置", Name = "SpeedConfig", Remark = "按轴名称维护运动速度参数" }
        ]
    };

    public static AppMenuConfig CreateMain() => new()
    {
        Menus =
        [
            new AppMenuItem
            {
                Title = "Menu_Home", Name = "Home",
                Remark = "Menu_HomeDescription", IconData = "M2,8 L8,2 L14,8 V14 H10 V10 H6 V14 H2 Z",
                Children =
                [
                    new AppMenuItem { Title = "Sub_Home_ProductInfo", Name = "ProductInfo", Remark = "Sub_Home_ProductInfoDescription" },
                    new AppMenuItem { Title = "Sub_Home_HeightMeasurement", Name = "HeightMeasurement", Remark = "Sub_Home_HeightMeasurementDescription" },
                    new AppMenuItem { Title = "Sub_Home_MapOverview", Name = "MapOverview", Remark = "Sub_Home_MapOverviewDescription" },
                    new AppMenuItem { Title = "Sub_Home_Consumables", Name = "Consumables", Remark = "Sub_Home_ConsumablesDescription" },
                    new AppMenuItem { Title = "Sub_Home_VisionInfo", Name = "VisionInfo", Remark = "Sub_Home_VisionInfoDescription" },
                ]
            },
            new AppMenuItem
            {
                Title = "Menu_MotionControl", Name = "MotionControl",
                Remark = "Menu_MotionControlDescription", IconData = "M2,2 H14 V14 H2 Z M7,4 H9 V12 H7 Z M4,7 H12 V9 H4 Z",
                Children =
                [
                    new AppMenuItem { Title = "Sub_Motion_AxisControl", Name = "AxisControl", Remark = "Sub_Motion_AxisControlDescription" },
                    new AppMenuItem { Title = "Sub_Motion_ModuleTest", Name = "ModuleTest", Remark = "Sub_Motion_ModuleTestDescription" },
                    new AppMenuItem { Title = "Sub_Motion_IOControl", Name = "IOControl", Remark = "Sub_Motion_IOControlDescription" },
                    new AppMenuItem { Title = "Sub_Motion_SolenoidValve", Name = "SolenoidValve", Remark = "Sub_Motion_SolenoidValveDescription" },
                    new AppMenuItem { Title = "Sub_Motion_TeachControl", Name = "TeachControl", Remark = "Sub_Motion_TeachControlDescription" },
                    new AppMenuItem { Title = "Sub_Motion_AIAO", Name = "AIAO", Remark = "Sub_Motion_AIAODescription" },
                    new AppMenuItem { Title = "Sub_Motion_ConditionConfig", Name = "ConditionConfig", Remark = "Sub_Motion_ConditionConfigDescription" },
                ]
            },
            new AppMenuItem
            {
                Title = "Menu_SystemSettings", Name = "SystemSettings",
                Remark = "Menu_SystemSettingsDescription", IconData = "M2,3 H14 V5 H2 Z M2,7 H14 V9 H2 Z M2,11 H14 V13 H2 Z",
                Children =
                [
                    new AppMenuItem { Title = "Sub_System_UserManagement", Name = "UserManagement", Remark = "Sub_System_UserManagementDescription" },
                    new AppMenuItem { Title = "Sub_System_PathManagement", Name = "PathManagement", Remark = "Sub_System_PathManagementDescription" },
                    new AppMenuItem { Title = "Sub_System_LogManagement", Name = "LogManagement", Remark = "Sub_System_LogManagementDescription" },
                    new AppMenuItem { Title = "Sub_System_PermissionManagement", Name = "PermissionManagement", Remark = "Sub_System_PermissionManagementDescription" },
                ]
            },
        ]
    };
}

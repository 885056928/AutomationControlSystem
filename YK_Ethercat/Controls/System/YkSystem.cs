using YK_Ethercat.Controls.Core;
using YKCat2;

namespace YK_Ethercat;

/// <summary>Runtime 系统参数、总线配置和急停；设置仅写入 Runtime，不自动保存工程文件。</summary>
public sealed class YkSystem
{
    private readonly YkClient _client;
    internal YkSystem(YkClient client) => _client = client;

    /// <summary>获取库文件(YKCAT2.dll)版本；未选控制器时查询本机库，不要求打开 Runtime 通道。失败抛出 YkException。</summary>
    /// <returns>例如 V1.5.3.3 的四段版本字符串。</returns>
    public string GetSysVersion()
    {
        return _client.ExecuteLibrary(handle =>
        {
            YkException.Check("获取库文件(YKCAT2.dll)版本", ProCon.YKM_GetSysVersion(handle, out var version));
            return FormatVersion(version);
        });
    }

    /// <summary>获取Runtime版本。失败抛出 YkException。</summary>
    /// <returns>例如 V1.5.3.3 的四段版本字符串。</returns>
    public string GetRuntimeVersion()
    {
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetRuntimeVersion", ProCon.YKM_GetRuntimeVersion(handle, out var version));
            return FormatVersion(version);
        });
    }

    /// <summary>按 SDK 的十进制编码生成四段版本号，保留每一段中的零。</summary>
    internal static string FormatVersion(uint value)
    {
        // 版本 1533 表示 V1.5.3.3；由底层统一转换，所有调用方使用相同版本字符串。
        return string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            "V{0}.{1}.{2}.{3}",
            value / 1000,
            value / 100 % 10,
            value / 10 % 10,
            value % 10);
    }

    /// <summary>获取 SDK 返回的线程 ID；封装要求先打开 Runtime 通道。失败抛出 YkException。</summary>
    public uint GetThreadID()
    {
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetThreadID", ProCon.YKM_GetThreadID(handle, out var id));
            return id;
        });
    }

    /// <summary>冷复位，重启实时系统与 Runtime；成功后须等待服务恢复并重新建立连接。</summary>
    /// <param name="delay">服务停止至重新启动的延时，单位毫秒，必须为有限非负数。</param>
    public void SysColdReset(double delay)
    {
        YkValidation.Finite(delay, nameof(delay));
        if (delay < 0) throw new ArgumentOutOfRangeException(nameof(delay));
        _client.ColdReset(delay);
    }

    /// <summary>热复位指定主站，停止轴并关闭输出；复位主站 A 时默认同时复位其他节点。</summary>
    /// <param name="master">SDK 定义的主站节点。</param>
    public void SysWarmReset(YKE_NODE master)
    {
        YkValidation.EnumValue(master, nameof(master));
        _client.WarmReset(master);
    }

    /// <summary>获取系统配置信息。失败抛出 YkException。</summary>
    public YKS_SysProfile GetSysProfile()
    {
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetSysProfile", ProCon.YKM_GetSysProfile(handle, out var config));
            return config;
        });
    }

    /// <summary>获取应用程序看门狗状态。失败抛出 YkException。</summary>
    public YKS_WDTStatus ReadAppWDT()
    {
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadAppWDT", ProCon.YKM_ReadAppWDT(handle, out var status));
            return status;
        });
    }

    /// <summary>设置应用程序看门狗超时时间 可用于上位机异常关闭时自动停止轴运动及输出。失败抛出 YkException。</summary>
    public void SetAppWDT(YKE_BOOL enable, double tim)
    {
        YkValidation.EnumValue(enable, nameof(enable));
        YkValidation.Finite(tim, nameof(tim));
        _client.Execute(handle =>
        {
            YkException.Check("YKM_SetAppWDT", ProCon.YKM_SetAppWDT(handle, enable, tim));
            return true;
        });
    }

    /// <summary>重置应用程序看门狗。失败抛出 YkException。</summary>
    public void ClearAppWDT()
    {
        _client.Execute(handle =>
        {
            YkException.Check("YKM_ClearAppWDT", ProCon.YKM_ClearAppWDT(handle));
            return true;
        });
    }

    /// <summary>获得总线信息。失败抛出 YkException。</summary>
    public YKS_BusStatus ReadBusStatus(YKE_NODE master)
    {
        YkValidation.EnumValue(master, nameof(master));
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadBusStatus", ProCon.YKM_ReadBusStatus(handle, master, out var info));
            return info;
        });
    }

    /// <summary>获取总线节点信息。失败抛出 YkException。</summary>
    public int GetBusConfig(YKE_NODE master, uint slaveIndex, YKE_SLAVE_ITEM item)
    {
        YkValidation.EnumValue(master, nameof(master));
        YkValidation.EnumValue(item, nameof(item));
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetBusConfig", ProCon.YKM_GetBusConfig(handle, master, slaveIndex, item, out var value));
            return value;
        });
    }

    /// <summary>配置总线节点信息。失败抛出 YkException。</summary>
    public void SetBusConfig(YKE_NODE master, uint slaveIndex, YKE_SLAVE_ITEM item, int value)
    {
        YkValidation.EnumValue(master, nameof(master));
        YkValidation.EnumValue(item, nameof(item));
        _client.Execute(handle =>
        {
            YkException.Check("YKM_SetBusConfig", ProCon.YKM_SetBusConfig(handle, master, slaveIndex, item, value));
            return true;
        });
    }

    /// <summary>获取硬急停配置。失败抛出 YkException。</summary>
    public YKS_HardEmgProfile GetHardEmgProfile(uint channel)
    {
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetHardEmgProfile", ProCon.YKM_GetHardEmgProfile(handle, channel, out var config));
            return config;
        });
    }

    /// <summary>设置硬急停配置。失败抛出 YkException。</summary>
    public void SetHardEmgProfile(uint channel, YKS_HardEmgProfile config)
    {
        _client.Execute(handle =>
        {
            YkException.Check("YKM_SetHardEmgProfile", ProCon.YKM_SetHardEmgProfile(handle, channel, config));
            return true;
        });
    }

    /// <summary>获取急停状态。失败抛出 YkException。</summary>
    public YKS_EmgStatus ReadEmgStatus(uint channel)
    {
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_ReadEmgStatus", ProCon.YKM_ReadEmgStatus(handle, channel, out var status));
            return status;
        });
    }

    /// <summary>设置软急停信号有效 支持API缓冲区。失败抛出 YkException。</summary>
    public void SetEmgStopSoft(uint channel)
    {
        _client.Execute(handle =>
        {
            YkException.Check("YKM_SetEmgStopSoft", ProCon.YKM_SetEmgStopSoft(handle, channel));
            return true;
        });
    }

    /// <summary>清除软急停信号有效 支持API缓冲区。失败抛出 YkException。</summary>
    public void ClearEmgStopSoft(uint channel)
    {
        _client.Execute(handle =>
        {
            YkException.Check("YKM_ClearEmgStopSoft", ProCon.YKM_ClearEmgStopSoft(handle, channel));
            return true;
        });
    }

    /// <summary>清除系统报警 支持API缓冲区。失败抛出 YkException。</summary>
    public void ClearSysWarn(YKE_NODE master)
    {
        YkValidation.EnumValue(master, nameof(master));
        _client.Execute(handle =>
        {
            YkException.Check("YKM_ClearSysWarn", ProCon.YKM_ClearSysWarn(handle, master));
            return true;
        });
    }

    /// <summary>获取总线事件间隔时间。失败抛出 YkException。</summary>
    public double GetBusEventTime(YKE_NODE master)
    {
        YkValidation.EnumValue(master, nameof(master));
        return _client.Execute(handle =>
        {
            YkException.Check("YKM_GetBusEventTime", ProCon.YKM_GetBusEventTime(handle, master, out var tim));
            return tim;
        });
    }

    /// <summary>设置总线事件间隔时间 支持API缓冲区。失败抛出 YkException。</summary>
    public void SetBusEventTime(YKE_NODE master, double tim)
    {
        YkValidation.EnumValue(master, nameof(master));
        YkValidation.Finite(tim, nameof(tim));
        _client.Execute(handle =>
        {
            YkException.Check("YKM_SetBusEventTime", ProCon.YKM_SetBusEventTime(handle, master, tim));
            return true;
        });
    }

}

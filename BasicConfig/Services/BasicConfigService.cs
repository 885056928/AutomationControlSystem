using Common.Services;
using Common.Configuration;
using System.Collections.Immutable;
using RunTimeData.Models;
using RunTimeData.Services;
using System.IO;
using BasicConfig.Models;
using Common.Persistence;

namespace BasicConfig.Services;

public sealed class BasicConfigService
{
    public const int CurrentSchemaVersion = 1;

    private readonly JsonFileStore<DeviceConfiguration> _store;

    private readonly RuntimeParameterStore _runtime;
    private readonly AppConfigService? _appConfig;

    public BasicConfigService(string? configPath = null, RuntimeParameterStore? runtime = null, AppConfigService? appConfig = null)
    {
        _appConfig = configPath is null ? appConfig : null;
        var legacyPath = configPath is null
            ? (File.Exists(AppPaths.PreviousBasicConfigFile) ? AppPaths.PreviousBasicConfigFile : AppPaths.LegacyBasicConfigFile)
            : null;
        configPath ??= _appConfig?.MachineConfigPath ?? AppPaths.BasicConfigFile;
        if (!string.Equals(Path.GetFullPath(configPath), AppPaths.BasicConfigFile, StringComparison.OrdinalIgnoreCase)) legacyPath = null;

        _runtime = runtime ?? RuntimeParameterStore.Shared;
        _store = new JsonFileStore<DeviceConfiguration>(configPath, legacyPath);
    }

    public string ConfigPath => _appConfig?.MachineConfigPath ?? _store.FilePath;
    private JsonFileStore<DeviceConfiguration> Store => string.Equals(ConfigPath, _store.FilePath, StringComparison.OrdinalIgnoreCase)
        ? _store : new JsonFileStore<DeviceConfiguration>(ConfigPath);

    public DeviceConfiguration Load()
    {
        var configuration = Store.Load(CreateDefault);
        Normalize(configuration);
        // 旧配置仅补齐缺失的追溯字段，已有编号与其他参数保持原值。
        if (AddTraceabilityParameters(configuration)) Store.Save(configuration);
        _runtime.Publish(CreateSnapshot(configuration));
        return configuration;
    }

    public void Save(DeviceConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        Normalize(configuration);
        AddTraceabilityParameters(configuration);
        configuration.ModifiedAt = DateTimeOffset.UtcNow;
        var snapshot = CreateSnapshot(configuration);
        Store.Save(configuration);
        _runtime.Publish(snapshot);
    }

    public DeviceConfiguration ResetToDefaults()
    {
        var configuration = CreateDefault();
        Save(configuration);
        return configuration;
    }

    public void UpsertParameter(DeviceParameter parameter)
    {
        ArgumentNullException.ThrowIfNull(parameter);

        var configuration = Load();
        var existing = configuration.Parameters.FirstOrDefault(item => item.Id == parameter.Id);
        if (existing is null)
        {
            configuration.Parameters.Add(parameter);
        }
        else
        {
            configuration.Parameters[configuration.Parameters.IndexOf(existing)] = parameter;
        }

        Save(configuration);
    }

    public bool DeleteParameter(Guid parameterId)
    {
        var configuration = Load();
        var removed = configuration.Parameters.RemoveAll(item => item.Id == parameterId) > 0;
        if (removed)
        {
            Save(configuration);
        }

        return removed;
    }

    public static DeviceConfiguration CreateDefault()
    {
        return new DeviceConfiguration
        {
            SchemaVersion = CurrentSchemaVersion,
            Parameters =
            [
                .. CreateTraceabilityParameters(),
                new DeviceParameter
                {
                    Key = "DeviceCode",
                    DisplayName = "设备代码",
                    Category = "基础信息",
                    ValueType = ParameterValueType.String,
                    Value = "DEVICE-001",
                    DefaultValue = "DEVICE-001",
                    Description = "设备唯一标识。"
                },
                new DeviceParameter
                {
                    Key = "StationName",
                    DisplayName = "工位名称",
                    Category = "基础信息",
                    ValueType = ParameterValueType.String,
                    Value = "ASSEMBLY-01",
                    DefaultValue = "ASSEMBLY-01",
                    Description = "当前设备所在工位名称。"
                },
                new DeviceParameter
                {
                    Key = "CommunicationPort",
                    DisplayName = "通讯端口",
                    Category = "通讯",
                    ValueType = ParameterValueType.String,
                    Value = "COM1",
                    DefaultValue = "COM1",
                    Description = "设备通讯串口或逻辑端口。"
                },
                new DeviceParameter
                {
                    Key = "MaxSpeed",
                    DisplayName = "最大速度",
                    Category = "运动",
                    ValueType = ParameterValueType.Decimal,
                    Value = "1200",
                    DefaultValue = "1200",
                    Unit = "mm/s",
                    Minimum = 0,
                    Maximum = 5000,
                    Description = "设备允许的最大运动速度。"
                },
                new DeviceParameter
                {
                    Key = "SafetyDoorDelay",
                    DisplayName = "安全门延时",
                    Category = "安全",
                    ValueType = ParameterValueType.Integer,
                    Value = "500",
                    DefaultValue = "500",
                    Unit = "ms",
                    Minimum = 0,
                    Maximum = 10000,
                    Description = "安全门信号确认延时。"
                },
                new DeviceParameter
                {
                    Key = "EnableSimulation",
                    DisplayName = "启用仿真",
                    Category = "调试",
                    ValueType = ParameterValueType.Boolean,
                    Value = "true",
                    DefaultValue = "true",
                    Description = "开启后可使用无硬件仿真模式。"
                }
            ]
        };
    }

    private static DeviceParameter[] CreateTraceabilityParameters() =>
    [
        new DeviceParameter
        {
            Key = "BatchNumber", DisplayName = "批次编号", Category = "基础信息",
            ValueType = ParameterValueType.String, Value = string.Empty, DefaultValue = string.Empty,
            Description = "主界面显示的批次编号。"
        },
        new DeviceParameter
        {
            Key = "WaferNumber", DisplayName = "晶圆编号", Category = "基础信息",
            ValueType = ParameterValueType.String, Value = string.Empty, DefaultValue = string.Empty,
            Description = "主界面显示的晶圆编号。"
        },
        new DeviceParameter
        {
            Key = "TapeNumber", DisplayName = "编带编号", Category = "基础信息",
            ValueType = ParameterValueType.String, Value = string.Empty, DefaultValue = string.Empty,
            Description = "主界面显示的编带编号。"
        },
    ];

    private static bool AddTraceabilityParameters(DeviceConfiguration configuration)
    {
        var added = false;
        foreach (var parameter in CreateTraceabilityParameters())
        {
            if (configuration.Parameters.Any(existing => existing.Key == parameter.Key)) continue;
            configuration.Parameters.Add(parameter);
            added = true;
        }
        return added;
    }

    private static DeviceConfigurationSnapshot CreateSnapshot(DeviceConfiguration config) =>
        new(config.SchemaVersion, config.ModifiedAt, config.Parameters.Select(p =>
            new DeviceParameterSnapshot(p.Id, p.Key, p.DisplayName, p.Category, p.ValueType.ToString(),
                p.Value, p.DefaultValue, p.Unit, p.Minimum, p.Maximum, p.Description, p.IsEnabled)).ToImmutableArray());

    private static void Normalize(DeviceConfiguration configuration)
    {
        configuration.SchemaVersion = CurrentSchemaVersion;
        configuration.Parameters ??= [];

        foreach (var parameter in configuration.Parameters)
        {
            parameter.Id = parameter.Id == Guid.Empty ? Guid.NewGuid() : parameter.Id;
            parameter.Key = parameter.Key?.Trim() ?? string.Empty;
            parameter.DisplayName = parameter.DisplayName?.Trim() ?? string.Empty;
            parameter.Category = string.IsNullOrWhiteSpace(parameter.Category) ? "General" : parameter.Category.Trim();
            parameter.Value ??= string.Empty;
            parameter.DefaultValue ??= string.Empty;
            parameter.Unit ??= string.Empty;
            parameter.Description ??= string.Empty;
        }
    }
}
namespace BasicConfig.Models;

public sealed class DeviceParameter
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Key { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Category { get; set; } = "General";

    public ParameterValueType ValueType { get; set; } = ParameterValueType.String;

    public string Value { get; set; } = string.Empty;

    public string DefaultValue { get; set; } = string.Empty;

    public string Unit { get; set; } = string.Empty;

    public decimal? Minimum { get; set; }

    public decimal? Maximum { get; set; }

    public string Description { get; set; } = string.Empty;

    public bool IsEnabled { get; set; } = true;
}
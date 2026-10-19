using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hardware.Diagnostics;

/// <summary>一个已封装 SDK 方法的测试元数据；只允许目录内的方法和完整、可校验的参数。</summary>
public sealed class YkDiagnosticCommand
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        IncludeFields = true, WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    internal MethodInfo Method { get; }
    public string Group { get; }
    public string Name => Method.Name;
    public string Title => Name;
    public string Key => Group + "." + Name;
    public bool IsReadOnly => Name.StartsWith("Read", StringComparison.Ordinal) || Name.StartsWith("Get", StringComparison.Ordinal);
    /// <summary>轴使能、去使能、清报警与停止直接执行；运动和复位等其他写操作仍需确认。</summary>
    public bool RequiresConfirmation => !IsReadOnly && Name is not ("StopAxis" or "PowerOn" or "PowerOff" or "ClearAxisWarn" or "SetEmgStopSoft");
    public string ParameterTemplate { get; }
    public string ParameterHelp { get; }
    public string Signature => Name + "(" + string.Join(", ", Method.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name)) + ")";

    internal YkDiagnosticCommand(string group, MethodInfo method)
    {
        Group = group; Method = method;
        var parameters = method.GetParameters();
        ParameterTemplate = JsonSerializer.Serialize(parameters.ToDictionary(p => p.Name!, p => DefaultValue(p.ParameterType)), JsonOptions);
        var help = new List<string>();
        foreach (var parameter in parameters) Describe(parameter.ParameterType, parameter.Name!, help);
        ParameterHelp = help.Count == 0 ? "此指令无需参数，使用 {}。" : string.Join(Environment.NewLine, help);
    }

    /// <summary>验证 JSON 的完整字段、枚举、数值及内嵌定长数组；不会连接或下发指令。</summary>
    public void ValidateParameters(string json) => ParseParameters(json);

    internal object?[] ParseParameters(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var parameters = Method.GetParameters();
            ValidateObject(document.RootElement, parameters.Select(p => p.Name!).ToArray(), "参数");
            return parameters.Select(p =>
            {
                var element = document.RootElement.GetProperty(p.Name!);
                ValidateValue(element, p.ParameterType, p.Name!, null);
                return element.Deserialize(p.ParameterType, JsonOptions);
            }).ToArray();
        }
        catch (Exception error) when (error is JsonException or NotSupportedException)
        { throw new ArgumentException("JSON 参数无效：" + error.Message, nameof(json), error); }
    }

    private static void ValidateObject(JsonElement element, string[] names, string path)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new ArgumentException(path + "必须是 JSON 对象。");
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!found.Add(property.Name)) throw new ArgumentException(path + "存在重复字段：" + property.Name);
            if (!names.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException(path + "存在未知字段：" + property.Name);
        }
        foreach (var name in names)
            if (!found.Contains(name)) throw new ArgumentException(path + "缺少字段：" + name);
    }

    private static void ValidateValue(JsonElement value, Type type, string path, int? length)
    {
        if (value.ValueKind == JsonValueKind.Null) throw new ArgumentException(path + "不能为 null。");
        if (type.IsArray)
        {
            if (value.ValueKind != JsonValueKind.Array || length.HasValue && value.GetArrayLength() != length)
                throw new ArgumentException($"{path}必须为数组" + (length.HasValue ? $"，长度为 {length}" : "") + "。");
            var index = 0;
            foreach (var item in value.EnumerateArray()) ValidateValue(item, type.GetElementType()!, $"{path}[{index++}]", null);
            return;
        }
        if (!type.IsPrimitive && !type.IsEnum && type != typeof(string) && type != typeof(decimal))
        {
            var fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
            ValidateObject(value, fields.Select(field => field.Name).ToArray(), path);
            foreach (var field in fields)
                ValidateValue(value.GetProperty(field.Name), field.FieldType, path + "." + field.Name,
                    field.FieldType.IsArray ? field.GetCustomAttribute<MarshalAsAttribute>()?.SizeConst : null);
            return;
        }
        var parsed = value.Deserialize(type, JsonOptions);
        if (type.IsEnum && !Enum.IsDefined(type, parsed!)) throw new ArgumentException(path + "枚举值未定义，请使用类型说明中的值。");
        if (parsed is double number && !double.IsFinite(number) || parsed is float single && !float.IsFinite(single))
            throw new ArgumentException(path + "必须为有限数值。");
    }

    private static object? DefaultValue(Type type)
    {
        if (type.IsEnum) return Enum.GetValues(type).GetValue(0);
        if (type == typeof(string)) return string.Empty;
        if (type.IsArray) return Array.CreateInstance(type.GetElementType()!, 1);
        var value = Activator.CreateInstance(type);
        if (type.IsPrimitive || type == typeof(decimal)) return value;
        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (field.FieldType.IsArray)
            {
                var array = Array.CreateInstance(field.FieldType.GetElementType()!, field.GetCustomAttribute<MarshalAsAttribute>()?.SizeConst ?? 1);
                for (var i = 0; i < array.Length; i++) array.SetValue(DefaultValue(field.FieldType.GetElementType()!), i);
                field.SetValue(value, array);
            }
            else field.SetValue(value, DefaultValue(field.FieldType));
        }
        return value;
    }

    private static void Describe(Type type, string path, List<string> lines)
    {
        lines.Add(path + " : " + type.Name + (type.IsEnum ? " = " + string.Join(" / ", Enum.GetNames(type)) : ""));
        if (type.IsPrimitive || type.IsEnum || type.IsArray || type == typeof(string) || type == typeof(decimal)) return;
        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            var member = path + "." + field.Name;
            if (field.FieldType.IsArray) lines.Add(member + " : " + field.FieldType.Name + "，长度 " + (field.GetCustomAttribute<MarshalAsAttribute>()?.SizeConst ?? 1));
            else Describe(field.FieldType, member, lines);
        }
    }
}

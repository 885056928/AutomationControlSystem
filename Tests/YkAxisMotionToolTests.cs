using System.Text.Json;
using Hardware.Diagnostics;
using YK_Ethercat.Tool.ViewModels;

namespace Tests;

/// <summary>通过模拟硬件会话验证轴列表和运动请求，不加载厂商 DLL 或连接真实设备。</summary>
public sealed class YkAxisMotionToolTests
{
    [Fact]
    public async Task AxisDiscovery_UsesReturnedSparseNumbersAndClearsOnFailureOrDisconnect()
    {
        var session = new AxisSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.AxisPage;
            Assert.Empty(page.AxisNumbers);
            Assert.False(page.ReadAllAxesCommand.CanExecute(null));
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await page.ReadAllAxesCommand.ExecuteAsync(null);
            Assert.Equal(new[] { "2", "7", "21" }, page.AxisNumbers);
            Assert.Equal("2", page.AxisIndex);
            Assert.Contains("3", page.AxisListMessage);
            page.AxisIndex = "7";
            page.RelativeDistance = "-2.5";
            await page.MoveRelativeCommand.ExecuteAsync(null);
            Assert.True(page.IsConfirmationPending);
            Assert.Single(session.Calls);
            page.AxisIndex = "21";
            page.RelativeDistance = "9";
            Assert.Equal("7", page.AxisIndex);
            Assert.Equal("-2.5", page.RelativeDistance);
            page.CancelCommand.Execute(null);
            Assert.Single(session.Calls);
            await page.MoveRelativeCommand.ExecuteAsync(null);
            await page.ConfirmCommand.ExecuteAsync(null);
            Assert.Equal("Axis.MoveRelative", session.Calls.Last().Key);
            using var request = JsonDocument.Parse(session.Calls.Last().Json);
            Assert.Equal(7u, request.RootElement.GetProperty("axisIndex").GetUInt32());
            Assert.Equal(-2.5, request.RootElement.GetProperty("distance").GetDouble());
            session.AxisList = "[]";
            await page.ReadAllAxesCommand.ExecuteAsync(null);
            Assert.Empty(page.AxisNumbers);
            Assert.Equal("", page.AxisIndex);
            Assert.False(page.HomeCommand.CanExecute(null));
            Assert.Contains("未配置", page.AxisListMessage);
            session.AxisList = "[2,7]";
            await page.ReadAllAxesCommand.ExecuteAsync(null);
            session.FailRead = true;
            await page.ReadAllAxesCommand.ExecuteAsync(null);
            Assert.Empty(page.AxisNumbers);
            Assert.False(page.MoveAbsoluteCommand.CanExecute(null));
            Assert.Contains("read failed", vm.StatusMessage);
            session.FailRead = false;
            await page.ReadAllAxesCommand.ExecuteAsync(null);
            await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
            Assert.Empty(page.AxisNumbers);
            Assert.False(page.ReadAllAxesCommand.CanExecute(null));
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            Assert.False(page.MoveRelativeCommand.CanExecute(null));
            Assert.False(page.HomeCommand.CanExecute(null));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1e999")]
    [InlineData("abc")]
    [InlineData("")]
    public async Task Motion_InvalidNumbersNeverEnterConfirmation(string invalid)
    {
        var session = new AxisSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.AxisPage;
            page.AxisIndex = "7";
            Assert.True(page.MoveVelocityCommand.CanExecute(null));
            page.RelativeDistance = invalid;
            page.AbsolutePosition = invalid;
            page.Velocity = invalid;
            Assert.False(page.MoveRelativeCommand.CanExecute(null));
            Assert.False(page.MoveAbsoluteCommand.CanExecute(null));
            Assert.False(page.MoveVelocityCommand.CanExecute(null));
            await page.MoveRelativeCommand.ExecuteAsync(null);
            await page.MoveAbsoluteCommand.ExecuteAsync(null);
            await page.MoveVelocityCommand.ExecuteAsync(null);
            Assert.Empty(session.Calls);
            Assert.False(vm.IsConfirmationPending);
            page.Velocity = "0";
            Assert.False(page.MoveVelocityCommand.CanExecute(null));
            page.Velocity = "-1";
            Assert.False(page.MoveVelocityCommand.CanExecute(null));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task HomeAndMoves_UseHardwareCatalogCaptureParametersAndRequireConfirmation()
    {
        var session = new AxisSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.AxisPage;
            page.AxisIndex = "7";
            await page.HomeCommand.ExecuteAsync(null);
            Assert.True(page.IsConfirmationPending);
            Assert.Equal("Axis.GetHomeConfig", Assert.Single(session.Calls).Key);
            using (var pending = JsonDocument.Parse(vm.PendingSummary.Split(Environment.NewLine, 2)[1]))
            {
                Assert.Equal(7u, pending.RootElement.GetProperty("axisIndex").GetUInt32());
                Assert.Equal(JsonSerializer.Deserialize<JsonElement>(session.HomeConfig).GetRawText(), pending.RootElement.GetProperty("config").GetRawText());
            }
            await page.ConfirmCommand.ExecuteAsync(null);
            Assert.Equal("Axis.StartHome", session.Calls.Last().Key);
            page.AbsolutePosition = "123.25";
            await page.MoveAbsoluteCommand.ExecuteAsync(null);
            Assert.True(page.IsConfirmationPending);
            await page.ConfirmCommand.ExecuteAsync(null);
            Assert.Equal("Axis.MoveAbsolute", session.Calls.Last().Key);
            using (var absolute = JsonDocument.Parse(session.Calls.Last().Json))
            {
                Assert.Equal(123.25, absolute.RootElement.GetProperty("position").GetDouble());
            }
            page.Velocity = "80.5";
            page.VelocityDirection = "负向";
            await page.MoveVelocityCommand.ExecuteAsync(null);
            Assert.True(page.IsConfirmationPending);
            page.VelocityDirection = "正向";
            Assert.Equal("负向", page.VelocityDirection);
            await page.ConfirmCommand.ExecuteAsync(null);
            Assert.Equal("Axis.MoveVelocity", session.Calls.Last().Key);
            using var velocity = JsonDocument.Parse(session.Calls.Last().Json);
            Assert.Equal(80.5, velocity.RootElement.GetProperty("velocity").GetDouble());
            Assert.Equal("YKE_DIRECTION_NEGATIVE", velocity.RootElement.GetProperty("direction").GetString());
            await page.StopCommand.ExecuteAsync(null);
            Assert.Equal(7u, session.StoppedAxis);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Home_ReadFailureNeverRequestsMotion()
    {
        var session = new AxisSession { FailRead = true };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            vm.AxisPage.AxisIndex = "7";
            await vm.AxisPage.HomeCommand.ExecuteAsync(null);
            Assert.False(vm.IsConfirmationPending);
            Assert.Equal("Axis.GetHomeConfig", Assert.Single(session.Calls).Key);
            Assert.Contains("read failed", vm.StatusMessage);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData("[2,2]")]
    [InlineData("[4294967295]")]
    [InlineData("null")]
    public async Task AxisDiscovery_RejectsInvalidControllerResults(string result)
    {
        var session = new AxisSession { AxisList = result };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await vm.AxisPage.ReadAllAxesCommand.ExecuteAsync(null);
            Assert.Empty(vm.AxisPage.AxisNumbers);
            Assert.False(vm.AxisPage.MoveAbsoluteCommand.CanExecute(null));
            Assert.Contains("操作失败", vm.StatusMessage);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    internal sealed class AxisSession : YkDiagnosticSession
    {
        public override bool IsConnected => Connected;
        public override bool IsControllerConnected => Connected;
        public bool Connected;
        public bool FailRead;
        public string AxisList = "[2,7,21]";
        public uint? StoppedAxis;
        public List<(string Key, string Json)> Calls { get; } = new();
        public string HomeConfig
        {
            get
            {
                using var template = JsonDocument.Parse(Commands.Single(command => command.Key == "Axis.StartHome").ParameterTemplate);
                return JsonSerializer.Serialize(template.RootElement.GetProperty("config"));
            }
        }
        public override void ConnectLocal() => Connected = true;
        public override void Disconnect() => Connected = false;
        public override void Dispose() => Connected = false;
        public override void StopAxis(uint axisIndex) => StoppedAxis = axisIndex;
        public override string Execute(string key, string json)
        {
            Calls.Add((key, json));
            if (FailRead) throw new InvalidOperationException("read failed");
            return key switch
            {
                "Axis.GetAxisList" => AxisList,
                "Axis.GetHomeConfig" => HomeConfig,
                _ => "accepted"
            };
        }
    }
}

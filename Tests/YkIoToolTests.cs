using System.Text.Json;
using Hardware.Diagnostics;
using YK_Ethercat.Tool.ViewModels;

namespace Tests;

/// <summary>IO 页通过模拟会话验证只读输入、输出确认、回读及轮询生命周期。</summary>
public sealed class YkIoToolTests
{
    [Fact]
    public async Task Read_UsesSeparateRuntimeBytesAndClearsOldStatesOnAddressChangeOrFailure()
    {
        var session = new IoSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.IoPage;
            Assert.False(page.RefreshCommand.CanExecute(null));
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            page.InputByteIndex = "4";
            page.OutputByteIndex = "9";
            await page.RefreshCommand.ExecuteAsync(null);
            Assert.Equal(new bool?[] { true, false, true, false, false, false, false, true }, page.Inputs.Select(point => point.State));
            Assert.True(page.Outputs[1].State);
            Assert.Equal(4u, ReadIndex(session.Calls[0].Json));
            Assert.Equal(9u, ReadIndex(session.Calls[1].Json));
            page.OutputByteIndex = "10";
            Assert.All(page.Outputs, point => Assert.Null(point.State));
            Assert.True(page.Inputs[0].State);
            session.FailRead = true;
            await page.RefreshCommand.ExecuteAsync(null);
            Assert.All(page.Inputs.Concat(page.Outputs), point => Assert.Null(point.State));
            Assert.Contains("read failed", vm.StatusMessage);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Write_ConfirmsCapturedBitAndReadsActualOutput(bool value)
    {
        var session = new IoSession { Output = value ? (byte)128 : (byte)132 };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.IoPage;
            page.OutputByteIndex = "9";
            var command = value ? page.SetOutputOnCommand : page.SetOutputOffCommand;
            Assert.False(command.CanExecute(page.Inputs[2]));
            await command.ExecuteAsync(page.Outputs[2]);
            Assert.True(page.IsConfirmationPending);
            Assert.Empty(session.Calls);
            page.OutputByteIndex = "3";
            Assert.Equal("9", page.OutputByteIndex);
            vm.CancelCommand.Execute(null);
            Assert.Empty(session.Calls);
            await command.ExecuteAsync(page.Outputs[2]);
            await vm.ConfirmCommand.ExecuteAsync(null);
            Assert.Equal(new[] { "Io.WriteOutputBit", "Io.ReadOutputByte" }, session.Calls.Select(call => call.Key));
            using var json = JsonDocument.Parse(session.Calls[0].Json);
            Assert.Equal(9u, json.RootElement.GetProperty("byteIndex").GetUInt32());
            Assert.Equal(2u, json.RootElement.GetProperty("bitOffset").GetUInt32());
            Assert.Equal(value, json.RootElement.GetProperty("value").GetBoolean());
            Assert.Equal(value, page.Outputs[2].State);
            Assert.True(page.Outputs[7].State);
            Assert.Contains("实际回读", vm.StatusMessage);
            await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
            Assert.All(page.Outputs, point => Assert.Null(point.State));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Write_ReadbackMismatchIsReportedAsFailureAndClearsSnapshot()
    {
        var session = new IoSession { IgnoreWrite = true };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await vm.IoPage.RefreshCommand.ExecuteAsync(null);
            await vm.IoPage.SetOutputOnCommand.ExecuteAsync(vm.IoPage.Outputs[0]);
            await vm.ConfirmCommand.ExecuteAsync(null);
            Assert.Contains("回读与目标值不一致", vm.StatusMessage);
            Assert.All(vm.IoPage.Outputs, point => Assert.Null(point.State));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("4294967296")]
    [InlineData("")]
    [InlineData("abc")]
    public async Task InvalidAddress_DisablesReadAndWrite(string invalid)
    {
        var vm = new MainWindowViewModel(new IoSession());
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            vm.IoPage.OutputByteIndex = invalid;
            Assert.False(vm.IoPage.RefreshCommand.CanExecute(null));
            Assert.False(vm.IoPage.SetOutputOnCommand.CanExecute(vm.IoPage.Outputs[0]));
            Assert.NotEmpty(vm.IoPage.AddressValidationMessage);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task AutomaticRead_OnlyRunsWhenVisibleIdleAndNotEditingOrConfirming()
    {
        var session = new IoSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.IoPage;
            await (Task)InvokePage(page, "ReadAutomaticallyAsync")!;
            Assert.Empty(session.Calls);
            InvokePage(page, "SetPageActive", true);
            InvokePage(page, "SetAddressEditing", true);
            await (Task)InvokePage(page, "ReadAutomaticallyAsync")!;
            Assert.Empty(session.Calls);
            InvokePage(page, "SetAddressEditing", false);
            await (Task)InvokePage(page, "ReadAutomaticallyAsync")!;
            Assert.Equal(2, session.Calls.Count);
            Assert.Equal("控制器已连接。", vm.StatusMessage);
            await page.SetOutputOnCommand.ExecuteAsync(page.Outputs[0]);
            await (Task)InvokePage(page, "ReadAutomaticallyAsync")!;
            Assert.Equal(2, session.Calls.Count);
            vm.CancelCommand.Execute(null);
            InvokePage(page, "SetPageActive", false);
            await (Task)InvokePage(page, "ReadAutomaticallyAsync")!;
            Assert.Equal(2, session.Calls.Count);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    // 保持页面生命周期入口为内部实现，不为测试扩大工具的公共 API。
    private static object? InvokePage(IoViewModel page, string method, params object[] arguments)
    {
        return typeof(IoViewModel).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(page, arguments);
    }

    private static uint ReadIndex(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("byteIndex").GetUInt32();
    }

    internal sealed class IoSession : YkDiagnosticSession
    {
        private bool _connected;
        public override bool IsConnected => _connected;
        public override bool IsControllerConnected => _connected;
        public List<(string Key, string Json)> Calls { get; } = [];
        public byte Output { get; set; } = 2;
        public bool FailRead { get; set; }
        public bool IgnoreWrite { get; init; }
        public override void ConnectLocal() => _connected = true;
        public override void Disconnect() => _connected = false;
        public override void Dispose() => _connected = false;

        public override string Execute(string key, string json)
        {
            Calls.Add((key, json));
            if (key.StartsWith("Io.Read") && FailRead) throw new InvalidOperationException("read failed");
            switch (key)
            {
                case "Io.ReadInputByte": return "133";
                case "Io.ReadOutputByte": return Output.ToString(System.Globalization.CultureInfo.InvariantCulture);
                case "Io.WriteOutputBit":
                    using (var document = JsonDocument.Parse(json))
                    {
                        var root = document.RootElement;
                        var mask = 1 << (int)root.GetProperty("bitOffset").GetUInt32();
                        if (!IgnoreWrite)
                            Output = (byte)(root.GetProperty("value").GetBoolean() ? Output | mask : Output & ~mask);
                    }
                    return "null";
                default: throw new InvalidOperationException("Unexpected command " + key);
            }
        }
    }
}

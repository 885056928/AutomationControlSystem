using System.Text.Json;
using Hardware.Diagnostics;
using YK_Ethercat.Tool.ViewModels;

namespace Tests;

/// <summary>IO 页验证字节/位地址、独立读取、输出直接切换、回读及轮询生命周期。</summary>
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
            Assert.False(page.ReadInputCommand.CanExecute(null));
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            page.InputByteIndex = "4";
            page.OutputByteIndex = "9";
            page.InputBitOffset = "7";
            page.OutputBitOffset = "1";
            await page.ReadInputCommand.ExecuteAsync(null);
            await page.ReadOutputCommand.ExecuteAsync(null);
            Assert.True(page.InputState);
            Assert.True(page.OutputState);
            Assert.Equal(4u, ReadIndex(session.Calls[0].Json));
            Assert.Equal(9u, ReadIndex(session.Calls[1].Json));
            using (var input = JsonDocument.Parse(session.Calls[0].Json))
                Assert.Equal(7u, input.RootElement.GetProperty("bitOffset").GetUInt32());
            page.OutputByteIndex = "10";
            Assert.Null(page.OutputState);
            Assert.True(page.InputState);
            session.FailRead = true;
            await page.ReadInputCommand.ExecuteAsync(null);
            Assert.Null(page.InputState);
            Assert.Null(page.OutputState);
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
    public async Task Write_DirectlyTogglesCapturedBitAndReadsActualOutput(bool value)
    {
        var session = new IoSession { Output = value ? (byte)128 : (byte)132 };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.IoPage;
            page.OutputByteIndex = "9";
            page.OutputBitOffset = "2";
            var command = page.ToggleOutputCommand;
            await command.ExecuteAsync(null);
            Assert.False(vm.IsConfirmationPending);
            Assert.Equal(new[] { "Io.ReadOutputBit", "Io.WriteOutputBit", "Io.ReadOutputBit" }, session.Calls.Select(call => call.Key));
            using var json = JsonDocument.Parse(session.Calls[1].Json);
            Assert.Equal(9u, json.RootElement.GetProperty("byteIndex").GetUInt32());
            Assert.Equal(2u, json.RootElement.GetProperty("bitOffset").GetUInt32());
            Assert.Equal(value, json.RootElement.GetProperty("value").GetBoolean());
            Assert.Equal(value, page.OutputState);
            Assert.Equal(value ? 132 : 128, session.Output);
            Assert.Contains("实际回读", vm.StatusMessage);
            await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
            Assert.Null(page.OutputState);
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
            await vm.IoPage.ToggleOutputCommand.ExecuteAsync(null);
            Assert.Contains("回读与目标值不一致", vm.StatusMessage);
            Assert.Null(vm.IoPage.OutputState);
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
            Assert.False(vm.IoPage.ReadOutputCommand.CanExecute(null));
            Assert.False(vm.IoPage.ToggleOutputCommand.CanExecute(null));
            Assert.NotEmpty(vm.IoPage.OutputValidationMessage);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData("8")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("")]
    public async Task InvalidBit_OnlyDisablesItsOwnSide(string invalid)
    {
        var vm = new MainWindowViewModel(new IoSession());
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            vm.IoPage.OutputBitOffset = invalid;
            Assert.False(vm.IoPage.ReadOutputCommand.CanExecute(null));
            Assert.False(vm.IoPage.ToggleOutputCommand.CanExecute(null));
            Assert.True(vm.IoPage.ReadInputCommand.CanExecute(null));
            vm.IoPage.InputBitOffset = invalid;
            vm.IoPage.OutputBitOffset = "7";
            Assert.False(vm.IoPage.ReadInputCommand.CanExecute(null));
            Assert.True(vm.IoPage.ReadOutputCommand.CanExecute(null));
            Assert.True(vm.IoPage.ToggleOutputCommand.CanExecute(null));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Toggle_UsesFreshReadInsteadOfDisplayedSnapshot()
    {
        var session = new IoSession { Output = 0 };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await vm.IoPage.ReadOutputCommand.ExecuteAsync(null);
            Assert.False(vm.IoPage.OutputState);
            session.Output = 1;
            await vm.IoPage.ToggleOutputCommand.ExecuteAsync(null);
            Assert.False(vm.IsConfirmationPending);
            Assert.False(vm.IoPage.OutputState);
            Assert.Equal(0, session.Output);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Toggle_FailedPreflightReadNeverCreatesWriteRequest()
    {
        var session = new IoSession { FailRead = true };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await vm.IoPage.ToggleOutputCommand.ExecuteAsync(null);
            Assert.False(vm.IsConfirmationPending);
            Assert.Null(vm.IoPage.OutputState);
            Assert.Equal("Io.ReadOutputBit", Assert.Single(session.Calls).Key);
            Assert.Contains("read failed", vm.StatusMessage);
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
            // 系统页仍保留复位确认，IO 自动读取继续遵守主窗口的全局门控。
            await vm.SystemPage.WarmResetCommand.ExecuteAsync(null);
            Assert.True(vm.IsConfirmationPending);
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

    [Fact]
    public async Task Toggle_DuringPollingStaysAvailableAndExecutesOnceAfterReadCompletes()
    {
        var session = new IoSession { BlockReadKey = "Io.ReadInputBit" };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.IoPage;
            page.OutputByteIndex = "7";
            page.OutputBitOffset = "2";
            InvokePage(page, "SetPageActive", true);
            var polling = (Task)InvokePage(page, "ReadAutomaticallyAsync")!;
            await session.ReadEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.True(page.IsEditable);
            Assert.True(page.ToggleOutputCommand.CanExecute(null));
            var toggle = page.ToggleOutputCommand.ExecuteAsync(null);
            Assert.False(toggle.IsCompleted);
            Assert.False(page.IsEditable);
            page.OutputByteIndex = "9";
            Assert.Equal("7", page.OutputByteIndex);
            await page.ToggleOutputCommand.ExecuteAsync(null);
            Assert.Single(session.Calls);
            session.ReadRelease.Set();
            await polling;
            await toggle;
            Assert.Equal(new[] { "Io.ReadInputBit", "Io.ReadOutputBit", "Io.WriteOutputBit", "Io.ReadOutputBit" }, session.Calls.Select(call => call.Key));
            Assert.Equal(7u, ReadIndex(session.Calls[2].Json));
            Assert.True(page.OutputState);
            Assert.False(session.RequestsOverlapped);
        }
        finally
        {
            session.ReadRelease.Set();
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Polling_AddressChangeIgnoresOldSnapshot(bool output)
    {
        var session = new IoSession { BlockReadKey = output ? "Io.ReadOutputBit" : "Io.ReadInputBit" };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.IoPage;
            InvokePage(page, "SetPageActive", true);
            var polling = (Task)InvokePage(page, "ReadAutomaticallyAsync")!;
            await session.ReadEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            if (output) page.OutputBitOffset = "1";
            else page.InputBitOffset = "1";
            Assert.Equal("1", output ? page.OutputBitOffset : page.InputBitOffset);
            session.ReadRelease.Set();
            await polling;
            Assert.Null(output ? page.OutputState : page.InputState);
            session.BlockReadKey = null;
            await (Task)InvokePage(page, "ReadAutomaticallyAsync")!;
            Assert.Equal(output, output ? page.OutputState : page.InputState);
            Assert.False(session.RequestsOverlapped);
        }
        finally
        {
            session.ReadRelease.Set();
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Toggle_WaitingForPollingDoesNotWriteAfterShutdownStarts()
    {
        var session = new IoSession { BlockReadKey = "Io.ReadInputBit" };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            InvokePage(vm.IoPage, "SetPageActive", true);
            var polling = (Task)InvokePage(vm.IoPage, "ReadAutomaticallyAsync")!;
            await session.ReadEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            var toggle = vm.IoPage.ToggleOutputCommand.ExecuteAsync(null);
            var shutdown = vm.ShutdownAsync();
            Assert.False(shutdown.IsCompleted);
            session.ReadRelease.Set();
            await polling;
            await toggle;
            await shutdown;
            Assert.Single(session.Calls);
            Assert.True(session.Disposed);
        }
        finally
        {
            if (!session.Disposed) session.ReadRelease.Set();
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
        public string? BlockReadKey { get; set; }
        public TaskCompletionSource ReadEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim ReadRelease { get; } = new(false);
        public bool RequestsOverlapped { get; private set; }
        public bool Disposed { get; private set; }
        private int _activeCalls;
        public override void ConnectLocal() => _connected = true;
        public override void Disconnect() => _connected = false;
        public override void Dispose()
        {
            _connected = false;
            Disposed = true;
            ReadRelease.Dispose();
        }

        private static string ReadBit(byte value, string json)
        {
            using var document = JsonDocument.Parse(json);
            var bit = document.RootElement.GetProperty("bitOffset").GetUInt32();
            return JsonSerializer.Serialize((value & 1 << (int)bit) != 0);
        }

        public override string Execute(string key, string json)
        {
            if (Interlocked.Increment(ref _activeCalls) > 1) RequestsOverlapped = true;
            try
            {
                return ExecuteCore(key, json);
            }
            finally
            {
                Interlocked.Decrement(ref _activeCalls);
            }
        }

        private string ExecuteCore(string key, string json)
        {
            Calls.Add((key, json));
            if (key == BlockReadKey)
            {
                ReadEntered.TrySetResult();
                if (!ReadRelease.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("IO test release missing");
            }
            if (key.StartsWith("Io.Read") && FailRead) throw new InvalidOperationException("read failed");
            switch (key)
            {
                case "Io.ReadInputBit": return ReadBit(133, json);
                case "Io.ReadOutputBit": return ReadBit(Output, json);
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

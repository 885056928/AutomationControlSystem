using System.Text.Json;
using Hardware.Diagnostics;
using YK_Ethercat.Tool.ViewModels;

namespace Tests;

/// <summary>扫描点位的自动读取、直接输出与轮询生命周期；不连接真实设备。</summary>
public sealed class YkIoToolTests
{
    [Fact]
    public async Task Poll_ReadsScannedAddressesAndClearsStatesOnFailureOrDisconnect()
    {
        var session = new IoSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await ConnectAndScan(vm, session);
            var page = vm.IoPage;
            SetActive(page, true);
            await Poll(page);
            Assert.Equal(16, session.Calls.Count);
            Assert.True(page.InputPoints[7].State);
            Assert.True(page.OutputPoints[1].State);
            Assert.All(session.Calls.Take(8), call => Assert.Equal(4u, ReadIndex(call.Json)));
            Assert.All(session.Calls.Skip(8), call => Assert.Equal(9u, ReadIndex(call.Json)));
            session.FailRead = true;
            await Poll(page);
            Assert.All(page.InputPoints.Concat(page.OutputPoints), point => Assert.Null(point.State));
            Assert.Contains("read failed", vm.StatusMessage);
            await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
            Assert.Equal(8, page.InputPoints.Count);
            Assert.Equal(8, page.OutputPoints.Count);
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
            await ConnectAndScan(vm, session);
            var point = vm.IoPage.OutputPoints[2];
            await vm.IoPage.TogglePointOutputCommand.ExecuteAsync(point);
            Assert.False(vm.IsConfirmationPending);
            Assert.Equal(new[] { "Io.ReadOutputBit", "Io.WriteOutputBit", "Io.ReadOutputBit" }, session.Calls.Select(call => call.Key));
            Assert.All(session.Calls, call =>
            {
                using var json = JsonDocument.Parse(call.Json);
                Assert.Equal(9u, json.RootElement.GetProperty("byteIndex").GetUInt32());
                Assert.Equal(2u, json.RootElement.GetProperty("bitOffset").GetUInt32());
            });
            using var write = JsonDocument.Parse(session.Calls[1].Json);
            Assert.Equal(value, write.RootElement.GetProperty("value").GetBoolean());
            Assert.Equal(value, point.State);
            Assert.Equal(value ? 132 : 128, session.Output);
            Assert.Contains("实际回读", vm.StatusMessage);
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
            await ConnectAndScan(vm, session);
            SetActive(vm.IoPage, true);
            await Poll(vm.IoPage);
            var point = vm.IoPage.OutputPoints[0];
            Assert.False(point.State);
            session.Output = 1;
            await vm.IoPage.TogglePointOutputCommand.ExecuteAsync(point);
            Assert.False(point.State);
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
            await ConnectAndScan(vm, session);
            var point = vm.IoPage.OutputPoints[2];
            await vm.IoPage.TogglePointOutputCommand.ExecuteAsync(point);
            Assert.Null(point.State);
            Assert.Equal("Io.ReadOutputBit", Assert.Single(session.Calls).Key);
            Assert.Contains("read failed", vm.StatusMessage);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task AutomaticRead_OnlyRunsWhenVisibleIdleAndNotConfirming()
    {
        var session = new IoSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            SetActive(vm.IoPage, true);
            await Poll(vm.IoPage);
            Assert.Empty(session.Calls);
            await vm.IoPage.ScanHardwareCommand.ExecuteAsync(null);
            session.Calls.Clear();
            await Poll(vm.IoPage);
            Assert.Equal(16, session.Calls.Count);
            await vm.SystemPage.WarmResetCommand.ExecuteAsync(null);
            Assert.True(vm.IsConfirmationPending);
            await Poll(vm.IoPage);
            Assert.Equal(16, session.Calls.Count);
            vm.CancelCommand.Execute(null);
            SetActive(vm.IoPage, false);
            await Poll(vm.IoPage);
            Assert.Equal(16, session.Calls.Count);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    // 生命周期保持内部可见，不为测试扩大产品 API。
    internal static void SetActive(IoViewModel page, bool active) => InvokePage(page, "SetPageActive", active);
    internal static Task Poll(IoViewModel page) => (Task)InvokePage(page, "ReadAutomaticallyAsync")!;
    internal static async Task ConnectAndScan(MainWindowViewModel vm, IoSession session)
    {
        await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
        await vm.IoPage.ScanHardwareCommand.ExecuteAsync(null);
        session.Calls.Clear();
    }
    private static object? InvokePage(IoViewModel page, string method, params object[] arguments) => typeof(IoViewModel)
        .GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(page, arguments);
    private static uint ReadIndex(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("byteIndex").GetUInt32();
    }

    internal sealed class IoSession : YkDiagnosticSession
    {
        private bool _connected;
        public override uint DigitalInputBitCapacity => 40;
        public override uint DigitalOutputBitCapacity => 80;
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
            if (key is "Io.ReadInputLocation" or "Io.ReadOutputLocation")
            {
                using var mapping = JsonDocument.Parse(json);
                var index = mapping.RootElement.GetProperty("byteIndex").GetUInt32();
                return JsonSerializer.Serialize(new { valid = index == (key == "Io.ReadInputLocation" ? 4u : 9u) ? "YKE_TRUE" : "YKE_FALSE" });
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

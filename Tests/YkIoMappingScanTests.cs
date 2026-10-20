using System.Text.Json;
using Hardware.Diagnostics;
using YK_Ethercat.Tool.ViewModels;

namespace Tests;

public sealed class YkIoMappingScanTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FullSdkRange_ScansBothLastBytesAndAcceptsEnumOrNumericValid(bool numeric)
    {
        var session = new MappingSession { InputCapacity = 4096, OutputCapacity = 4096, NumericStatus = numeric };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await vm.IoPage.ScanHardwareCommand.ExecuteAsync(null);
            Assert.Equal(1024, session.Calls.Count);
            Assert.Contains(vm.IoPage.InputPoints, point => point.ByteIndex == 511 && point.BitOffset == 7);
            Assert.Contains(vm.IoPage.OutputPoints, point => point.ByteIndex == 511 && point.BitOffset == 7);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Scan_RequiresKnownCapacityAndCancellationWhileWaitingForPollNeverStartsScan()
    {
        var session = new MappingSession { InputCapacity = 0 };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            Assert.False(vm.IoPage.ScanHardwareCommand.CanExecute(null));
            session.InputCapacity = 32;
            await vm.IoPage.ScanHardwareCommand.ExecuteAsync(null);
            var original = vm.IoPage.InputPoints.ToArray();
            session.Calls.Clear();
            session.Block = true;
            session.BlockKey = "Io.ReadInputBit";
            typeof(IoViewModel).GetMethod("SetPageActive", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(vm.IoPage, [true]);
            var polling = (Task)typeof(IoViewModel).GetMethod("ReadAutomaticallyAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(vm.IoPage, null)!;
            await session.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            var scan = vm.IoPage.ScanHardwareCommand.ExecuteAsync(null);
            vm.IoPage.CancelScanCommand.Execute(null);
            session.Release.Set();
            await polling;
            await scan;
            Assert.Empty(session.Calls);
            Assert.Equal(original, vm.IoPage.InputPoints);
            Assert.Contains("取消", vm.IoPage.ScanStatus);
        }
        finally
        {
            if (!session.Disposed) session.Release.Set();
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Scan_SkipsHolesReachesLastByteMergesWithoutDuplicatesAndNeverWrites()
    {
        var session = new MappingSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.IoPage;
            Assert.False(page.ScanHardwareCommand.CanExecute(null));
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await page.ScanHardwareCommand.ExecuteAsync(null);
            Assert.Equal(16, page.InputPoints.Count);
            Assert.Equal(16, page.OutputPoints.Count);
            Assert.Contains(page.InputPoints, point => point.ByteIndex == 3 && point.BitOffset == 7);
            Assert.Contains(page.OutputPoints, point => point.ByteIndex == 4 && point.BitOffset == 7);
            Assert.All(page.InputPoints, point => Assert.Null(point.State));
            var original = page.InputPoints[0];
            Assert.Equal(9, session.Calls.Count);
            Assert.All(session.Calls, key => Assert.Contains("Location", key));
            await page.ScanHardwareCommand.ExecuteAsync(null);
            Assert.Equal(16, page.InputPoints.Count);
            Assert.Equal(16, page.OutputPoints.Count);
            Assert.Same(original, page.InputPoints[0]);
            Assert.Contains("新增输入 0", page.ScanStatus);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailureOrMalformedResponse_PreservesWholeList(bool malformed)
    {
        var session = new MappingSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await vm.IoPage.ScanHardwareCommand.ExecuteAsync(null);
            var inputs = vm.IoPage.InputPoints.ToArray();
            var outputs = vm.IoPage.OutputPoints.ToArray();
            session.Fail = !malformed;
            session.Malformed = malformed;
            await vm.IoPage.ScanHardwareCommand.ExecuteAsync(null);
            Assert.Equal(inputs, vm.IoPage.InputPoints);
            Assert.Equal(outputs, vm.IoPage.OutputPoints);
            Assert.Contains("扫描失败", vm.IoPage.ScanStatus);
            Assert.Contains(malformed ? "有效标志" : "266", vm.StatusMessage);
            Assert.True(vm.IoPage.ScanHardwareCommand.CanExecute(null));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelOrClose_WaitsForCurrentCallThenStopsWithoutPartialMerge(bool closing)
    {
        var session = new MappingSession { Block = true };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var scan = vm.IoPage.ScanHardwareCommand.ExecuteAsync(null);
            await session.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.False(vm.IoPage.IsEditable);
            Assert.False(vm.IoPage.ScanHardwareCommand.CanExecute(null));
            Assert.True(vm.IoPage.CancelScanCommand.CanExecute(null));
            Task shutdown = Task.CompletedTask;
            if (closing) shutdown = vm.ShutdownAsync();
            else vm.IoPage.CancelScanCommand.Execute(null);
            Assert.False(scan.IsCompleted);
            Assert.False(session.Disposed);
            session.Release.Set();
            await scan;
            await shutdown;
            Assert.Single(session.Calls);
            Assert.Empty(vm.IoPage.InputPoints);
            Assert.Empty(vm.IoPage.OutputPoints);
            Assert.False(vm.IoPage.CancelScanCommand.CanExecute(null));
            Assert.Contains("取消", vm.IoPage.ScanStatus);
        }
        finally
        {
            if (!session.Disposed) session.Release.Set();
            await vm.ShutdownAsync();
        }
    }

    internal sealed class MappingSession : YkDiagnosticSession
    {
        private bool _connected;
        public bool Fail, Malformed, Block, Disposed, NumericStatus;
        public uint InputCapacity = 32, OutputCapacity = 40;
        public string BlockKey = "Io.ReadInputLocation";
        public List<string> Calls { get; } = [];
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim Release { get; } = new(false);
        public override uint DigitalInputBitCapacity => InputCapacity;
        public override uint DigitalOutputBitCapacity => OutputCapacity;
        public override bool IsConnected => _connected;
        public override bool IsControllerConnected => _connected;
        public override void ConnectLocal() => _connected = true;
        public override void Disconnect() => _connected = false;
        public override void Dispose() { _connected = false; Disposed = true; Release.Dispose(); }
        public override string Execute(string key, string json)
        {
            if (key is "Io.ReadInputLocation" or "Io.ReadOutputLocation") Calls.Add(key);
            if (Block && key == BlockKey)
            {
                Entered.TrySetResult();
                if (!Release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Mapping scan test release missing");
            }
            if (key is "Io.ReadInputBit" or "Io.ReadOutputBit") return "false";
            if (key is not ("Io.ReadInputLocation" or "Io.ReadOutputLocation")) throw new InvalidOperationException("Unexpected " + key);
            using var document = JsonDocument.Parse(json);
            var index = document.RootElement.GetProperty("byteIndex").GetUInt32();
            if (index == 1 && Fail) throw new InvalidOperationException("266：库文件不匹配");
            if (index == 1 && Malformed) return "{\"valid\":\"UNKNOWN\"}";
            var valid = index == 0 || index == (key == "Io.ReadInputLocation" ? InputCapacity : OutputCapacity) / 8 - 1;
            if (NumericStatus) return "{\"valid\":" + (valid ? "1" : "0") + "}";
            return "{\"valid\":\"" + (valid ? "YKE_TRUE" : "YKE_FALSE") + "\"}";
        }
    }
}

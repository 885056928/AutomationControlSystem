using Hardware.Controllers;
using Hardware.Diagnostics;
using Hardware.Services;
using YK_Ethercat.Tool.ViewModels;
using YK_Ethercat.Controls.Core;
using YK_Ethercat.Library;

namespace Tests;

public sealed class YouKongWrapperTests
{
    [Fact]
    public void StagedOperations_RejectMissingOrRepeatedStagesBeforeNativeCalls()
    {
        var api = new FakeConnection(); using var client = new YkClient(api);
        Assert.Throws<InvalidOperationException>(() => client.OpenRuntimeChannel());
        Assert.Throws<InvalidOperationException>(() => client.CloseRuntimeChannel());
        Assert.Throws<InvalidOperationException>(() => client.System.GetThreadID());
        Assert.Throws<InvalidOperationException>(() => client.System.GetRuntimeVersion());
        Assert.Empty(api.Calls);
        client.AttachLocalController();
        Assert.Throws<InvalidOperationException>(() => client.AttachLocalController());
        Assert.Throws<InvalidOperationException>(() => client.ConnectLocal());
        Assert.Throws<InvalidOperationException>(() => client.CloseRuntimeChannel());
        client.OpenRuntimeChannel(); client.CloseRuntimeChannel();
        Assert.Throws<InvalidOperationException>(() => client.CloseRuntimeChannel());
        Assert.Equal(new[] { "load:0", "unload:0" }, api.Calls);
    }

    [Fact]
    public void LibraryExecution_UsesLocalHandleWithoutOpeningRuntime()
    {
        var api = new FakeConnection(); using var client = new YkClient(api);
        Assert.Equal(0, client.ExecuteLibrary(handle => handle));
        client.AttachLocalController();
        Assert.Equal(0, client.ExecuteLibrary(handle => handle));
        Assert.Throws<InvalidOperationException>(() => client.Execute(handle => handle));
        client.Disconnect();
        Assert.Equal(0, client.ExecuteLibrary(handle => handle));
        Assert.Empty(api.Calls);
        client.Dispose();
        Assert.Throws<ObjectDisposedException>(() => client.ExecuteLibrary(handle => handle));
    }

    [Fact]
    public void PendingDisconnect_BlocksStagedOperationsUntilRuntimeIsReleased()
    {
        var api = new FakeConnection { FailUnload = true }; var client = new YkClient(api);
        client.ConnectLocal();
        Assert.Throws<AggregateException>(() => client.Disconnect());
        Assert.False(client.IsControllerConnected);
        Assert.False(client.IsConnected);
        Assert.Throws<InvalidOperationException>(() => client.AttachLocalController());
        Assert.Throws<InvalidOperationException>(() => client.ConnectLocal());
        Assert.Throws<InvalidOperationException>(() => client.OpenRuntimeChannel());
        Assert.Throws<InvalidOperationException>(() => client.ExecuteLibrary(handle => handle));
        Assert.Throws<InvalidOperationException>(() => client.Execute(handle => handle));
        api.FailUnload = false; client.Disconnect(); client.AttachLocalController(); client.Dispose();
        Assert.Equal(new[] { "load:0", "unload:0", "unload:0" }, api.Calls);
    }

    [Fact]
    public void StagedConnection_SeparatesLocalControllerFromRuntimeResources()
    {
        var api = new FakeConnection(); using var client = new YkClient(api);
        client.AttachLocalController();
        Assert.True(client.IsControllerConnected); Assert.False(client.IsConnected);
        Assert.Empty(api.Calls);
        client.OpenRuntimeChannel(); Assert.True(client.IsConnected);
        Assert.Throws<InvalidOperationException>(() => client.OpenRuntimeChannel());
        client.CloseRuntimeChannel(); Assert.False(client.IsConnected); Assert.True(client.IsControllerConnected);
        Assert.Equal(new[] { "load:0", "unload:0" }, api.Calls);
        client.OpenRuntimeChannel(); client.Disconnect();
        Assert.Equal(new[] { "load:0", "unload:0", "load:0", "unload:0" }, api.Calls);
    }

    [Fact]
    public void LocalControllerSelection_UsesHandleZeroAndDoesNotLoadUntilRequested()
    {
        var api = new FakeConnection(); using var client = new YkClient(api);
        Assert.Equal(0, client.ExecuteLibrary(handle => handle));
        client.AttachLocalController(); Assert.Empty(api.Calls); Assert.True(client.IsControllerConnected);
        client.OpenRuntimeChannel(); client.CloseRuntimeChannel(); client.Disconnect();
        Assert.Equal(new[] { "load:0", "unload:0" }, api.Calls);
        Assert.False(client.IsControllerConnected);
    }

    [Fact]
    public void StagedLoadAndUnloadFailures_RetainOwnershipForRetry()
    {
        var api = new FakeConnection { FailLoad = true }; using var client = new YkClient(api);
        client.AttachLocalController();
        Assert.Throws<YkException>(() => client.OpenRuntimeChannel());
        Assert.True(client.IsControllerConnected); Assert.False(client.IsConnected);
        api.FailLoad = false; client.OpenRuntimeChannel(); api.FailUnload = true;
        Assert.Throws<YkException>(() => client.CloseRuntimeChannel()); Assert.True(client.IsConnected);
        api.FailUnload = false; client.CloseRuntimeChannel(); client.Disconnect();
        Assert.Equal(new[] { "load:0", "load:0", "unload:0", "unload:0" }, api.Calls);
    }

    [Fact]
    public void LocalConnection_OwnsRuntimeAndReleasesOnce()
    {
        var api = new FakeConnection();
        var client = new YkClient(api);
        Assert.False(client.IsConnected);
        Assert.Throws<InvalidOperationException>(() => client.Axis.ReadAxisActualPosition(0));
        client.ConnectLocal();
        Assert.True(client.IsConnected);
        Assert.Throws<InvalidOperationException>(() => client.ConnectLocal());
        client.Dispose(); client.Dispose();
        Assert.Equal(new[] { "load:0", "unload:0" }, api.Calls);
        Assert.Throws<ObjectDisposedException>(() => client.Axis.ReadAxisActualPosition(0));
    }

    [Fact]
    public void LocalLoadFailure_LeavesClientAvailableForRetry()
    {
        var api = new FakeConnection { FailLoad = true };
        using var client = new YkClient(api);
        var error = Assert.Throws<YkException>(() => client.ConnectLocal());
        Assert.Equal("YKM_SysLoadLib", error.Operation);
        Assert.False(client.IsControllerConnected);
        Assert.False(client.IsConnected);
        Assert.Throws<InvalidOperationException>(() => client.Execute(handle => handle));
        api.FailLoad = false; client.ConnectLocal();
        Assert.True(client.IsConnected);
        Assert.Equal(0, client.Execute(handle => handle));
        client.Disconnect();
        Assert.Equal(new[] { "load:0", "load:0", "unload:0" }, api.Calls);
    }

    [Fact]
    public void PublicConnectionApi_OnlyExposesLocalConnectionEntryPoints()
    {
        // 删除远程入口后，调用方不应再通过地址或端口建立 SDK 连接。
        var methods = typeof(YkClient).GetMethods();
        Assert.DoesNotContain(methods, method => method.Name is "Connect" or "ConnectController");
        Assert.DoesNotContain(typeof(Hardware.Diagnostics.YkDiagnosticSession).GetMethods(), method => method.Name is "Connect" or "ConnectController");
        Assert.DoesNotContain(typeof(YkConnectionApi).GetMethods(), method => method.Name is "Connect" or "Close");
    }

    [Fact]
    public void LocalConnection_DoesNotCloseSharedMemoryHandle()
    {
        var api = new FakeConnection();
        using (var client = new YkClient(api)) client.ConnectLocal();
        Assert.Equal(new[] { "load:0", "unload:0" }, api.Calls);
    }

    [Fact]
    public void Validation_RejectsInvalidBuffersAndIndicesBeforeNativeCalls()
    {
        using var client = new YkClient(new FakeConnection());
        Assert.Throws<ArgumentOutOfRangeException>(() => client.Axis.ReadAxisActualPosition(1024));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.Axis.MoveAbsolute(0, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.Io.ReadInputBit(512, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.Io.ReadInputBit(0, 8));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.Pdo.ReadIndex((YKE_NODE)0, 0, 0, 0));
        Assert.Throws<ArgumentException>(() => client.Pdo.WriteIndex((YKE_NODE)0, 0, 0, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.Sdo.BeginRead((YKE_NODE)0, 0, 0x1000, 0, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.Sdo.BeginWrite((YKE_NODE)0, 0, 0x1000, 0, 1, 256));
    }

    [Fact]
    public void LocalUnloadFailure_ReportsOriginalCodeAndRetainsResourcesForRetry()
    {
        var api = new FakeConnection { FailUnload = true };
        var client = new YkClient(api);
        client.ConnectLocal();
        var error = Assert.Throws<AggregateException>(() => client.Disconnect());
        var nativeError = Assert.IsType<YkException>(Assert.Single(error.InnerExceptions));
        Assert.Equal("YKM_SysUnloadLib", nativeError.Operation);
        Assert.Equal((YKE_RESULT_CODE)(-1), nativeError.ResultCode);
        Assert.False(client.IsConnected);
        api.FailUnload = false; client.Dispose();
        Assert.Equal(new[] { "load:0", "unload:0", "unload:0" }, api.Calls);
    }

    [Fact]
    public void LocalUnloadFailure_CanRetryAndExecutePropagatesSdkErrors()
    {
        var api = new FakeConnection { FailUnload = true };
        var client = new YkClient(api);
        client.ConnectLocal();
        var error = Assert.Throws<YkException>(() => client.Execute<int>(_ =>
        {
            YkException.Check("Read", (YKE_RESULT_CODE)(-2));
            return 123;
        }));
        Assert.Equal((YKE_RESULT_CODE)(-2), error.ResultCode);
        Assert.Throws<AggregateException>(() => client.Dispose());
        Assert.False(client.IsConnected);
        Assert.Throws<InvalidOperationException>(() => client.Axis.ReadAxisActualPosition(0));
        api.FailUnload = false; client.Dispose();
        Assert.Equal(new[] { "load:0", "unload:0", "unload:0" }, api.Calls);
    }

    private sealed class FakeConnection : YkConnectionApi
    {
        public List<string> Calls { get; } = [];
        public bool FailLoad, FailUnload;
        public override YKE_RESULT_CODE Load(int handle) { Calls.Add("load:" + handle); return FailLoad ? (YKE_RESULT_CODE)(-1) : YKE_RESULT_CODE.YKE_RET_OK; }
        public override YKE_RESULT_CODE Unload(int handle) { Calls.Add("unload:" + handle); return FailUnload ? (YKE_RESULT_CODE)(-1) : YKE_RESULT_CODE.YKE_RET_OK; }
    }

    [Fact]
    public void ColdReset_InvalidatesRuntimeAndRetainsResourcesUntilDisconnect()
    {
        var api = new ResetApi();
        using var client = new YkClient(api);
        client.ConnectLocal();
        client.System.SysColdReset(1000);
        Assert.Equal(new[] { "load:0", "cold:0:1000" }, api.Calls);
        Assert.False(client.IsConnected);
        Assert.True(client.IsControllerConnected);
        Assert.Throws<InvalidOperationException>(() => client.Execute(_ => true));
        client.Disconnect();
        Assert.Equal("unload:0", api.Calls.Last());
        client.ConnectLocal();
        Assert.True(client.IsConnected);
    }

    [Fact]
    public void ColdReset_CanReleaseRetainedChannelBeforeOpeningAgain()
    {
        var api = new ResetApi();
        using var client = new YkClient(api);
        client.ConnectLocal();
        client.System.SysColdReset(1000);
        client.CloseRuntimeChannel();
        Assert.Equal("unload:0", api.Calls.Last());
        Assert.True(client.IsControllerConnected);
        Assert.False(client.IsConnected);
        client.OpenRuntimeChannel();
        Assert.True(client.IsConnected);
    }

    [Fact]
    public void WarmReset_PreservesChannelAndPropagatesSdkFailure()
    {
        var api = new ResetApi();
        using var client = new YkClient(api);
        client.ConnectLocal();
        client.System.SysWarmReset(YKE_NODE.YKE_ECAT_A);
        Assert.Equal("warm:0:YKE_ECAT_A", api.Calls.Last());
        Assert.True(client.IsConnected);
        api.FailReset = true;
        Assert.Throws<YkException>(() => client.System.SysWarmReset(YKE_NODE.YKE_ECAT_B));
        Assert.Throws<YkException>(() => client.System.SysColdReset(1000));
        Assert.True(client.IsConnected);
    }

    [Fact]
    public void Reset_RejectsInvalidParametersAndDisconnectedCallsBeforeSdk()
    {
        var api = new ResetApi();
        using var client = new YkClient(api);
        Assert.Throws<InvalidOperationException>(() => client.System.SysColdReset(1000));
        Assert.Throws<InvalidOperationException>(() => client.System.SysWarmReset(YKE_NODE.YKE_ECAT_A));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.System.SysColdReset(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.System.SysColdReset(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.System.SysWarmReset((YKE_NODE)999));
        Assert.Empty(api.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ToolReset_RoutesToSdkAndRefreshesColdResetState(bool cold)
    {
        var api = new ResetApi();
        var hardware = new ResetHardware(new YkClient(api));
        var manager = new HardwareManager();
        manager.RegisterController(hardware);
        var vm = new MainWindowViewModel(new YkDiagnosticSession(manager, hardware.ControllerId));
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var command = cold ? vm.SystemPage.ColdResetCommand : vm.SystemPage.WarmResetCommand;
            await command.ExecuteAsync(null);
            Assert.Equal(new[] { "load:0" }, api.Calls);
            await vm.SystemPage.ConfirmCommand.ExecuteAsync(null);
            Assert.Equal(cold ? "cold:0:1000" : "warm:0:YKE_ECAT_A", api.Calls.Last());
            Assert.Equal(!cold, vm.IsConnected);
            Assert.Equal(!cold, hardware.IsConnected);
            if (cold)
            {
                Assert.False(vm.AxisPage.PowerOnCommand.CanExecute(null));
                Assert.False(vm.SystemPage.ColdResetCommand.CanExecute(null));
                Assert.Contains("重新连接", vm.StatusMessage);
                Assert.True(vm.SystemPage.DisconnectCommand.CanExecute(null));
                await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
                await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
                Assert.True(vm.IsConnected);
            }
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    private sealed class ResetHardware(YkClient client) : YkEthercatHardware(client);

    private sealed class ResetApi : YkConnectionApi
    {
        public List<string> Calls { get; } = [];
        public bool FailReset { get; set; }
        public override YKE_RESULT_CODE Load(int handle) { Calls.Add($"load:{handle}"); return 0; }
        public override YKE_RESULT_CODE Unload(int handle) { Calls.Add($"unload:{handle}"); return 0; }
        public override YKE_RESULT_CODE ColdReset(int handle, double delay)
        {
            Calls.Add($"cold:{handle}:{delay}");
            return FailReset ? (YKE_RESULT_CODE)(-1) : 0;
        }
        public override YKE_RESULT_CODE WarmReset(int handle, YKE_NODE master)
        {
            Calls.Add($"warm:{handle}:{master}");
            return FailReset ? (YKE_RESULT_CODE)(-1) : 0;
        }
    }
}

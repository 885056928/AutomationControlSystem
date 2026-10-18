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
        Assert.Throws<InvalidOperationException>(() => client.ConnectController("127.0.0.1"));
        Assert.Throws<InvalidOperationException>(() => client.CloseRuntimeChannel());
        client.OpenRuntimeChannel(); client.CloseRuntimeChannel();
        Assert.Throws<InvalidOperationException>(() => client.CloseRuntimeChannel());
        Assert.Equal(new[] { "load:0", "unload:0" }, api.Calls);
    }

    [Fact]
    public void LibraryExecution_UsesSelectedTransportWithoutOpeningRuntime()
    {
        var api = new FakeConnection(); using var client = new YkClient(api);
        Assert.Equal(0, client.ExecuteLibrary(handle => handle));
        client.ConnectController("127.0.0.1");
        Assert.Equal(7, client.ExecuteLibrary(handle => handle));
        Assert.Throws<InvalidOperationException>(() => client.Execute(handle => handle));
        client.Disconnect();
        Assert.Equal(0, client.ExecuteLibrary(handle => handle));
        Assert.Equal(new[] { "connect", "close:7" }, api.Calls);
        client.Dispose();
        Assert.Throws<ObjectDisposedException>(() => client.ExecuteLibrary(handle => handle));
    }

    [Fact]
    public void PendingDisconnect_BlocksStagedOperationsUntilOwnedHandleIsReleased()
    {
        var api = new FakeConnection { FailClose = true }; var client = new YkClient(api);
        client.ConnectController("127.0.0.1");
        Assert.Throws<AggregateException>(() => client.Disconnect());
        Assert.False(client.IsControllerConnected);
        Assert.Throws<InvalidOperationException>(() => client.OpenRuntimeChannel());
        Assert.Throws<InvalidOperationException>(() => client.ExecuteLibrary(handle => handle));
        api.FailClose = false; client.Disconnect(); client.AttachLocalController(); client.Dispose();
        Assert.Equal(new[] { "connect", "close:7", "close:7" }, api.Calls);
    }

    [Fact]
    public void StagedConnection_SeparatesControllerTransportFromRuntimeResources()
    {
        var api = new FakeConnection(); using var client = new YkClient(api);
        client.ConnectController("127.0.0.1");
        Assert.True(client.IsControllerConnected); Assert.False(client.IsConnected);
        Assert.Equal(new[] { "connect" }, api.Calls);
        client.OpenRuntimeChannel(); Assert.True(client.IsConnected);
        Assert.Throws<InvalidOperationException>(() => client.OpenRuntimeChannel());
        client.CloseRuntimeChannel(); Assert.False(client.IsConnected); Assert.True(client.IsControllerConnected);
        Assert.Equal(new[] { "connect", "load:7", "unload:7" }, api.Calls);
        client.OpenRuntimeChannel(); client.Disconnect();
        Assert.Equal(new[] { "connect", "load:7", "unload:7", "load:7", "unload:7", "close:7" }, api.Calls);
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
        client.ConnectController("127.0.0.1");
        Assert.Throws<YkException>(() => client.OpenRuntimeChannel());
        Assert.True(client.IsControllerConnected); Assert.False(client.IsConnected);
        api.FailLoad = false; client.OpenRuntimeChannel(); api.FailUnload = true;
        Assert.Throws<YkException>(() => client.CloseRuntimeChannel()); Assert.True(client.IsConnected);
        api.FailUnload = false; client.CloseRuntimeChannel(); client.Disconnect();
        Assert.Equal(new[] { "connect", "load:7", "load:7", "unload:7", "unload:7", "close:7" }, api.Calls);
    }

    [Fact]
    public void Connection_OwnsOneHandleAndReleasesInOrder()
    {
        var api = new FakeConnection();
        var client = new YkClient(api);
        Assert.False(client.IsConnected);
        Assert.Throws<InvalidOperationException>(() => client.Axis.ReadAxisActualPosition(0));
        client.Connect("127.0.0.1");
        Assert.True(client.IsConnected);
        Assert.Throws<InvalidOperationException>(() => client.ConnectLocal());
        client.Dispose(); client.Dispose();
        Assert.Equal(new[] { "connect", "load:7", "unload:7", "close:7" }, api.Calls);
        Assert.Throws<ObjectDisposedException>(() => client.Axis.ReadAxisActualPosition(0));
    }

    [Fact]
    public void LoadFailure_RollsBackRemoteHandle()
    {
        var api = new FakeConnection { FailLoad = true };
        using var client = new YkClient(api);
        var error = Assert.Throws<YkException>(() => client.Connect("127.0.0.1"));
        Assert.Equal("YKM_SysLoadLib", error.Operation);
        Assert.False(client.IsConnected);
        Assert.Equal(new[] { "connect", "load:7", "close:7" }, api.Calls);
    }

    [Fact]
    public void CloseFailure_RetainsHandleForRetryAndDoesNotUnloadTwice()
    {
        var api = new FakeConnection { FailClose = true };
        var client = new YkClient(api);
        client.Connect("127.0.0.1");
        Assert.Throws<AggregateException>(() => client.Dispose());
        Assert.False(client.IsConnected);
        Assert.Throws<InvalidOperationException>(() => client.ConnectLocal());
        api.FailClose = false;
        client.Dispose();
        Assert.Equal(new[] { "connect", "load:7", "unload:7", "close:7", "close:7" }, api.Calls);
    }

    [Fact]
    public void LocalConnection_DoesNotCloseSharedMemoryHandle()
    {
        var api = new FakeConnection();
        using (var client = new YkClient(api)) client.ConnectLocal();
        Assert.Equal(new[] { "load:0", "unload:0" }, api.Calls);
    }

    [Fact]
    public void Validation_RejectsInvalidBuffersAndAddressesBeforeNativeCalls()
    {
        using var client = new YkClient(new FakeConnection());
        Assert.Throws<ArgumentException>(() => client.Connect("bad-address"));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.Connect("127.0.0.1", 0));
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
    public void UnloadFailure_StillClosesRemoteConnectionAndReportsOriginalCode()
    {
        var api = new FakeConnection { FailUnload = true };
        var client = new YkClient(api);
        client.Connect("127.0.0.1");
        var error = Assert.Throws<AggregateException>(() => client.Disconnect());
        var nativeError = Assert.IsType<YkException>(Assert.Single(error.InnerExceptions));
        Assert.Equal("YKM_SysUnloadLib", nativeError.Operation);
        Assert.Equal((YKE_RESULT_CODE)(-1), nativeError.ResultCode);
        Assert.False(client.IsConnected);
        client.Dispose();
        Assert.Equal(new[] { "connect", "load:7", "unload:7", "close:7" }, api.Calls);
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
        public bool FailLoad, FailClose, FailUnload;
        public override YKE_RESULT_CODE Connect(byte[] address, uint port, out int handle) { Calls.Add("connect"); handle = 7; return YKE_RESULT_CODE.YKE_RET_OK; }
        public override YKE_RESULT_CODE Load(int handle) { Calls.Add("load:" + handle); return FailLoad ? (YKE_RESULT_CODE)(-1) : YKE_RESULT_CODE.YKE_RET_OK; }
        public override YKE_RESULT_CODE Unload(int handle) { Calls.Add("unload:" + handle); return FailUnload ? (YKE_RESULT_CODE)(-1) : YKE_RESULT_CODE.YKE_RET_OK; }
        public override YKE_RESULT_CODE Close(int handle) { Calls.Add("close:" + handle); return FailClose ? (YKE_RESULT_CODE)(-1) : YKE_RESULT_CODE.YKE_RET_OK; }
    }
}

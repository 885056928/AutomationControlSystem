using Hardware.Controllers;
using Hardware.Diagnostics;
using Hardware.Services;
using YK_Ethercat.Controls.Core;
using YK_Ethercat.Library;

namespace Tests;

public sealed class YkDiagnosticsTests
{
    [Fact]
    public void StagedLifecycle_SeparatesLocalControllerAndRuntimeAndStopsOwnedAxesBeforeRelease()
    {
        var api = new LocalApi();
        using var session = new MotionSession(new YkClient(api));
        session.AttachLocalController();
        Assert.True(session.IsControllerConnected); Assert.False(session.IsConnected);
        Assert.Empty(api.Calls);
        session.OpenRuntimeChannel(); session.SeedMotion(7);
        Assert.True(session.IsConnected);
        session.CloseRuntimeChannel();
        Assert.True(session.IsControllerConnected); Assert.False(session.IsConnected);
        Assert.Equal(new[] { 7u }, session.Stops);
        Assert.Equal(new[] { "load:0", "unload:0" }, api.Calls);
        session.OpenRuntimeChannel(); session.Disconnect();
        Assert.False(session.IsControllerConnected); Assert.False(session.IsConnected);
        Assert.Equal(new[] { 7u }, session.Stops);
        Assert.Equal(new[] { "load:0", "unload:0", "load:0", "unload:0" }, api.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedStopOrRead_DuringRuntimeReleasePreservesChannelAndOwnedAxes(bool failRead)
    {
        var api = new LocalApi();
        using var session = new MotionSession(new YkClient(api));
        session.AttachLocalController(); session.OpenRuntimeChannel(); session.SeedMotion(7); session.SeedMotion(8);
        session.FailRead = failRead; session.FailStop = !failRead;
        Assert.Throws<AggregateException>(() => session.CloseRuntimeChannel());
        Assert.True(session.IsControllerConnected); Assert.True(session.IsConnected); Assert.Equal(0, api.Unloads);
        Assert.Equal(new[] { 7u, 8u }, session.Stops);
        session.FailRead = session.FailStop = false; session.CloseRuntimeChannel();
        Assert.True(session.IsControllerConnected); Assert.False(session.IsConnected); Assert.Equal(1, api.Unloads);
        Assert.Equal(new[] { 7u, 8u, 7u, 8u }, session.Stops);
        session.OpenRuntimeChannel(); session.Disconnect();
        Assert.Equal(new[] { 7u, 8u, 7u, 8u }, session.Stops);
    }

    [Fact]
    public void FailedRuntimeOperations_RefreshSnapshotsAndCanBeRetried()
    {
        var api = new LocalApi { FailLoad = true };
        using var session = new MotionSession(new YkClient(api));
        session.AttachLocalController();
        Assert.Throws<YkException>(() => session.OpenRuntimeChannel());
        Assert.True(session.IsControllerConnected); Assert.False(session.IsConnected);
        api.FailLoad = false; session.OpenRuntimeChannel(); session.SeedMotion(7);
        api.FailUnload = true;
        Assert.Throws<YkException>(() => session.CloseRuntimeChannel());
        Assert.True(session.IsControllerConnected); Assert.True(session.IsConnected);
        api.FailUnload = false; session.CloseRuntimeChannel();
        Assert.True(session.IsControllerConnected); Assert.False(session.IsConnected);
        Assert.Equal(new[] { 7u, 7u }, session.Stops);
        session.Disconnect();
        Assert.False(session.IsControllerConnected); Assert.Equal(2, api.Unloads);
    }

    [Fact]
    public void OnlyLibraryVersion_CanBeValidatedBeforeRuntimeChannelOpens()
    {
        using var session = new MotionSession(new YkClient(new LocalApi()));
        // 用参数校验确认已进入库版本指令分支，避免测试调用真实 DLL。
        Assert.Throws<ArgumentException>(() => session.Execute("System.GetSysVersion", "{\"unexpected\":1}"));
        Assert.Throws<InvalidOperationException>(() => session.Execute("System.GetRuntimeVersion", "{}"));
        Assert.Throws<InvalidOperationException>(() => session.Execute("System.GetThreadID", "{}"));
    }

    [Fact]
    public void Execution_RejectsUnknownMethodsAndPropagatesValidationWithoutReflectionWrapper()
    {
        using var session = new MotionSession(new YkClient(new LocalApi()));
        session.ConnectLocal();
        Assert.Throws<ArgumentException>(() => session.Execute("System.GetType", "{}"));
        Assert.Throws<ArgumentOutOfRangeException>(() => session.Execute("Io.ReadInputBit", "{\"byteIndex\":512,\"bitOffset\":0}"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedStopOrRead_PreservesConnectionAndOwnedAxesUntilSuccessfulRetry(bool failRead)
    {
        var api = new LocalApi();
        var session = new MotionSession(new YkClient(api)) { FailRead = failRead, FailStop = !failRead };
        session.ConnectLocal(); session.SeedMotion(7); session.SeedMotion(8);
        Assert.Throws<AggregateException>(() => session.Dispose());
        Assert.True(session.IsConnected); Assert.Equal(0, api.Unloads);
        Assert.Equal(new[] { 7u, 8u }, session.Stops);
        session.FailRead = session.FailStop = false; session.Dispose();
        Assert.False(session.IsConnected); Assert.Equal(1, api.Unloads);
        Assert.Equal(new[] { 7u, 8u, 7u, 8u }, session.Stops);
    }

    private sealed class LocalApi : YkConnectionApi
    {
        public int Unloads;
        public bool FailLoad, FailUnload;
        public List<string> Calls { get; } = [];
        public override YKE_RESULT_CODE Load(int handle)
        { Calls.Add($"load:{handle}"); return FailLoad ? (YKE_RESULT_CODE)(-1) : 0; }
        public override YKE_RESULT_CODE Unload(int handle)
        { Calls.Add($"unload:{handle}"); Unloads++; return FailUnload ? (YKE_RESULT_CODE)(-1) : 0; }
    }
    private sealed class MotionSession : YkDiagnosticSession
    {
        public MotionSession(YkClient client) : this(new MotionHardware(client)) { }
        private MotionSession(MotionHardware hardware) : base(Register(hardware), hardware.ControllerId) => Hardware = hardware;

        public MotionHardware Hardware { get; }
        public bool FailStop { get => Hardware.FailStop; set => Hardware.FailStop = value; }
        public bool FailRead { get => Hardware.FailRead; set => Hardware.FailRead = value; }
        public List<uint> Stops => Hardware.Stops;
        public void SeedMotion(uint axis) => Hardware.SeedMotion(axis);

        private static HardwareManager Register(MotionHardware hardware)
        {
            var manager = new HardwareManager();
            manager.RegisterController(hardware);
            return manager;
        }
    }

    private sealed class MotionHardware(YkClient client) : YkEthercatHardware(client)
    {
        public bool FailStop, FailRead;
        public List<uint> Stops { get; } = [];
        // 只植入待回收的运动归属，停止与失败重试仍走实际硬件生命周期。
        public void SeedMotion(uint axis) => ((HashSet<uint>)typeof(YkEthercatHardware).GetField("_movingAxes", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(this)!).Add(axis);
        protected override void StopOwnedAxis(uint axis)
        {
            Stops.Add(axis);
            if (FailStop) throw new InvalidOperationException("Stop failed");
        }
        protected override bool IsOwnedAxisMoving(uint axis) => FailRead ? throw new InvalidOperationException("Read failed") : false;
    }

    [Fact]
    public async Task ConnectionStatus_DoesNotWaitForBusyNativeClient()
    {
        using var session = new MotionSession(new YkClient(new LocalApi()));
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var client = typeof(YkEthercatHardware).GetField("_client", flags)!.GetValue(session.Hardware)!;
        var gate = client.GetType().GetField("_gate", flags)!.GetValue(client)!;
        using var release = new ManualResetEventSlim(false);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocked = Task.Run(() =>
        {
            lock (gate)
            {
                entered.SetResult();
                Assert.True(release.Wait(TimeSpan.FromSeconds(5)));
            }
        });
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(await Task.Run(() => session.IsConnected).WaitAsync(TimeSpan.FromSeconds(1)));
            Assert.False(await Task.Run(() => session.IsControllerConnected).WaitAsync(TimeSpan.FromSeconds(1)));
        }
        finally
        {
            release.Set();
            await blocked;
        }
    }

    [Fact]
    public void Catalog_ContainsExistingSdkGroupsAndTemplatesAreValidWithoutConnecting()
    {
        using var session = new YkDiagnosticSession();
        Assert.False(session.IsConnected);
        Assert.Equal(new[] { "Axis", "Io", "System", "Pdo", "Sdo" }, session.Commands.Select(command => command.Group).Distinct());
        Assert.Contains(session.Commands, command => command.Key == "Axis.MoveAbsoluteEx");
        Assert.Contains(session.Commands, command => command.Key == "Io.WriteOutputBit");
        Assert.Contains(session.Commands, command => command.Key == "Sdo.ReadStatus");
        Assert.Contains(session.Commands, command => command.Key == "System.GetThreadID");
        Assert.All(session.Commands, command => command.ValidateParameters(command.ParameterTemplate));
        Assert.Throws<InvalidOperationException>(() => session.Execute("System.GetRuntimeVersion", "{}"));
    }

    [Fact]
    public void Parameters_RejectMissingUnknownDuplicateAndInvalidEnumFields()
    {
        using var session = new YkDiagnosticSession();
        var output = session.Commands.Single(command => command.Key == "Io.WriteOutputBit");
        Assert.Throws<ArgumentException>(() => output.ValidateParameters("{\"byteIndex\":0}"));
        Assert.Throws<ArgumentException>(() => output.ValidateParameters("{\"byteIndex\":0,\"bitOffset\":0,\"value\":true,\"unknown\":1}"));
        Assert.Throws<ArgumentException>(() => output.ValidateParameters("{\"byteIndex\":0,\"byteIndex\":1,\"bitOffset\":0,\"value\":true}"));
        var stop = session.Commands.Single(command => command.Key == "Axis.StopAxis");
        Assert.Throws<ArgumentException>(() => stop.ValidateParameters("{\"axisIndex\":0,\"dec_sel\":999999}"));
        var move = session.Commands.Single(command => command.Key == "Axis.MoveAbsoluteEx");
        var json = System.Text.Json.Nodes.JsonNode.Parse(move.ParameterTemplate)!;
        json["config"]!["res"] = new System.Text.Json.Nodes.JsonArray();
        Assert.Throws<ArgumentException>(() => move.ValidateParameters(json.ToJsonString()));
    }
}

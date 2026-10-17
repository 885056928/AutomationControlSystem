using Hardware.Diagnostics;

namespace Tests;

public sealed class YkDiagnosticsTests
{
    [Fact]
    public void Execution_RejectsUnknownMethodsAndPropagatesValidationWithoutReflectionWrapper()
    {
        using var session = new MotionSession(new YK_Ethercat.YkClient(new LocalApi()));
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
        var session = new MotionSession(new YK_Ethercat.YkClient(api)) { FailRead = failRead, FailStop = !failRead };
        session.ConnectLocal(); session.SeedMotion(7); session.SeedMotion(8);
        Assert.Throws<AggregateException>(() => session.Dispose());
        Assert.True(session.IsConnected); Assert.Equal(0, api.Unloads);
        Assert.Equal(new[] { 7u, 8u }, session.Stops);
        session.FailRead = session.FailStop = false; session.Dispose();
        Assert.False(session.IsConnected); Assert.Equal(1, api.Unloads);
        Assert.Equal(new[] { 7u, 8u, 7u, 8u }, session.Stops);
    }

    private sealed class LocalApi : YK_Ethercat.YkConnectionApi
    {
        public int Unloads;
        public override YKCat2.YKE_RESULT_CODE Load(int handle) => 0;
        public override YKCat2.YKE_RESULT_CODE Unload(int handle) { Unloads++; return 0; }
    }
    private sealed class MotionSession(YK_Ethercat.YkClient client) : YkDiagnosticSession(client)
    {
        public bool FailStop, FailRead;
        public List<uint> Stops { get; } = [];
        public void SeedMotion(uint axis) => ((HashSet<uint>)typeof(YkDiagnosticSession).GetField("_movingAxes", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(this)!).Add(axis);
        protected override void StopOwnedAxis(uint axis) { Stops.Add(axis); if (FailStop) throw new InvalidOperationException("Stop failed"); }
        protected override bool IsOwnedAxisMoving(uint axis) => FailRead ? throw new InvalidOperationException("Read failed") : false;
    }

    [Fact]
    public async Task ConnectionStatus_DoesNotWaitForBusyNativeClient()
    {
        using var session = new YkDiagnosticSession();
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var client = typeof(YkDiagnosticSession).GetField("_client", flags)!.GetValue(session)!;
        var gate = client.GetType().GetField("_gate", flags)!.GetValue(client)!;
        using var release = new ManualResetEventSlim(false);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocked = Task.Run(() => { lock (gate) { entered.SetResult(); release.Wait(TimeSpan.FromSeconds(5)); } });
        try
        {
            await entered.Task;
            Assert.False(await Task.Run(() => session.IsConnected).WaitAsync(TimeSpan.FromSeconds(1)));
        }
        finally { release.Set(); await blocked; }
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

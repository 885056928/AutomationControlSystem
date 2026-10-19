using Hardware.Controllers;
using Hardware.Models;
using Motion.Services;
using RunTimeData.Models;
using RunTimeData.Services;

namespace Tests;

public sealed class YkMotionControllerTests
{
    [Fact]
    public async Task Connection_OnlyReadsConfiguredAxesAndIoAndCommandsUseExplicitAddresses()
    {
        var hardware = new FakeHardware();
        var driver = new YkEthercatMotionController(new Dictionary<string, uint> { ["Elevator"] = 7 },
            [new("I0", DigitalIoDirection.Input, new(0, 3, 4)), new("Q0", DigitalIoDirection.Output, new(0, 5, 6))], hardware);
        await using var manager = new MotionControlManager(driver, new RuntimeDataStore());
        await manager.ConnectAsync();
        Assert.Equal(1, hardware.Connects); Assert.Equal(0, hardware.CommandCount);
        var axis = Assert.Single(manager.RuntimeDataStore.Current.Axes);
        Assert.Equal("Elevator", axis.AxisId); Assert.Equal(23m, axis.Position);
        Assert.True(axis.PositiveLimit); Assert.False(axis.NegativeLimit); Assert.True(axis.OriginSignal);
        Assert.Equal(new[] { (3u, 4u), (5u, 6u) }, hardware.IoReads);
        await manager.MoveAbsoluteAsync("Elevator", 12, 5);
        Assert.Equal((7u, 12m, 5m), hardware.LastMove);
        await manager.WriteDigitalOutputAsync("Q0", true); Assert.Equal((5u, 6u, true), hardware.LastOutput);
        Assert.False((await manager.WriteDigitalOutputAsync("I0", true)).Success);
        Assert.False((await manager.HomeAsync("NotConfigured")).Success);
    }

    [Fact]
    public async Task HardwareFailure_IsNotReportedAsSuccessfulReadbackAndResourcesAreReleased()
    {
        var hardware = new FakeHardware { FailConnect = true };
        var controller = new YkEthercatMotionController(new Dictionary<string, uint> { ["A"] = 7 }, [], hardware);
        await Assert.ThrowsAsync<InvalidOperationException>(() => controller.ConnectAsync());
        Assert.Equal(MotionConnectionState.Fault, controller.ConnectionState);
        await controller.DisposeAsync(); Assert.Equal(1, hardware.Disposals);
    }

    [Fact]
    public async Task MultipleIoBoards_ResolveDifferentSdkBytesAndShutdownStopsOnlyOwnedMotion()
    {
        var hardware = new FakeHardware { PhysicalMapping = true, Moving = true };
        var controller = new YkEthercatMotionController(new Dictionary<string, uint> { ["A"] = 7, ["B"] = 8 },
            [new("I0001.00", DigitalIoDirection.Input, YkIoAddress.Parse("I0001.00", false)),
             new("Q0001.31", DigitalIoDirection.Output, YkIoAddress.Parse("Q0001.31", true))], hardware);
        await controller.ConnectAsync();
        await controller.ReadDigitalIoAsync();
        Assert.Equal(new[] { (8u, 0u), (44u, 7u) }, hardware.IoReads);
        await controller.WriteDigitalOutputAsync("Q0001.31", true);
        Assert.Equal((44u, 7u, true), hardware.LastOutput);
        await controller.DisconnectAsync();
        Assert.Empty(hardware.StoppedAxes); // 连接前已运动的轴不属于本程序。
        await controller.ConnectAsync();
        await controller.MoveAbsoluteAsync("A", 12, 5);
        await controller.DisposeAsync();
        Assert.Equal(new[] { 7u }, hardware.StoppedAxes);
        Assert.Equal(1, hardware.Disposals);
    }

    [Fact]
    public async Task Shutdown_StopFailureStillAttemptsOtherOwnedAxesAndReleasesHardware()
    {
        var hardware = new FakeHardware { Moving = true, FailStop = true };
        var controller = new YkEthercatMotionController(new Dictionary<string, uint> { ["A"] = 7, ["B"] = 8 }, [], hardware);
        await controller.ConnectAsync();
        await controller.MoveAbsoluteAsync("A", 12, 5);
        await controller.MoveAbsoluteAsync("B", 12, 5);
        await Assert.ThrowsAsync<AggregateException>(async () => await controller.DisposeAsync());
        Assert.Equal(new[] { 7u, 8u }, hardware.StoppedAxes);
        Assert.Equal(1, hardware.Disposals); Assert.False(hardware.IsConnected);
    }

    [Fact]
    public async Task Shutdown_ReadFailureStillSendsStopToOwnedAxis()
    {
        var hardware = new FakeHardware();
        var controller = new YkEthercatMotionController(new Dictionary<string, uint> { ["A"] = 7 }, [], hardware);
        await controller.ConnectAsync(); await controller.MoveAbsoluteAsync("A", 12, 5);
        hardware.FailRead = true;
        await Assert.ThrowsAsync<AggregateException>(async () => await controller.DisposeAsync());
        Assert.Equal(new[] { 7u }, hardware.StoppedAxes);
        Assert.Equal(1, hardware.Disposals);
    }

    internal sealed class FakeHardware : YkEthercatHardware
    {
        private bool _connected;
        public bool FailConnect, Moving, PhysicalMapping, FailStop, FailRead;
        public List<uint> StoppedAxes { get; } = [];
        public int Connects, CommandCount, Disposals;
        public List<(uint, uint)> IoReads { get; } = [];
        public (uint, decimal, decimal) LastMove;
        public (uint, uint, bool) LastOutput;
        public override bool IsConnected => _connected;
        public override void ConnectLocal() { Connects++; if (FailConnect) throw new InvalidOperationException("Runtime unavailable"); _connected = true; }
        public override void Disconnect() => _connected = false;
        public override YkAxisReadback ReadAxis(uint number) => FailRead ? throw new InvalidOperationException("Read failed") : new(true, true, Moving, 23, 0, 0, 0, 0, false, true, false, true, 0, 0);
        public override void MoveAbsolute(uint number, decimal position, decimal velocity) { CommandCount++; LastMove = (number, position, velocity); }
        public override uint ResolveIoByte(YkIoAddress address, bool output) => PhysicalMapping ? (output ? 16u + (uint)address.BoardNo * 24 : (uint)address.BoardNo * 8) + address.ByteIndex : address.ByteIndex;
        public override bool ReadInput(uint byteIndex, uint bit) { IoReads.Add((byteIndex, bit)); return true; }
        public override bool ReadOutput(uint byteIndex, uint bit) { IoReads.Add((byteIndex, bit)); return false; }
        public override void WriteOutput(uint byteIndex, uint bit, bool value) { CommandCount++; LastOutput = (byteIndex, bit, value); }
        public override void Stop(uint number, bool emergency) { CommandCount++; StoppedAxes.Add(number); if (FailStop) throw new InvalidOperationException("Stop failed"); Moving = false; }
        public override void Dispose() { Disposals++; _connected = false; }
    }
}

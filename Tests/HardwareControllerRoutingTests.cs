using Hardware.Abstractions;
using Hardware.Connections;
using Hardware.Diagnostics;
using Hardware.Models;
using Hardware.Services;

namespace Tests;

public sealed class HardwareControllerRoutingTests
{
    [Fact]
    public void Session_RoutesAbsoluteMoveAndReturnsResultFromSelectedController()
    {
        var manager = new HardwareManager();
        var first = new FakeController("first", 4);
        var selected = new FakeController("selected", 12) { Result = "{\"accepted\":true}" };
        manager.RegisterController(first);
        manager.RegisterController(selected);
        using var session = new YkDiagnosticSession(manager, "SELECTED");
        const string parameters = "{\"axisIndex\":7,\"config\":{\"position\":123.45}}";

        Assert.Equal(selected.Result, session.Execute("Axis.MoveAbsoluteEx", parameters));
        Assert.Equal(new[] { ("Axis.MoveAbsoluteEx", parameters) }, selected.Executions);
        Assert.Empty(first.Executions);
        Assert.Same(selected.Commands, session.Commands);
        Assert.Equal(12u, session.AxisCapacity);
        Assert.Same(selected, manager.GetController("SELECTED"));
        Assert.Equal(2, manager.Controllers.Count);
    }

    [Fact]
    public void UnknownController_IsRejectedWithoutCallingRegisteredController()
    {
        var manager = new HardwareManager();
        var controller = new FakeController("known");
        manager.RegisterController(controller);

        Assert.Null(manager.GetController("missing"));
        // 每个带控制器标识的入口都必须拒绝缺失标识，避免误操作现有设备。
        Action[] operations =
        [
            () => manager.GetControllerCommands("missing"),
            () => manager.GetControllerAxisCapacity("missing"),
            () => manager.IsControllerConnected("missing"),
            () => manager.IsRuntimeConnected("missing"),
            () => manager.AttachLocalController("missing"),
            () => manager.OpenRuntimeChannel("missing"),
            () => manager.CloseRuntimeChannel("missing"),
            () => manager.ConnectLocalController("missing"),
            () => manager.DisconnectController("missing"),
            () => manager.ExecuteControllerCommand("missing", "Axis.MoveAbsoluteEx", "{}"),
            () => manager.StopControllerAxis("missing", 7),
            () => manager.DisposeController("missing"),
            () => new YkDiagnosticSession(manager, "missing")
        ];
        Assert.All(operations, operation => Assert.Throws<KeyNotFoundException>(operation));
        Assert.Empty(controller.Calls);
        Assert.Empty(controller.Executions);
    }

    [Fact]
    public void RegisterController_RejectsDuplicateIdentityIgnoringCase()
    {
        var manager = new HardwareManager();
        var original = new FakeController("controller-A");
        manager.RegisterController(original);

        Assert.Throws<InvalidOperationException>(() => manager.RegisterController(new FakeController("CONTROLLER-a")));
        Assert.Same(original, Assert.Single(manager.Controllers));
    }

    [Fact]
    public void Session_PropagatesOriginalControllerExecutionException()
    {
        var manager = new HardwareManager();
        var expected = new InvalidOperationException("设备拒绝运动");
        var controller = new FakeController("selected") { ExecuteError = expected };
        manager.RegisterController(controller);
        using var session = new YkDiagnosticSession(manager, controller.ControllerId);

        Assert.Same(expected, Assert.Throws<InvalidOperationException>(() => session.Execute("Axis.MoveAbsoluteEx", "{}")));
    }

    [Fact]
    public void Session_LifecycleAndStopOnlyAffectSelectedController()
    {
        var manager = new HardwareManager();
        var first = new FakeController("first");
        var selected = new FakeController("selected");
        manager.RegisterController(first);
        manager.RegisterController(selected);
        var session = new YkDiagnosticSession(manager, selected.ControllerId);

        session.AttachLocalController();
        Assert.True(session.IsControllerConnected);
        Assert.False(session.IsConnected);
        session.OpenRuntimeChannel();
        Assert.True(session.IsConnected);
        session.StopAxis(7);
        session.CloseRuntimeChannel();
        Assert.True(session.IsControllerConnected);
        Assert.False(session.IsConnected);
        session.ConnectLocal();
        Assert.True(session.IsConnected);
        session.Disconnect();
        Assert.False(session.IsConnected);
        Assert.False(session.IsControllerConnected);
        session.Dispose();
        session.Dispose();

        Assert.Equal(new[] { "attach", "open", "stop:7", "close", "connect", "disconnect", "dispose" }, selected.Calls);
        Assert.Empty(first.Calls);
        Assert.Null(manager.GetController(selected.ControllerId));
        Assert.Same(first, manager.GetController(first.ControllerId));
        // 会话退出后，管理器仍能继续操作其他控制器。
        manager.ConnectLocalController(first.ControllerId);
        Assert.True(first.IsConnected);
    }

    [Fact]
    public void Session_FailedDisposeKeepsControllerRegisteredAndAllowsRetry()
    {
        var manager = new HardwareManager();
        var expected = new InvalidOperationException("停止确认失败");
        var controller = new FakeController("selected") { DisposeError = expected };
        manager.RegisterController(controller);
        var session = new YkDiagnosticSession(manager, controller.ControllerId);
        session.ConnectLocal();

        Assert.Same(expected, Assert.Throws<InvalidOperationException>(() => session.Dispose()));
        Assert.Same(controller, manager.GetController(controller.ControllerId));
        Assert.True(session.IsConnected);
        controller.DisposeError = null;
        session.Dispose();
        Assert.False(session.IsConnected);
        Assert.False(session.IsControllerConnected);
        Assert.Null(manager.GetController(controller.ControllerId));
        Assert.Equal(2, controller.Calls.Count(call => call == "dispose"));
    }

    [Fact]
    public void Session_StateRefreshDoesNotReplaceFailureAfterControllerRemoval()
    {
        var manager = new HardwareManager();
        var expected = new InvalidOperationException("原始关闭失败");
        var controller = new FakeController("selected");
        manager.RegisterController(controller);
        var session = new YkDiagnosticSession(manager, controller.ControllerId);
        session.ConnectLocal();
        // 模拟操作返回前另一条释放流程已移除控制器，刷新快照不能覆盖原始异常。
        controller.CloseAction = () =>
        {
            manager.DisposeController(controller.ControllerId);
            throw expected;
        };

        Assert.Same(expected, Assert.Throws<InvalidOperationException>(() => session.CloseRuntimeChannel()));
        Assert.False(session.IsConnected);
        Assert.False(session.IsControllerConnected);
    }

    [Fact]
    public async Task Manager_DisposeReleasesAllResourcesAndRetriesOnlyFailures()
    {
        var manager = new HardwareManager();
        var expected = new InvalidOperationException("暂时不能释放");
        var failed = new FakeController("failed") { DisposeError = expected };
        var successful = new FakeController("successful");
        var connection = new FakeConnection();
        manager.RegisterController(failed);
        manager.RegisterController(successful);
        manager.Register(connection);

        var error = await Assert.ThrowsAsync<AggregateException>(() => manager.DisposeAsync().AsTask());
        Assert.Contains(expected, error.InnerExceptions);
        Assert.Equal(new[] { "dispose" }, successful.Calls);
        Assert.Equal(1, connection.DisposeCount);
        Assert.Same(failed, manager.GetController("failed"));
        Assert.Null(manager.GetController("successful"));
        Assert.Same(failed, Assert.Single(manager.Controllers));

        failed.DisposeError = null;
        await manager.DisposeAsync();
        await manager.DisposeAsync();
        Assert.Equal(2, failed.Calls.Count(call => call == "dispose"));
        Assert.Single(successful.Calls);
        Assert.Equal(1, connection.DisposeCount);
    }

    private sealed class FakeController(string controllerId, uint axisCapacity = 8) : IHardwareController
    {
        public string ControllerId => controllerId;
        public bool IsConnected { get; private set; }
        public bool IsControllerConnected { get; private set; }
        public uint AxisCapacity => axisCapacity;
        public IReadOnlyList<YkDiagnosticCommand> Commands { get; } = new List<YkDiagnosticCommand>();
        public List<string> Calls { get; } = [];
        public List<(string Key, string Json)> Executions { get; } = [];
        public string Result { get; set; } = "accepted";
        public Exception? ExecuteError { get; set; }
        public Exception? DisposeError { get; set; }
        public Action? CloseAction { get; set; }

        public void AttachLocalController()
        {
            Calls.Add("attach");
            IsControllerConnected = true;
        }

        public void OpenRuntimeChannel()
        {
            Calls.Add("open");
            IsConnected = true;
        }

        public void CloseRuntimeChannel()
        {
            Calls.Add("close");
            CloseAction?.Invoke();
            IsConnected = false;
        }

        public void ConnectLocal()
        {
            Calls.Add("connect");
            IsConnected = IsControllerConnected = true;
        }

        public void Disconnect()
        {
            Calls.Add("disconnect");
            IsConnected = IsControllerConnected = false;
        }

        public string ExecuteCommand(string key, string json)
        {
            Executions.Add((key, json));
            if (ExecuteError is not null) throw ExecuteError;
            return Result;
        }

        public void StopAxis(uint axisIndex) => Calls.Add($"stop:{axisIndex}");

        public void Dispose()
        {
            Calls.Add("dispose");
            if (DisposeError is not null) throw DisposeError;
            IsConnected = IsControllerConnected = false;
        }
    }

    private sealed class FakeConnection() : HardwareConnectionBase("connection", HardwareConnectionType.Custom)
    {
        public int DisposeCount { get; private set; }
        public override Task ConnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public override Task DisconnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public override Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public override ValueTask DisposeAsync()
        {
            DisposeCount++;
            return ValueTask.CompletedTask;
        }
    }
}

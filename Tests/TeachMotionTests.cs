using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using BasicConfig.Services;
using BasicConfig.ViewModels;
using Hardware.Models;
using Motion.Abstractions;
using Motion.Models;
using Motion.Services;
using RunTimeData.Models;
using RunTimeData.Services;
using Pages.ViewModels;
using Pages.Views;

namespace Tests;

public sealed class TeachMotionTests
{
    [Fact]
    public async Task TeachMotion_UsesAbsolutePositionAndChecksRuntimeIdentity()
    {
        await using var manager = new MotionControlManager(new SimulationMotionController(axes:
            [new() { AxisId = "X", AxisNo = 2, ControllerId = "Test", Position = 17, IsEnabled = true, IsHomed = true }]), new RuntimeDataStore());
        await manager.ConnectAsync();
        var motion = new TeachMotionControl(manager);
        var axis = new TeachAxis("X", 2, "Test");
        var request = new AxisManualMotionRequest("X", AxisManualMotionMode.Absolute, -5m, Motion: new AxisMotionParameters { Velocity = 12 });

        Assert.False((await motion.MoveAsync(axis with { AxisNo = 3 }, request, TimeSpan.FromSeconds(1), CancellationToken.None)).Success);
        Assert.Equal(17, manager.RuntimeDataStore.Current.Axes[0].Position);
        Assert.False((await motion.MoveAsync(axis, request with { Mode = AxisManualMotionMode.Relative }, TimeSpan.FromSeconds(1), CancellationToken.None)).Success);
        Assert.Equal(17, manager.RuntimeDataStore.Current.Axes[0].Position);

        Assert.True((await motion.MoveAsync(axis, request, TimeSpan.FromSeconds(1), CancellationToken.None)).Success);
        Assert.Equal(-5m, manager.RuntimeDataStore.Current.Axes[0].Position);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PendingMove_StopsTheOwnedAxisOnTimeoutOrCancellation(bool cancel)
    {
        var controller = new PendingAxisController();
        await using var manager = new MotionControlManager(controller, new RuntimeDataStore());
        await manager.ConnectAsync();
        using var cancellation = new CancellationTokenSource();
        var motion = new TeachMotionControl(manager);
        var request = new AxisManualMotionRequest("X", AxisManualMotionMode.Absolute, 9, Motion: new() { Velocity = 5, Deceleration = 50 });
        var task = motion.MoveAsync(new TeachAxis("X", 2, "Test"), request,
            cancel ? TimeSpan.FromSeconds(3) : TimeSpan.FromMilliseconds(20), cancellation.Token);
        Assert.Same(request, controller.SentRequest);

        if (cancel)
        {
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        }
        else
        {
            await Assert.ThrowsAsync<TimeoutException>(() => task);
        }

        Assert.Equal("X", controller.StoppedAxis);
        Assert.False(manager.RuntimeDataStore.Current.Axes[0].IsMoving);
    }

    [Fact]
    public async Task MainEditor_CapturesActualPositionAndRejectsStaleOrInvalidSettings()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"teach-{Guid.NewGuid():N}");
        try
        {
            new AxisConfigService(directory).Save([new() { AxisNo = 2, AxisName = "X", ControllerId = "Test" }]);
            var service = new TeachPointConfigService(Path.Combine(directory, TeachPointConfigService.FileName));
            service.EnsureCreated();
            await StaTestRunner.RunAsync(() =>
            {
                var store = new RuntimeDataStore();
                var manager = new MotionControlManager(new SimulationMotionController(axes: [InitialAxis()]), store);
                var session = new MotionControlSessionViewModel(manager, new FakeUserService(), null);
                var editor = new TeachPointConfigViewModel(configPath: service.ConfigPath);
                using var vm = new TeachControlViewModel(session, () => true, editor);
                try
                {
                    vm.SetActive(true);
                    Assert.True(manager.ConnectAsync().IsCompletedSuccessfully);
                    var view = new TeachControlView { DataContext = vm };
                    view.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative)
                    });
                    view.Measure(new Size(980, 650));
                    view.Arrange(new Rect(0, 0, 980, 650));
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var dock = Assert.IsType<DockPanel>(view.Content);
                    var editorView = Assert.Single(dock.Children.OfType<BasicConfig.Views.TeachPointConfigView>());
                    Assert.Same(editor, editorView.DataContext);
                    Assert.IsType<DataGrid>(editorView.FindName("TeachPointsGrid"));

                    editor.AddCommand.Execute(null);
                    var draft = Assert.IsType<TeachPointDraft>(editor.Draft);
                    draft.Axis = Assert.Single(editor.Axes);
                    Assert.True(vm.CaptureCommand.CanExecute(null));
                    Assert.True(vm.CaptureCommand.ExecuteAsync(null).IsCompletedSuccessfully);
                    Assert.Equal(17m, decimal.Parse(draft.Position, CultureInfo.CurrentCulture));
                    Assert.Empty(service.LoadExisting());
                    draft.Name = "上料位";
                    draft.Velocity = "invalid";
                    editor.SaveCommand.Execute(null);
                    Assert.Same(draft, editor.Draft);
                    Assert.Empty(service.LoadExisting());

                    draft.Position = "-5";
                    draft.Velocity = "12";
                    editor.SaveCommand.Execute(null);
                    Assert.Equal(-5, Assert.Single(service.LoadExisting()).Position);
                    Assert.True(vm.MoveCommand.CanExecute(null));
                    File.AppendAllText(service.ConfigPath, Environment.NewLine);
                    Assert.True(vm.MoveCommand.ExecuteAsync(null).IsCompletedSuccessfully);
                    Assert.Equal(17, store.Current.Axes[0].Position);
                    Assert.Contains("重新加载", vm.Status);
                    editor.LoadCommand.Execute(null);
                    Assert.True(vm.RefreshReadbackAsync().IsCompletedSuccessfully);
                    Assert.True(vm.MoveCommand.ExecuteAsync(null).IsCompletedSuccessfully);
                    Assert.Equal(-5, store.Current.Axes[0].Position);

                    var toolEditor = new TeachPointConfigViewModel(canChooseFile: true, configPath: service.ConfigPath);
                    toolEditor.LoadOnEntry();
                    toolEditor.EditCommand.Execute(null);
                    editor.EditCommand.Execute(null);
                    toolEditor.Draft!.Name = "Tool 保存的位置";
                    toolEditor.SaveCommand.Execute(null);
                    editor.Draft!.Position = "8";
                    editor.SaveCommand.Execute(null);
                    Assert.Contains("文件已变更", editor.Status);
                    Assert.NotNull(editor.Draft);
                    Assert.Equal("Tool 保存的位置", Assert.Single(service.LoadExisting()).Name);
                }
                finally
                {
                    Assert.True(session.ShutdownAsync().IsCompletedSuccessfully);
                }
            });
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private static AxisRuntimeState InitialAxis() => new()
    {
        AxisId = "X", AxisNo = 2, ControllerId = "Test", Position = 17, IsEnabled = true, IsHomed = true, IsMotionDone = true
    };

    private sealed class PendingAxisController : MotionControllerBase
    {
        private AxisRuntimeState _axis = InitialAxis();
        public AxisManualMotionRequest? SentRequest { get; private set; }
        public string? StoppedAxis { get; private set; }
        public override string ControllerName => "Test";
        public override MotionConnectionState ConnectionState => MotionConnectionState.Connected;
        protected override bool EmergencyStopActive => false;
        protected override Task<MotionOperationResult> ConnectCoreAsync(CancellationToken token) => Accepted();
        protected override Task<MotionOperationResult> DisconnectCoreAsync(CancellationToken token) => Accepted();
        protected override Task<MotionOperationResult> EnableAxisCoreAsync(string axis, bool enabled, CancellationToken token) => throw new NotSupportedException();
        protected override Task<MotionOperationResult> HomeCoreAsync(string axis, CancellationToken token) => throw new NotSupportedException();
        protected override Task<MotionOperationResult> MoveAbsoluteCoreAsync(string axis, decimal position, decimal velocity, CancellationToken token) => throw new NotSupportedException();
        protected override Task<MotionOperationResult> MoveRelativeCoreAsync(string axis, decimal distance, decimal velocity, CancellationToken token) => throw new NotSupportedException();
        protected override Task<MotionOperationResult> EmergencyStopCoreAsync(CancellationToken token) => throw new NotSupportedException();
        protected override ValueTask DisposeResourcesCoreAsync() => ValueTask.CompletedTask;

        protected override Task<MotionOperationResult> ExecuteAxisMotionCoreAsync(AxisManualMotionRequest request, CancellationToken token)
        {
            SentRequest = request;
            _axis = _axis with { IsMoving = true, IsMotionDone = false, CommandPosition = request.Position };
            return Accepted();
        }

        protected override Task<MotionOperationResult> StopCoreAsync(string axis, CancellationToken token)
        {
            StoppedAxis = axis;
            _axis = _axis with { IsMoving = false, IsMotionDone = true };
            return Accepted();
        }

        protected override Task<MotionRuntimeSnapshot> ReadSnapshotCoreAsync(CancellationToken token) =>
            Task.FromResult(new MotionRuntimeSnapshot { ConnectionState = ConnectionState, Axes = [_axis] });

        private static Task<MotionOperationResult> Accepted() => Task.FromResult(MotionOperationResult.Ok("Accepted"));
    }
}

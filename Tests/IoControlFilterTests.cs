using BasicConfig.Models;
using Motion.Services;
using Pages.ViewModels;
using RunTimeData.Services;

namespace Tests;

public sealed class IoControlFilterTests
{
    [Fact]
    public async Task Search_IgnoresGroupAndClearRestoresGroupWithoutWritingHiddenOutputs()
    {
        using var config = new IoControlConfigFixture();
        config.Service.SaveInputs([
            new() { Id = "DI0", Name = "Start", Group = "A", Tube = "1-DI0" },
            new() { Id = "DI1", Name = "Door", Description = "安全门", Group = "B", Tube = "1-DI1" }
        ]);
        config.Service.SaveOutputs([
            new() { Id = "DO0", Name = "StartLight", Group = "A" },
            new() { Id = "DO1", Name = "AlarmLight", Description = "报警灯", Group = "B" }
        ]);
        var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), new FakeUserService(), null);
        try
        {
            using var vm = new IoControlViewModel(session, config.Service);
            Assert.Equal(3, vm.Groups.Count);
            vm.SelectedGroup = vm.Groups.Single(group => group.Value == "A");
            Assert.Equal("DI0", Assert.Single(vm.Inputs).PointId);
            Assert.Equal("DO0", Assert.Single(vm.Outputs).PointId);
            await vm.ConnectCommand.ExecuteAsync(null);
            var hidden = vm.Outputs[0];
            vm.SearchText = "  aLaRm  ";
            Assert.Empty(vm.Inputs); Assert.Equal("DO1", Assert.Single(vm.Outputs).PointId);
            Assert.Equal("A", vm.SelectedGroup.Value);
            Assert.False(vm.ToggleOutputCommand.CanExecute(hidden));
            await vm.ToggleOutputCommand.ExecuteAsync(hidden);
            Assert.False(session.Snapshot.DigitalIo.Points.Single(point => point.PointId == "DO0").Value);
            await vm.ToggleOutputCommand.ExecuteAsync(vm.Outputs[0]);
            Assert.True(Assert.Single(vm.Outputs).Value);
            Assert.Equal("  aLaRm  ", vm.SearchText); Assert.Equal("A", vm.SelectedGroup.Value);
            vm.SearchText = "1-DI1"; Assert.Equal("DI1", Assert.Single(vm.Inputs).PointId);
            vm.SearchText = "安全"; Assert.Equal("DI1", Assert.Single(vm.Inputs).PointId);
            vm.SearchText = "B"; Assert.Single(vm.Inputs); Assert.Single(vm.Outputs);
            vm.SearchText = "DO1"; Assert.Equal("DO1", Assert.Single(vm.Outputs).PointId);
            vm.SearchText = "not-found";
            Assert.False(vm.HasInputs); Assert.False(vm.HasOutputs);
            Assert.Null(vm.SelectedOutput); Assert.False(vm.SetOutputOnCommand.CanExecute(null));
            vm.ClearSearchCommand.Execute(null);
            Assert.Equal("DI0", Assert.Single(vm.Inputs).PointId);
            Assert.Equal("DO0", Assert.Single(vm.Outputs).PointId);
            vm.SearchText = "DI0";
            vm.SelectedGroup = vm.Groups.Single(group => group.Value == "B");
            Assert.Equal("DI0", Assert.Single(vm.Inputs).PointId);
            vm.ClearSearchCommand.Execute(null);
            Assert.Equal("DI1", Assert.Single(vm.Inputs).PointId);
            Assert.Equal("DO1", Assert.Single(vm.Outputs).PointId);
        }
        finally { await session.ShutdownAsync(); }
    }

    [Fact]
    public async Task Refresh_RebuildsGroupsAndResetsRemovedGroupWithoutLosingSearch()
    {
        using var config = new IoControlConfigFixture();
        config.Service.SaveInputs([new() { Id = "DI0", Name = "Input", Group = "A" }]);
        config.Service.SaveOutputs([new() { Id = "DO0", Name = "Output", Group = "A" }]);
        var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), new FakeUserService(), null);
        try
        {
            using var vm = new IoControlViewModel(session, config.Service);
            vm.SelectedGroup = vm.Groups.Single(group => group.Value == "A");
            vm.SearchText = "Input";
            config.Service.SaveInputs([new() { Id = "DI0", Name = "Input", Group = "" }]);
            config.Service.SaveOutputs([]);
            await vm.RefreshCommand.ExecuteAsync(null);
            Assert.Null(vm.SelectedGroup.Value);
            Assert.Equal("Input", vm.SearchText);
            Assert.Single(vm.Inputs); Assert.Empty(vm.Outputs);
            Assert.Contains(vm.Groups, group => group.Value == "");
        }
        finally { await session.ShutdownAsync(); }
    }
    [Fact]
    public async Task FilterControls_BindGroupAndGlobalSearchAtNarrowWidth()
    {
        await StaTestRunner.RunAsync(() =>
        {
            using var config = new IoControlConfigFixture();
            config.Service.SaveInputs([
                new() { Id = "DI0", Name = "Start", Group = "A" },
                new() { Id = "DI1", Name = "Door", Group = "B" }
            ]);
            config.Service.SaveOutputs([new() { Id = "DO0", Name = "Light", Group = "A" }]);
            var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), new FakeUserService(), null);
            using var vm = new IoControlViewModel(session, config.Service);
            var view = new Pages.Views.IoControlView { DataContext = vm };
            var window = new System.Windows.Window { Content = view, Width = 720, Height = 560, Opacity = 0, ShowInTaskbar = false };
            window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative) });
            window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/Language;component/Resources/Strings.zh-CN.xaml", UriKind.Relative) });
            Exception? error = null;
            window.Loaded += (_, _) =>
            {
                try
                {
                    var group = (System.Windows.Controls.ComboBox)view.FindName("IoGroupSelector");
                    var search = (System.Windows.Controls.TextBox)view.FindName("IoSearchBox");
                    group.SelectedItem = vm.Groups.Single(item => item.Value == "A");
                    group.GetBindingExpression(System.Windows.Controls.Primitives.Selector.SelectedItemProperty)!.UpdateSource();
                    group.IsDropDownOpen = true; window.UpdateLayout(); Assert.True(group.IsDropDownOpen);
                    group.IsDropDownOpen = false;
                    Assert.Contains(VisualChildren(group).OfType<System.Windows.Controls.TextBlock>(), block => block.Text == "A");
                    search.Text = "door";
                    search.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)!.UpdateSource();
                    window.UpdateLayout();
                    var grids = VisualChildren(view).OfType<System.Windows.Controls.DataGrid>().ToArray();
                    Assert.Equal(2, grids.Length); Assert.Single(grids[0].Items.Cast<object>()); Assert.Empty(grids[1].Items.Cast<object>());
                    Assert.Equal("DI1", Assert.Single(vm.Inputs).PointId);
                    Assert.Equal("A", vm.SelectedGroup.Value);
                    vm.ClearSearchCommand.Execute(null); window.UpdateLayout();
                    Assert.Equal(string.Empty, search.Text); Assert.Single(grids[1].Items.Cast<object>());
                    Assert.True(search.ActualWidth > 0); Assert.True(grids[0].ActualHeight > 0);
                    vm.SearchText = "missing"; window.UpdateLayout();
                    Assert.Contains(VisualChildren(view).OfType<System.Windows.Controls.TextBlock>(), block => block.Text == vm.InputEmptyMessage && block.IsVisible);
                }
                catch (Exception exception) { error = exception; }
                finally { window.Close(); }
            };
            window.ShowDialog();
            session.DetachNotifications(); Assert.True(session.ShutdownAsync().IsCompletedSuccessfully);
            if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        });
    }

    private static IEnumerable<System.Windows.DependencyObject> VisualChildren(System.Windows.DependencyObject parent)
    {
        yield return parent;
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            foreach (var child in VisualChildren(System.Windows.Media.VisualTreeHelper.GetChild(parent, i))) yield return child;
    }

}

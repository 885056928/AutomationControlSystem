using Main.ViewModels;
using Pages.Views;

namespace Tests;

public sealed class MotionControlPageTests
{
    [Fact]
    public async Task Pages_InstantiateAndShareMainSession()
    {
        await StaTestRunner.RunAsync(() =>
        {
            using var main = new MainViewModel("operator", new FakeUserService());
            var axis = new AxisControlView { DataContext = main.AxisControl };
            var io = new IoControlView { DataContext = main.IoControl };
            Assert.Same(main.AxisControl.Session, main.IoControl.Session);
            Assert.False(main.AxisControl.Session.IsConnected);
            foreach (var view in new System.Windows.Controls.UserControl[] { axis, io })
            {
                view.Measure(new System.Windows.Size(720, 480));
                view.Arrange(new System.Windows.Rect(0, 0, 720, 480));
                view.UpdateLayout();
                Assert.Equal(720, view.ActualWidth);
                var layout = Assert.IsType<System.Windows.Controls.Grid>(view.Content);
                Assert.Equal(3, layout.RowDefinitions.Count);
                if (view is AxisControlView)
                {
                    // 页头和底栏独立于滚动内容；左右结构与右侧三区位于控制台内部。
                    var body = Assert.IsType<System.Windows.Controls.Grid>(view.FindName("AxisBody"));
                    Assert.Equal(3, body.ColumnDefinitions.Count);
                    var workspace = Assert.IsType<System.Windows.Controls.Grid>(view.FindName("AxisWorkspace"));
                    Assert.Equal(3, workspace.RowDefinitions.Count);
                    Assert.Equal(5, Assert.IsType<System.Windows.Controls.TabControl>(view.FindName("AxisMotionTabs")).Items.Count);
                }
                else
                {
                    var controls = Assert.Single(layout.Children.OfType<System.Windows.Controls.Grid>());
                    Assert.Equal(1, System.Windows.Controls.Grid.GetRow(controls));
                }
                if (view is AxisControlView)
                    Assert.Same(view.FindName("AxisViewport"), Assert.Single(layout.Children.OfType<System.Windows.Controls.ContentControl>()));
                else
                    Assert.Empty(layout.Children.OfType<System.Windows.Controls.ContentControl>());
            }
        });
    }
}

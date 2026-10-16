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
                Assert.Equal(view is IoControlView ? 3 : 2, layout.RowDefinitions.Count);
                var controls = Assert.Single(layout.Children.OfType<System.Windows.Controls.Grid>());
                Assert.Equal(view is IoControlView ? 1 : 0, System.Windows.Controls.Grid.GetRow(controls));
                Assert.Empty(layout.Children.OfType<System.Windows.Controls.ContentControl>());
            }
        });
    }
}

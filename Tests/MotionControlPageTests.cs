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
            }
        });
    }
}

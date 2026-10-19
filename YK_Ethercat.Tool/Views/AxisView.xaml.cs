using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using YK_Ethercat.Tool.ViewModels;

namespace YK_Ethercat.Tool.Views
{
    /// <summary>
    /// AxisView.xaml 的交互逻辑
    /// </summary>
    public partial class AxisView : UserControl
    {
        public AxisView()
        {
            InitializeComponent();
            Loaded += OnPageLoaded;
            Unloaded += OnPageUnloaded;
        }

        /// <summary>视图加载与卸载只通知模型控制自动读取，不在视图中访问控制器。</summary>
        private void OnPageLoaded(object sender, RoutedEventArgs args)
        {
            if (DataContext is AxisViewModel viewModel) viewModel.SetPageActive(true);
        }

        private void OnPageUnloaded(object sender, RoutedEventArgs args)
        {
            if (DataContext is AxisViewModel viewModel) viewModel.SetPageActive(false);
        }

        /// <summary>只转发编辑焦点，模型在输入数字时暂停轮询，点击运动按钮后恢复正常调度。</summary>
        private void OnMotionEditorFocusChanged(object sender, KeyboardFocusChangedEventArgs args)
        {
            if (DataContext is AxisViewModel viewModel) viewModel.SetMotionEditorFocused(args.NewFocus is TextBox);
        }

        /// <summary>选择事件只转发命令并等待其完成；异步异常由命令统一报告，页面不直接访问硬件。</summary>
        private async void OnAxisSelectionChanged(object sender, SelectionChangedEventArgs args)
        {
            if (sender is ComboBox { SelectedItem: string axis } && DataContext is AxisViewModel viewModel)
            {
                await viewModel.SelectAxisCommand.ExecuteAsync(axis);
            }
        }

        /// <summary>确认区出现后等待布局完成，将焦点放在取消，避免连续按键误下发运动。</summary>
        private void OnConfirmationVisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
        {
            if (args.NewValue is not true) return;
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(FocusCancellation));
        }

        private void FocusCancellation()
        {
            if (!IsLoaded || !AxisConfirmationPanel.IsVisible) return;
            AxisCancelButton.BringIntoView();
            AxisCancelButton.Focus();
        }
    }
}

using System.Windows.Controls;

namespace YK_Ethercat.Tool.Views;

/// <summary>页面只负责布局和绑定，PDO/SDO 调用由模型交给 Hardware 会话执行。</summary>
public partial class PdoSdoView : UserControl
{
    public PdoSdoView()
    {
        InitializeComponent();
    }
}

# AutomationControlSystem
设备控制系统

## 程序图标

Main 主程序使用蓝色设备控制面板、状态指示灯与齿轮图标，图标源文件位于 `Main/Assets/AppIcon.png`，Windows 图标位于 `Main/Assets/AppIcon.ico`。ICO 包含 16、24、32、48、64、128、256 像素尺寸，编译时通过 `ApplicationIcon` 嵌入主程序。

## 主界面页面容器

主界面移除页面容器上方的一级菜单标题、页面标题及说明文字，内容页直接占用上方释放的空间。左侧一级菜单、底部二级菜单与右侧操作区保留原有布局。

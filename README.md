# AutomationControlSystem
设备控制系统

## 程序图标

Main 主程序使用蓝色设备控制面板、状态指示灯与齿轮图标，图标源文件位于 `Main/Assets/AppIcon.png`，Windows 图标位于 `Main/Assets/AppIcon.ico`。ICO 包含 16、24、32、48、64、128、256 像素尺寸，编译时通过 `ApplicationIcon` 嵌入主程序。

## 主界面页面容器

主界面移除页面容器上方的一级菜单标题、页面标题及说明文字，内容页直接占用上方释放的空间。左侧一级菜单、底部二级菜单与右侧操作区保留原有布局。

## 主界面编号显示

批次编号、晶圆编号和编带编号采用只读输入框显示，不能编辑；高度与当前配方下拉框统一为 36，标签列共享宽度，四个显示框保持等宽对齐。

## 设备配置追溯编号

BasicConfig 在 `Config/Machine/SystemConfig.json` 的 `parameters` 集合中保存 `BatchNumber`（批次编号）、`WaferNumber`（晶圆编号）和 `TapeNumber`（编带编号），默认空字符串。旧文件加载时只补齐缺失字段，保留已有值。设备参数的设备信息页可编辑这三个编号，保存成功后同步运行参数与主界面；取消不保存。软件启动及参数路径切换后，从设备配置恢复编号。

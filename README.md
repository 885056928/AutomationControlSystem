# AutomationControlSystem
设备控制系统

## 程序图标

Main 主程序使用蓝色设备控制面板、状态指示灯与齿轮图标，图标源文件位于 `Main/Assets/AppIcon.png`，Windows 图标位于 `Main/Assets/AppIcon.ico`。ICO 包含 16、24、32、48、64、128、256 像素尺寸，编译时通过 `ApplicationIcon` 嵌入主程序。

## 主界面页面容器

主界面移除页面容器上方的一级菜单标题、页面标题及说明文字，内容页直接占用上方释放的空间。左侧一级菜单、底部二级菜单与右侧操作区保留原有布局。

## 主界面编号显示

批次编号、晶圆编号和编带编号采用只读输入框显示，不能编辑；高度与当前配方下拉框统一为 36，标签列共享宽度，四个显示框保持等宽对齐，正常显示时行间距统一为 8；没有配方提示时不占用额外空行，切换失败等提示仍正常显示。

## 设备配置追溯编号

BasicConfig 在 `Config/Machine/SystemConfig.json` 的 `parameters` 集合中保存 `BatchNumber`（批次编号）、`WaferNumber`（晶圆编号）和 `TapeNumber`（编带编号），默认空字符串。旧文件加载时只补齐缺失字段，保留已有值。设备参数的设备信息页可编辑这三个编号，保存成功后同步运行参数与主界面；取消不保存。软件启动及参数路径切换后，从设备配置恢复编号。

## 主界面齿轮入口与批次窗口

当前配方、批次编号、晶圆编号和编带编号后增加齿轮按钮。配方入口打开配方参数，晶圆/编带入口打开设备信息并定位对应编辑框。批次入口打开批次管理窗口，显示当前编号并支持新建；新建沿用设备参数编辑权限，保存后更新 BasicConfig 与主界面，已有编号禁止直接覆盖。批次窗口采用圆角边框与自定义可拖动标题栏，仅保留新建批次和关闭按钮；已删除结束批次按钮及相关说明。

## 批次窗口项目归属

批次窗口 XAML、后台代码和 ViewModel 已迁入 `Windows` 项目（`Views` 与 `ViewModels` 目录）。Main 仅保留窗口入口和保存后的显示刷新；批次权限与保存行为不变。

## IO 本地配置

`IoPointConfiguration` 包含 `ID`、`Name`、`Description`、`Group`、`Tube`、`Reverse`、`IsEnable` 七个 JSON 字段。输入文件为 `Config/Machine/InputConfig.json`，输出文件为 `Config/Machine/OutputConfig.json`，均使用点位数组；两个标记使用 JSON 布尔值。`IoConfigService` 提供分别加载/保存方法，复用现有原子 JSON 保存机制。Main 启动时创建缺失文件，已有文件及构建时的现场配置不被默认值覆盖。

`Main/Config/Machine/InputConfig.json` 已导入用户提供的 160 个输入点位（`I0000.00` 至 `I0004.31`），保留编号、名称、描述、分组、线标和预留点位，将反向、启用标记转换为 JSON 布尔值。`Main/Config/Machine/OutputConfig.json` 已导入用户提供的 128 个输出点位（`Q0000.00` 至 `Q0003.31`），同样保留七个字段和预留点位；配置方向由文件区分。开发环境的 Main Debug 运行目录同步了输入、输出数据，Tool 选择该目录后点击加载即可查看。

## 轴本地配置

`AxisConfiguration` 包含 `AxisNo`（整数）、`AxisName`、`Description`、`Group`、`Type` 五个 JSON 字段，配置列表保存在程序目录 `Config/Machine/AxisConfig.json`。默认示例为轴 0、X、X方向移动轴、Main、EtelAxis。`AxisConfigService.Load/Save` 复用现有 JSON 持久化机制；Main 启动时仅创建缺失文件，已有或损坏的文件不被默认配置覆盖，构建和发布也不覆盖现场文件。轴类型保留字符串，目前作为参数保存，不自动创建或连接驱动。

## 现场轴清单

`Main/Config/Machine/AxisConfig.json` 已导入 XML 中的 35 个现场轴（编号 0–34），替换默认 X 轴示例。`AxisNo`、`AxisName`、`Description`、`Group` 对应 XML 的 BasicInfo 字段，`Type` 取 Axis.Instance 中的类名，均为 `AxisYK_Ethercat`。保留原顺序和原始描述文本，Main Debug 运行目录同步相同数据；Tool 轴配置页点击加载即可查看。当前模型仅保存上述五个字段，附件中的硬件、行程和其他运动参数未导入。

## 优易控硬件底层项目

新增 `YK_Ethercat` 类库，依赖方向为 `Motion → Hardware → YK_Ethercat → 优易控官方 SDK`。SDK 默认从 `D:\YouKong\ProCon` 引用，可通过 MSBuild 的 `YouKongSdkDirectory` 覆盖；托管接口及对应位数的原生库复制到构建/发布输出，其他开发机和 CI 也须安装 SDK。现已提供分类底层封装，尚未实现 Motion 真机控制器适配，Main 继续使用仿真。构建、部署与资料位置见 [YK_Ethercat/README.md](YK_Ethercat/README.md)。

## 优易控接口源码

`YK_Ethercat/Vendor/Source/YKCat2.cs` 已从 `D:\YouKong\ProCon\lib\include\YKCat2.cs` 原样导入并参与编译，保留官方命名空间、注释及 P/Invoke 签名。项目不再引用或部署 `YKCat2.Net.dll`，避免重复类型；NoSys 托管接口及原生 SDK 库保持不变。此变更不连接设备。

## 优易控分类封装

`YK_Ethercat` 增加 `YkClient` 及 `Axis`、`Io`、`System`、`Pdo`、`Sdo` 五类底层入口，统一管理本地/远程连接和 SDK 返回码。支持轴参数与单轴运动、数字/模拟 IO、Runtime 系统及总线参数、PDO 16 位字数组读写和 SDO 命令队列；具体范围和调用示例见 [YK_Ethercat/README.md](YK_Ethercat/README.md)。失败抛出包含原始返回码的 `YkException`；不自动轮询、重试、复位或连接设备。Main 继续使用仿真，Motion 真机适配及真实设备验证尚未完成。

## 优易控项目文件分类

`YK_Ethercat` 按 `Core`、`Axis`、`IO`、`System`、`PDO`、`SDO` 分类封装代码，官方源码移至 `Vendor/Source/YKCat2.cs`。外部 DLL 在项目中按 `Vendor/Managed` 与 `Vendor/Native/x64`（或 x86）显示，实际 SDK 路径不变，构建和发布输出保持根目录加载方式；公共 API 不变。

## 硬件依赖层级

项目依赖调整为 `Motion → Hardware → YK_Ethercat → 优易控 SDK`：Hardware 直接引用 YK_Ethercat，Motion 保留 Hardware 引用并移除 YK_Ethercat 直接引用。功能接口和默认仿真行为不变。

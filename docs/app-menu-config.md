# Main / Tool 菜单配置

两个程序共用 Common.Models.AppMenuItem、AppMenuConfig 和 Common.Services.AppMenuConfigService。各自读取程序目录下的 `Config/App/AppMenuConfig.json`，不是让两个程序共用同一个物理文件。缺失时分别生成现有默认菜单；已存在文件不会被默认值覆盖，修改后重启生效。使用现有 JsonFileStore 原子保存，不引入其他持久化机制。

| 字段 | 用途 |
|---|---|
| title | 显示标题；Main 允许既有语言资源键或自定义文字 |
| name | 稳定路由名称，不随显示标题变化 |
| isVisible | 是否显示，默认 true |
| remark | 备注/说明；Main 支持语言资源键，菜单中显示并提供提示 |
| iconData | 可选 WPF 几何图标，缺省为空 |
| children | 子菜单列表，缺省为空；Main 二级菜单使用，Tool 平面菜单为空 |

```json
{
  "menus": [
    {
      "title": "自定义首页",
      "name": "Home",
      "isVisible": true,
      "remark": "产品与设备信息",
      "children": [
        { "title": "产品信息", "name": "ProductInfo", "isVisible": true, "remark": "查看当前产品", "children": [] }
      ]
    }
  ]
}
```

Main 默认分组：Home、MotionControl、SystemSettings；默认页面及语言键沿用原代码，由 AppMenuDefaults.CreateMain 定义。Tool 默认页面为 Database（数据库）、MainMenuConfig（Main 菜单配置），由 AppMenuDefaults.CreateTool 定义。

菜单顺序跟随数组顺序；隐藏分组隐藏其全部子菜单，隐藏子菜单仅隐藏对应项。Main 在配置可见性之外继续校验实际用户权限，开发者/管理员功能不能通过修改菜单文件授权；操作入口仍保持原鉴权。过滤后无可用子页面的分组不显示。

名称重复、未知页面、层级不匹配、null 列表或损坏 JSON 明确报错，原文件保留。Main 保持登录页并显示配置加载错误，Tool 报告后停止本次启动。Main 一级/二级展示 ViewModel 仅处理本地化和导航，配置数据均来自公共菜单类。

两个程序的主菜单复用 WpfControlLibrary/Themes/AppMenu.xaml 中的项模板、字号、间距、悬停/选中背景、琥珀指示线和键盘焦点；Main 横向二级菜单使用同一样式的间距变体。Main 保留深浅主题和中英文；Tool 保留原有主题，右侧展示 SQLite 数据库维护页面。

Tool 的旧 BasicParameters / RecipeParameters 菜单及页面已移除，需要将旧菜单替换为 Database；缺少可选字段时使用模型默认值。配置仅定义已有页面，新增实际页面仍须实现对应视图和路由。Tool 启动仅加载菜单，不自动创建参数配置或打开数据库。

using System.Data;

namespace Tool.Models;

/// <summary>SQLite 表字段的结构信息，用于生成编辑器和校验表结构是否变化。</summary>
/// <param name="Name">数据库中的原始字段名称。</param>
/// <param name="DeclaredType">建表声明的类型，允许为空；实际存储类型由 SQLite 决定。</param>
/// <param name="IsNullable">表结构未声明 NOT NULL 时为 true；其他约束仍由数据库校验。</param>
/// <param name="PrimaryKeyOrder">字段在主键中的顺序，从 1 开始；0 表示不属于主键。</param>
/// <param name="DefaultValue">数据库声明的默认值 SQL 表达式；null 表示未声明默认值。</param>
/// <param name="IsGenerated">是否为生成字段；生成字段仅展示，不能直接写入。</param>
public sealed record DatabaseColumn(string Name, string DeclaredType, bool IsNullable,
    int PrimaryKeyOrder, string? DefaultValue, bool IsGenerated);

/// <summary>一次只读结果及其原始行标识，用于精确修改记录和发现外部变更。</summary>
/// <param name="TableName">当前数据表的原始名称。</param>
/// <param name="Columns">读取时的字段结构快照，写入前用于检查结构变更。</param>
/// <param name="Rows">当前页的原始记录，字段使用 object 以兼容 SQLite 混合存储类型。</param>
/// <param name="RowIdColumn">结果中用于保存行标识的内部列名；null 表示未添加内部列。</param>
/// <param name="RowIdExpression">未被用户字段遮蔽的 rowid 别名；null 表示使用主键或没有可用行标识。</param>
/// <param name="Offset">本页查询跳过的记录数量。</param>
/// <param name="HasNext">是否还有下一页记录。</param>
public sealed record DatabaseTablePage(string TableName, IReadOnlyList<DatabaseColumn> Columns,
    DataTable Rows, string? RowIdColumn, string? RowIdExpression, int Offset, bool HasNext)
{
    /// <summary>是否存在行标识或主键以允许尝试修改、删除；实际写入仍须唯一匹配一条记录。</summary>
    public bool CanEdit => RowIdColumn is not null || Columns.Any(column => column.PrimaryKeyOrder > 0);
}

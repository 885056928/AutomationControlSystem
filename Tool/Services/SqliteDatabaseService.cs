using System.Data;
using System.IO;
using Microsoft.Data.Sqlite;
using Tool.Models;

namespace Tool.Services;

/// <summary>仅操作用户选择的已有 SQLite 文件；不初始化业务库、不修改表结构。</summary>
public sealed class SqliteDatabaseService
{
    /// <summary>单页最多显示的记录数，限制一次读取和界面绑定的数据量。</summary>
    public const int PageSize = 200;
    /// <summary>用户选择的已有数据库连接配置；只读写现有文件，不自动创建文件。</summary>
    private readonly string _connectionString;
    /// <summary>当前打开的 SQLite 文件绝对路径。</summary>
    public string DatabasePath { get; }

    public SqliteDatabaseService(string databasePath)
    {
        DatabasePath = Path.GetFullPath(databasePath);
        if (!File.Exists(DatabasePath)) throw new FileNotFoundException("请选择已存在的 SQLite 数据库文件。", DatabasePath);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath, Mode = SqliteOpenMode.ReadWrite, Pooling = false,
            ForeignKeys = true, DefaultTimeout = 5
        }.ToString();
    }

    public IReadOnlyList<string> GetTables()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_schema WHERE type='table' AND name NOT GLOB 'sqlite_*' ORDER BY name;";
        using var reader = command.ExecuteReader();
        var tables = new List<string>();
        while (reader.Read()) tables.Add(reader.GetString(0));
        return tables;
    }

    public DatabaseTablePage ReadPage(string tableName, int offset = 0)
    {
        if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
        using var connection = Open();
        // 元数据与数据在同一读事务内取得，避免读取途中表结构变化导致字段错位。
        using var transaction = connection.BeginTransaction(deferred: true);
        var columns = ReadColumns(connection, tableName, transaction);
        var keys = columns.Where(column => column.PrimaryKeyOrder > 0).OrderBy(column => column.PrimaryKeyOrder).ToList();
        string? rowIdExpression = null;
        string? rowIdColumn = null;
        if (keys.Count == 0)
        {
            // rowid 的三个别名可能被用户列遮蔽，只使用未被遮蔽的别名。
            rowIdExpression = new[] { "rowid", "_rowid_", "oid" }
                .FirstOrDefault(alias => !columns.Any(column => column.Name.Equals(alias, StringComparison.OrdinalIgnoreCase)));
            if (rowIdExpression is not null) rowIdColumn = "__tool_rowid_" + Guid.NewGuid().ToString("N");
        }
        using var command = connection.CreateCommand();command.Transaction = transaction;
        var identity = rowIdExpression is null ? "" : $"{Quote(rowIdExpression)} AS {Quote(rowIdColumn!)}, ";
        var order = keys.Count > 0 ? string.Join(",", keys.Select(column => Quote(column.Name))) : rowIdExpression is null ? "" : Quote(rowIdExpression);
        command.CommandText = $"SELECT {identity}* FROM {Quote(tableName)}{(order.Length == 0 ? "" : " ORDER BY " + order)} LIMIT $limit OFFSET $offset;";
        command.Parameters.AddWithValue("$limit", PageSize + 1);
        command.Parameters.AddWithValue("$offset", offset);
        using var reader = command.ExecuteReader();
        var rows = new DataTable();
        // SQLite 同一列可包含不同存储类型，object 列避免把后续文本强制转换为首行整数。
        for (var index = 0; index < reader.FieldCount; index++) rows.Columns.Add(reader.GetName(index), typeof(object));
        while (reader.Read())
        {
            var values = new object[reader.FieldCount];reader.GetValues(values);rows.Rows.Add(values);
        }
        if (rowIdColumn is not null) rows.Columns[rowIdColumn]!.ExtendedProperties["ToolInternal"] = true;
        var hasNext = rows.Rows.Count > PageSize;
        if (hasNext) rows.Rows.RemoveAt(PageSize);
        return new DatabaseTablePage(tableName, columns, rows, rowIdColumn, rowIdExpression, offset, hasNext);
    }

    public void Insert(DatabaseTablePage page, IReadOnlyDictionary<string, object?> values)
    {
        ValidateValues(page, values);
        using var connection = Open();using var transaction = connection.BeginTransaction();
        EnsureSchema(connection, transaction, page);
        using var command = connection.CreateCommand();command.Transaction = transaction;
        command.CommandText = values.Count == 0 ? $"INSERT INTO {Quote(page.TableName)} DEFAULT VALUES;"
            : $"INSERT INTO {Quote(page.TableName)} ({string.Join(",", values.Keys.Select(Quote))}) VALUES ({string.Join(",", values.Keys.Select((_, index) => "$v" + index))});";
        AddValues(command, values.Values, "$v");
        command.ExecuteNonQuery();transaction.Commit();
    }

    public void Update(DatabaseTablePage page, DataRow original, IReadOnlyDictionary<string, object?> values)
    {
        ValidateValues(page, values);
        if (values.Count == 0) throw new InvalidOperationException("没有可修改字段。");
        Mutate(page, original, values);
    }

    public void Delete(DatabaseTablePage page, DataRow original) => Mutate(page, original, null);

    private void Mutate(DatabaseTablePage page, DataRow original, IReadOnlyDictionary<string, object?>? values)
    {
        if (!page.CanEdit) throw new InvalidOperationException("此表没有可用行标识，只能查看和新增记录。");
        if (!ReferenceEquals(original.Table, page.Rows)) throw new ArgumentException("记录不属于当前页。", nameof(original));
        using var connection = Open();using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();command.Transaction = transaction;
        EnsureSchema(connection, transaction, page);
        var predicates = new List<string>();
        if (page.RowIdColumn is not null)
        {
            predicates.Add($"{Quote(page.RowIdExpression!)} IS $identity");
            command.Parameters.AddWithValue("$identity", original[page.RowIdColumn]);
        }
        // 同时匹配原始值，防止覆盖其他程序刚修改的记录；NULL 使用 IS 比较。
        for (var index = 0; index < page.Columns.Count; index++)
        {
            var column = page.Columns[index];
            predicates.Add($"{Quote(column.Name)} COLLATE BINARY IS $o{index}");
            command.Parameters.AddWithValue("$o" + index, original[column.Name]);
        }
        var where = string.Join(" AND ", predicates);
        command.CommandText = values is null ? $"DELETE FROM {Quote(page.TableName)} WHERE {where};"
            : $"UPDATE {Quote(page.TableName)} SET {string.Join(",", values.Keys.Select((name, index) => Quote(name) + "=$v" + index))} WHERE {where};";
        if (values is not null) AddValues(command, values.Values, "$v");
        var affected = command.ExecuteNonQuery();
        // nullable 复合主键也可能有重复行；不是恰好一行时由事务回滚，避免误改多行。
        if (affected != 1) throw new InvalidOperationException("记录已变更或无法唯一定位，请取消编辑后刷新。操作未保存。");
        transaction.Commit();
    }

    private static void EnsureSchema(SqliteConnection connection, SqliteTransaction transaction, DatabaseTablePage page)
    {
        if (!ReadColumns(connection, page.TableName, transaction).SequenceEqual(page.Columns))
            throw new InvalidOperationException("表结构已变更，请取消操作后刷新。操作未保存。");
    }
    private static void ValidateValues(DatabaseTablePage page, IReadOnlyDictionary<string, object?> values)
    {
        if (values.Keys.Any(name => !page.Columns.Any(column => column.Name == name && !column.IsGenerated)))
            throw new ArgumentException("写入包含未知字段或生成字段。", nameof(values));
    }
    private static void AddValues(SqliteCommand command, IEnumerable<object?> values, string prefix)
    {
        var index = 0;
        foreach (var value in values) command.Parameters.AddWithValue(prefix + index++, value ?? DBNull.Value);
    }
    private static List<DatabaseColumn> ReadColumns(SqliteConnection connection, string tableName, SqliteTransaction? transaction = null)
    {
        using var exists = connection.CreateCommand();exists.Transaction = transaction;exists.CommandText = "SELECT COUNT(*) FROM sqlite_schema WHERE type='table' AND name=$name AND name NOT GLOB 'sqlite_*';";
        exists.Parameters.AddWithValue("$name", tableName);
        if (Convert.ToInt64(exists.ExecuteScalar()) != 1) throw new InvalidOperationException("数据表不存在，请刷新数据库。");
        using var command = connection.CreateCommand();command.Transaction = transaction;command.CommandText = $"PRAGMA table_xinfo({Quote(tableName)});";
        using var reader = command.ExecuteReader();var columns = new List<DatabaseColumn>();
        while (reader.Read())
        {
            // hidden=1 是虚拟表隐藏字段，SELECT * 不包含它；2/3 是只读生成字段。
            if (reader.GetInt32(6) == 1) continue;
            columns.Add(new DatabaseColumn(reader.GetString(1), reader.GetString(2), reader.GetInt32(3) == 0,
                reader.GetInt32(5), reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetInt32(6) is 2 or 3));
        }
        return columns;
    }
    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        try { connection.Open(); return connection; }
        catch { connection.Dispose(); throw; }
    }
    private static string Quote(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";
}

using System.Data;
using System.IO;
using Microsoft.Data.Sqlite;
using Tool.Services;

namespace Tests;

public sealed class SqliteDatabaseServiceTests
{
    [Fact]
    public void Crud_QuotesIdentifiersAndValuesAndRejectsStaleRows()
    {
        WithDatabase(path =>
        {
            Execute(path, "CREATE TABLE \"odd table\" (id INTEGER PRIMARY KEY, \"display name\" TEXT NOT NULL, value BLOB, note TEXT);");
            var service = new SqliteDatabaseService(path);
            Assert.Equal(new[] { "odd table" }, service.GetTables());
            var page = service.ReadPage("odd table");
            service.Insert(page, new Dictionary<string, object?> { ["display name"] = "O'Reilly; DROP TABLE Users;", ["value"] = new byte[] { 0, 255 }, ["note"] = null });
            page = service.ReadPage("odd table");
            Assert.Single(page.Rows.Rows.Cast<DataRow>());
            Assert.Equal(DBNull.Value, page.Rows.Rows[0]["note"]);
            var old = page.Rows.Rows[0];
            service.Update(page, old, new Dictionary<string, object?> { ["display name"] = "updated" });
            Assert.Throws<InvalidOperationException>(() => service.Delete(page, old));
            page = service.ReadPage("odd table");
            service.Delete(page, page.Rows.Rows[0]);
            Assert.Empty(service.ReadPage("odd table").Rows.Rows.Cast<DataRow>());
        });
    }

    [Fact]
    public void RowIdAndCompositeKeysAndGeneratedColumnsAreSupported()
    {
        WithDatabase(path =>
        {
            Execute(path, "CREATE TABLE no_key (name TEXT); INSERT INTO no_key VALUES ('one'),('one'); CREATE TABLE composite (a TEXT,b INTEGER,v TEXT,PRIMARY KEY(a,b)) WITHOUT ROWID; INSERT INTO composite VALUES('x',1,'v'); CREATE TABLE generated (id INTEGER PRIMARY KEY,x INTEGER,y INTEGER GENERATED ALWAYS AS (x*2) STORED);");
            var service = new SqliteDatabaseService(path);
            var page = service.ReadPage("no_key");
            Assert.True(page.CanEdit);
            service.Delete(page, page.Rows.Rows[0]);
            Assert.Single(service.ReadPage("no_key").Rows.Rows.Cast<DataRow>());
            page = service.ReadPage("composite");
            service.Update(page, page.Rows.Rows[0], new Dictionary<string, object?> { ["v"] = "new" });
            Assert.Equal("new", service.ReadPage("composite").Rows.Rows[0]["v"]);
            page = service.ReadPage("generated");
            Assert.True(page.Columns.Single(column => column.Name == "y").IsGenerated);
            service.Insert(page, new Dictionary<string, object?> { ["x"] = 5L });
            Assert.Equal(10L, service.ReadPage("generated").Rows.Rows[0]["y"]);
        });
    }

    [Fact]
    public void MixedStorageTypesAreReadableAndSchemaChangesRejectDeletion()
    {
        WithDatabase(path =>
        {
            Execute(path, "CREATE TABLE mixed(id INTEGER PRIMARY KEY,n INTEGER,name TEXT); INSERT INTO mixed VALUES(1,2,'name'),(2,'text','second');");
            var service = new SqliteDatabaseService(path);
            var page = service.ReadPage("mixed");
            Assert.Equal("text", page.Rows.Rows[1]["n"]);
            Execute(path, "ALTER TABLE mixed DROP COLUMN name;");
            Assert.Throws<InvalidOperationException>(() => service.Delete(page, page.Rows.Rows[0]));
            Assert.Equal(2, service.ReadPage("mixed").Rows.Rows.Count);
        });
    }

    [Fact]
    public void MissingDatabaseDoesNotCreateFileAndPaginationIsBounded()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"absent-{Guid.NewGuid():N}.db");
        Assert.Throws<FileNotFoundException>(() => new SqliteDatabaseService(missing));
        Assert.False(File.Exists(missing));
        WithDatabase(path =>
        {
            Execute(path, "CREATE TABLE items(id INTEGER PRIMARY KEY); WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<205) INSERT INTO items SELECT x FROM n;");
            var service = new SqliteDatabaseService(path);
            var first = service.ReadPage("items");
            Assert.Equal(SqliteDatabaseService.PageSize, first.Rows.Rows.Count);
            Assert.True(first.HasNext);
            var next = service.ReadPage("items", SqliteDatabaseService.PageSize);
            Assert.Equal(5, next.Rows.Rows.Count);
            Assert.False(next.HasNext);
        });
    }

    internal static void WithDatabase(Action<string> action)
    {
        var path = Path.Combine(Path.GetTempPath(), $"sqlite-tool-{Guid.NewGuid():N}.db");
        try { Execute(path, "PRAGMA user_version=1;"); action(path); }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
    internal static void Execute(string path, string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource=path, Pooling=false }.ToString());
        connection.Open();using var command=connection.CreateCommand();command.CommandText=sql;command.ExecuteNonQuery();
    }
}

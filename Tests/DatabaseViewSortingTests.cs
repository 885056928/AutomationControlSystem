using System.Data;
using System.Reflection;
using System.Windows.Controls;
using Tool.ViewModels;

namespace Tests;

public sealed class DatabaseViewSortingTests
{
    [Fact]
    public async Task Columns_SortByDatabaseFieldInsteadOfWholeRowBinding()
    {
        await StaTestRunner.RunAsync(() => SqliteDatabaseServiceTests.WithDatabase(path =>
        {
            SqliteDatabaseServiceTests.Execute(path, "CREATE TABLE sample(id INTEGER PRIMARY KEY,normal INTEGER,\"space value\" INTEGER,\"v.a\" INTEGER,\"closing]name\" INTEGER); INSERT INTO sample VALUES(1,2,2,2,2),(2,1,1,1,1);");
            var vm = new DatabaseViewModel { DatabasePath = path };vm.OpenCommand.Execute(null);
            var grid = new SortingDataGrid { ItemsSource = vm.Rows, AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false };
            var createColumn = typeof(Tool.Views.DatabaseView).GetMethod("CreateDataColumn",BindingFlags.Static | BindingFlags.NonPublic)!;
            foreach (var name in new[] { "normal", "space value", "v.a" })
            {
                var column = (DataGridTextColumn)createColumn.Invoke(null, [name])!;
                grid.Columns.Add(column);
                grid.SortColumn(column);
                Assert.Equal(name,column.SortMemberPath);
                var rows = grid.Items.Cast<DataRowView>().ToList();
                Assert.Equal(1L,rows[0][name]);
                grid.SortColumn(column);
                Assert.Equal(2L,grid.Items.Cast<DataRowView>().First()[name]);
            }
            foreach (var name in new[] { "closing]name", "opening[name" })
            {
                var column = (DataGridTextColumn)createColumn.Invoke(null, [name])!;
                Assert.False(column.CanUserSort);
                Assert.Equal(name,column.Header);
            }
        }));
    }
    private sealed class SortingDataGrid : DataGrid
    {
        public void SortColumn(DataGridColumn column) => OnSorting(new DataGridSortingEventArgs(column));
    }
}

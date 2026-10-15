using System.Linq;
using Tool.ViewModels;

namespace Tests;

public sealed class DatabaseViewModelTests
{
    [Fact]
    public void Editor_CreatesUpdatesCancelsAndConfirmsDelete()
    {
        SqliteDatabaseServiceTests.WithDatabase(path =>
        {
            SqliteDatabaseServiceTests.Execute(path, "CREATE TABLE items(id INTEGER PRIMARY KEY,name TEXT NOT NULL,n INTEGER,blob BLOB);");
            var vm = new DatabaseViewModel { DatabasePath = path };
            vm.OpenCommand.Execute(null);
            Assert.Equal("items", vm.SelectedTable);
            vm.NewCommand.Execute(null);
            Assert.False(vm.OpenCommand.CanExecute(null));
            vm.Fields.Single(field => field.Name == "name").Value = "first";
            vm.Fields.Single(field => field.Name == "n").IsNull = false;
            vm.Fields.Single(field => field.Name == "n").Value = "bad";
            vm.SaveCommand.Execute(null);
            Assert.True(vm.IsEditing);
            Assert.Empty(vm.Rows!.Cast<System.Data.DataRowView>());
            vm.Fields.Single(field => field.Name == "n").Value = "5";
            vm.SaveCommand.Execute(null);
            Assert.False(vm.IsEditing);
            Assert.Single(vm.Rows!.Cast<System.Data.DataRowView>());
            vm.SelectedRow = vm.Rows![0];
            vm.EditCommand.Execute(null);
            vm.Fields.Single(field => field.Name == "name").Value = "cancelled";
            vm.CancelCommand.Execute(null);
            Assert.Equal("first", vm.Rows![0]["name"]);
            vm.EditCommand.Execute(null);
            vm.Fields.Single(field => field.Name == "name").Value = "saved";
            vm.SaveCommand.Execute(null);
            vm.SelectedRow = vm.Rows![0];
            Assert.Equal("saved", vm.SelectedRow["name"]);
            vm.DeleteCommand.Execute(null);
            Assert.True(vm.IsDeletePending);
            Assert.Single(vm.Rows!.Cast<System.Data.DataRowView>());
            vm.CancelDeleteCommand.Execute(null);
            Assert.Single(vm.Rows!.Cast<System.Data.DataRowView>());
            vm.DeleteCommand.Execute(null);
            vm.ConfirmDeleteCommand.Execute(null);
            Assert.Empty(vm.Rows!.Cast<System.Data.DataRowView>());
        });
    }
    [Fact]
    public void Editor_PreservesNumericPrecisionAndDateText()
    {
        SqliteDatabaseServiceTests.WithDatabase(path =>
        {
            SqliteDatabaseServiceTests.Execute(path, "CREATE TABLE values_table(amount NUMERIC NOT NULL,stamp DATETIME NOT NULL);");
            var vm = new DatabaseViewModel { DatabasePath = path };
            vm.OpenCommand.Execute(null);
            vm.NewCommand.Execute(null);
            vm.Fields.Single(field => field.Name == "amount").Value = "9007199254740993";
            vm.Fields.Single(field => field.Name == "stamp").Value = "2026-10-01T08:00:00";
            vm.SaveCommand.Execute(null);
            Assert.False(vm.IsEditing);
            Assert.Equal(9007199254740993L, vm.Rows![0]["amount"]);
            Assert.Equal("2026-10-01T08:00:00", vm.Rows![0]["stamp"]);
        });
    }
    [Fact]
    public void Tool_ChangesAnyUserPasswordAndCancelDoesNotWrite()
    {
        SqliteDatabaseServiceTests.WithDatabase(path =>
        {
            SqliteDatabaseServiceTests.Execute(path, "CREATE TABLE Users(Id INTEGER PRIMARY KEY,LoginName TEXT,Role TEXT,PasswordHash TEXT NOT NULL,PasswordSalt TEXT NOT NULL); INSERT INTO Users VALUES(1,'developer','Developer','oldhash','oldsalt');");
            var vm = new DatabaseViewModel { DatabasePath = path };vm.OpenCommand.Execute(null);vm.SelectedRow = vm.Rows![0];
            vm.EditCommand.Execute(null);Assert.True(vm.CanSetPassword);
            Assert.DoesNotContain(vm.Fields, field => field.Name is "PasswordHash" or "PasswordSalt");
            vm.NewPassword = "cancelpass";vm.CancelCommand.Execute(null);Assert.Empty(vm.NewPassword);
            Assert.Equal("oldhash",vm.Rows![0]["PasswordHash"]);
            vm.EditCommand.Execute(null);vm.NewPassword = "toolpass";vm.SaveCommand.Execute(null);Assert.False(vm.IsEditing);
            Assert.True(Common.Security.PasswordHasher.VerifyPassword("toolpass",(string)vm.Rows![0]["PasswordHash"],(string)vm.Rows[0]["PasswordSalt"]));
            vm.SelectedRow = vm.Rows[0];vm.EditCommand.Execute(null);vm.Fields.Single(field => field.Name == "LoginName").Value = "renamed";
            vm.SaveCommand.Execute(null);Assert.True(Common.Security.PasswordHasher.VerifyPassword("toolpass",(string)vm.Rows![0]["PasswordHash"],(string)vm.Rows[0]["PasswordSalt"]));
            vm.NewCommand.Execute(null);vm.SaveCommand.Execute(null);Assert.True(vm.IsEditing);Assert.Single(vm.Rows!.Cast<System.Data.DataRowView>());
            var name = vm.Fields.Single(field => field.Name == "LoginName");name.IsNull = false;name.Value = "operator";
            var role = vm.Fields.Single(field => field.Name == "Role");role.IsNull = false;role.Value = "Operator";
            vm.NewPassword = "operatorpass";vm.SaveCommand.Execute(null);Assert.False(vm.IsEditing);Assert.Equal(2,vm.Rows!.Count);
            Assert.True(Common.Security.PasswordHasher.VerifyPassword("operatorpass",(string)vm.Rows[1]["PasswordHash"],(string)vm.Rows[1]["PasswordSalt"]));
        });
    }
}

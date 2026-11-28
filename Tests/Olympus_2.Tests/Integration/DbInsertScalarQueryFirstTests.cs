using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>The three Db helpers WP-62 added: <c>Insert</c> (the new row's id), <c>Scalar&lt;T&gt;</c> and <c>QueryFirst&lt;T&gt;</c>.</summary>
public class DbInsertScalarQueryFirstTests
{
    private static void Tables()
    {
        Db.Execute("CREATE TABLE Wp62Rows (ID INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL UNIQUE)");
        Db.Execute("CREATE TABLE Wp62Log (ID INTEGER PRIMARY KEY AUTOINCREMENT, Note TEXT)");
        for (var i = 0; i < 5; i++) Db.Execute("INSERT INTO Wp62Log (Note) VALUES ('before')");
    }

    [Fact]
    public void Insert_returns_the_inserted_rows_id_even_when_a_trigger_inserts_a_log_row()
    {
        using var db = TestDatabase.Create();
        Tables();
        Db.Execute("CREATE TRIGGER Wp62Audit AFTER INSERT ON Wp62Rows BEGIN INSERT INTO Wp62Log (Note) VALUES ('row ' || NEW.ID); END");
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();

        var first = Db.Insert(transaction, "INSERT INTO Wp62Rows (Name) VALUES ($n)", ("$n", "a"));
        var second = Db.Insert(transaction, "INSERT INTO Wp62Rows (Name) VALUES ($n)", ("$n", "b"));
        transaction.Commit();

        Assert.Equal((1L, 2L), (first, second));
        Assert.Equal(7, Db.ScalarLong(connection, "SELECT MAX(ID) FROM Wp62Log"));   // the trigger's rows took ids 6 and 7
    }

    [Fact]
    public void Insert_returns_0_when_the_statement_inserted_no_row_and_works_without_a_transaction()
    {
        using var db = TestDatabase.Create();
        Tables();
        using var connection = Db.Open();
        const string once = "INSERT INTO Wp62Rows (Name) SELECT $n WHERE NOT EXISTS (SELECT 1 FROM Wp62Rows WHERE Name = $n)";

        Assert.Equal(1, Db.Insert(connection, once, ("$n", "a")));
        Db.Execute(connection, "INSERT INTO Wp62Log (Note) VALUES ('between')");   // last_insert_rowid() is now 6
        Assert.Equal(0, Db.Insert(connection, once, ("$n", "a")));
        using var transaction = connection.BeginTransaction();
        Assert.Equal(0, Db.Insert(transaction, once, ("$n", "a")));
        Assert.Equal(2, Db.Insert(transaction, once, ("$n", "b")));
    }

    [Fact]
    public void Scalar_gives_the_value_when_it_has_the_type_and_default_otherwise()
    {
        using var db = TestDatabase.Create();
        Tables();
        using var connection = Db.Open();
        Db.Execute(connection, "INSERT INTO Wp62Rows (Name) VALUES ('a')");

        Assert.Equal("a", Db.Scalar<string>(connection, "SELECT Name FROM Wp62Rows WHERE ID = $id", ("$id", 1)));
        Assert.Null(Db.Scalar<string>(connection, "SELECT Name FROM Wp62Rows WHERE ID = $id", ("$id", 9)));   // no row
        Assert.Null(Db.Scalar<string>(connection, "SELECT NULL"));
        Assert.Null(Db.Scalar<string>(connection, "SELECT 5"));                                              // a number is not text
        Assert.Equal(5L, Db.Scalar<long>(connection, "SELECT 5"));
        using var transaction = connection.BeginTransaction();
        Assert.Equal("a", Db.Scalar<string>(transaction, "SELECT Name FROM Wp62Rows"));
    }

    [Fact]
    public void QueryFirst_maps_the_first_row_only_and_gives_default_for_none()
    {
        using var db = TestDatabase.Create();
        Tables();
        var mapped = 0;
        Assert.Equal("before", Db.QueryFirst("SELECT Note FROM Wp62Log ORDER BY ID", r => { mapped++; return r.GetString(0); }));
        Assert.Equal(1, mapped);
        Assert.Null(Db.QueryFirst("SELECT Note FROM Wp62Log WHERE ID = 99", r => r.GetString(0)));
        Assert.Equal(default, Db.QueryFirst("SELECT ID, Note FROM Wp62Log WHERE ID = 99", r => (r.GetInt32(0), r.GetString(1))));
        using var connection = Db.Open();
        Assert.Equal(1, Db.QueryFirst(connection, "SELECT MIN(ID) FROM Wp62Log", r => r.GetInt32(0)));
        using var transaction = connection.BeginTransaction();
        Assert.Equal(5, Db.QueryFirst(transaction, "SELECT MAX(ID) FROM Wp62Log", r => r.GetInt32(0)));
    }
}

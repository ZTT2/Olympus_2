using Microsoft.Data.Sqlite;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Tests;

/// <summary>The service identity (D229): made once in <c>rows.db</c>, the same after a restart and a restore, another for another service.</summary>
public sealed class ServiceIdentityTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-service-id-tests-" + Guid.NewGuid().ToString("N"));

    public ServiceIdentityTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        foreach (var file in Directory.GetFiles(_folder, "*.db")) ServiceFixture.ClearPool(file);
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private SqliteDatabase Open(string name)
    {
        var db = new SqliteDatabase(Path.Combine(_folder, name));
        db.EnsureCreated();
        return db;
    }

    [Fact]
    public void The_id_is_made_once_and_stays_across_restarts()
    {
        var first = Open("rows.db").ServiceId;
        Assert.Matches("^[0-9a-f]{32}$", first);
        ServiceFixture.ClearPool(Path.Combine(_folder, "rows.db"));
        Assert.Equal(first, Open("rows.db").ServiceId);
    }

    [Fact]
    public void A_restored_row_store_keeps_the_id_and_another_service_has_another()
    {
        var db = Open("rows.db");
        var copy = Path.Combine(_folder, "restored.db");
        using (var connection = db.Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "VACUUM INTO $file";
            command.Parameters.AddWithValue("$file", copy);
            command.ExecuteNonQuery();
        }

        Assert.Equal(db.ServiceId, Open("restored.db").ServiceId);
        Assert.NotEqual(db.ServiceId, Open("other.db").ServiceId);
    }

    [Fact]
    public void A_row_store_from_before_the_pin_gets_an_id()
    {
        var path = Path.Combine(_folder, "old.db");
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE ServerState (Id INTEGER PRIMARY KEY, Seq INTEGER NOT NULL); INSERT INTO ServerState VALUES (1, 42);";
            command.ExecuteNonQuery();
        }

        var db = Open("old.db");
        Assert.Matches("^[0-9a-f]{32}$", db.ServiceId);
    }

    [Fact]
    public async Task Hello_returns_the_id()
    {
        using var s = new ServiceFixture();
        s.AddAccount("phys", Olympus.SyncService.Accounts.AccessLevel.Physicist);
        var session = await s.SignInAsync("phys");
        var response = await s.GetAsync("/sync/hello", session);
        response.EnsureSuccessStatusCode();
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(s.Get<SqliteDatabase>().ServiceId, json.RootElement.GetProperty("serviceId").GetString());
    }
}

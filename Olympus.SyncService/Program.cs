using Microsoft.Extensions.Options;
using Olympus.SyncService;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Endpoints;
using Olympus.SyncService.Files;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<SyncOptions>(builder.Configuration.GetSection(SyncOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(sp => new DataPaths(sp.GetRequiredService<IOptions<SyncOptions>>().Value.DataFolder));
builder.Services.AddSingleton(sp =>
{
    var paths = sp.GetRequiredService<DataPaths>();
    Directory.CreateDirectory(paths.Root);
    var db = new SqliteDatabase(paths.RowStore);
    db.EnsureCreated();
    return db;
});
builder.Services.AddSingleton<IRowStore, SqliteRowStore>();
builder.Services.AddSingleton<AccountStore>();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<AccessLogStore>();
builder.Services.AddSingleton(sp => new BlobStore(sp.GetRequiredService<SqliteDatabase>(), sp.GetRequiredService<DataPaths>().Blobs, sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<IBlobAccess, StaffOnlyBlobAccess>();
builder.Services.AddSingleton<BackupJob>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<BackupJob>());

var app = builder.Build();

// Create the row store file and tables at start-up, not on the first request.
app.Services.GetRequiredService<SqliteDatabase>();

app.UseMiddleware<AccessLogMiddleware>();
app.MapSyncEndpoints();

app.Run();

/// <summary>Entry point type, public so the tests can host the service with <c>WebApplicationFactory</c>.</summary>
public partial class Program
{
}

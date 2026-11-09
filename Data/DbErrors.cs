using System;
using Microsoft.Data.Sqlite;

namespace Olympus_2.Data;

/// <summary>Classifies database errors, so view models can react without referring to SQLite themselves.</summary>
public static class DbErrors
{
    private const int SqliteBusy = 5;
    private const int SqliteLocked = 6;

    /// <summary>True for SQLite BUSY (5) or LOCKED (6): another connection holds the database; trying again can work.</summary>
    public static bool IsBusy(Exception e) =>
        e is SqliteException { SqliteErrorCode: SqliteBusy or SqliteLocked };
}

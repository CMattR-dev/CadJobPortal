using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CadJobPortal.Data;

/// <summary>
/// Keeps the local SQLite database's layout up to date across app versions.
///
/// The database records its layout version in SQLite's built-in "user_version" number.
///   • A brand-new database is created from the current model and stamped with the latest version.
///   • An existing database is upgraded one step at a time by the SQL in <see cref="Upgrades"/>.
///
/// When you change the model (a new table or column):
///   1. Change the entity classes in EnterpriseDbContext.cs as usual.
///   2. Append ONE new entry to <see cref="Upgrades"/> with the SQL that makes the same change.
///   Never edit or reorder existing entries: customers' databases may already have run them.
/// </summary>
public static class DatabaseMigrator
{
    // Upgrades[0] takes version 1 to 2, Upgrades[1] takes 2 to 3, and so on.
    // Version 1 is the original layout (Users, Roles, UserRoles, Approvers).
    private static readonly string[] Upgrades =
    {
        // Example for the future:
        // "ALTER TABLE Approvers ADD COLUMN LastUsedUtc TEXT NULL;",
    };

    public static int LatestVersion => 1 + Upgrades.Length;

    public static void Migrate(EnterpriseDbContext db)
    {
        db.Database.OpenConnection();
        try
        {
            var conn = (SqliteConnection)db.Database.GetDbConnection();
            int version = ReadVersion(conn);

            if (version == 0)
            {
                bool isEmpty = Scalar(conn, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%';") == 0;
                db.Database.EnsureCreated();

                // New database: created straight from the current model, so nothing to upgrade.
                // Older database made by EnsureCreated before versioning existed: that was version 1.
                version = isEmpty ? LatestVersion : 1;
                WriteVersion(conn, version);
            }

            for (; version < LatestVersion; version++)
            {
                using var tx = conn.BeginTransaction();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = Upgrades[version - 1];
                    cmd.ExecuteNonQuery();
                }
                WriteVersion(conn, version + 1, tx);
                tx.Commit();
            }
        }
        finally
        {
            db.Database.CloseConnection();
        }
    }

    private static int ReadVersion(SqliteConnection conn) => (int)Scalar(conn, "PRAGMA user_version;");

    private static void WriteVersion(SqliteConnection conn, int version, SqliteTransaction? tx = null)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"PRAGMA user_version = {version};"; // integer only; PRAGMA can't take parameters
        cmd.ExecuteNonQuery();
    }

    private static long Scalar(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }
}

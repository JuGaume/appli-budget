using Microsoft.Data.Sqlite;

namespace BudgetFoyer.Web;

/// <summary>Resolves the SQLite file location so it never depends on the process working directory.</summary>
public static class DatabasePath
{
    /// <summary>
    /// Returns the connection string with an absolute data source (a relative path is resolved
    /// against <paramref name="contentRoot"/>) together with that absolute path.
    /// </summary>
    public static (string ConnectionString, string FullPath) Resolve(string connectionString, string contentRoot)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString);
        if (string.IsNullOrEmpty(builder.DataSource))
            throw new InvalidOperationException("ConnectionStrings:Budget n'indique aucun fichier de base de données.");
        var full = Path.GetFullPath(builder.DataSource, contentRoot);
        builder.DataSource = full;
        return (builder.ToString(), full);
    }
}

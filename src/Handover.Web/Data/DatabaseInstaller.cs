using System.Reflection;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;

namespace Handover.Web.Data;

/// <summary>
/// Creates the database if needed and runs the scripts. On real servers this is a separate step (--install-database),
/// so the website itself never needs permission to change the database's design.
/// </summary>
public static partial class DatabaseInstaller
{
    public static void Install(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Handover")!;
        CreateDatabaseIfMissing(connectionString);

        using var connection = new SqlConnection(connectionString);
        connection.Open();
        var source = Assembly.GetExecutingAssembly();
        foreach (var script in source.GetManifestResourceNames().Where(n => n.EndsWith(".sql")).Order(StringComparer.Ordinal))
        {
            using var reader = new StreamReader(source.GetManifestResourceStream(script)!);
            // GO is understood by SQL tools, not by SQL Server, so each part is sent separately.
            foreach (var batch in GoLine().Split(reader.ReadToEnd()).Where(b => !string.IsNullOrWhiteSpace(b)))
                connection.Execute(batch);
        }

        var hasher = new PasswordHasher<string>();
        foreach (var user in configuration.GetSection("Users").GetChildren())
            connection.Execute(
                """
                IF NOT EXISTS (SELECT 1 FROM dbo.AppUser WHERE UserName = @name)
                    INSERT dbo.AppUser (UserName, PasswordHash) VALUES (@name, @hash)
                """, new { name = user["Name"], hash = hasher.HashPassword("", user["Password"]!) });
    }

    private static void CreateDatabaseIfMissing(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        var name = builder.InitialCatalog;
        builder.InitialCatalog = "master";
        using var connection = new SqlConnection(builder.ConnectionString);
        connection.Execute(
            """
            IF DB_ID(@name) IS NULL
            BEGIN
                DECLARE @sql NVARCHAR(300) = N'CREATE DATABASE ' + QUOTENAME(@name);
                EXEC (@sql);
            END
            """, new { name });
    }

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline)]
    private static partial Regex GoLine();
}

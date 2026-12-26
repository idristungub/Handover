using System.Net;
using System.Text.RegularExpressions;
using Dapper;
using Handover.Web.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Handover.Tests;

/// <summary>A temporary database, deleted afterwards, and as many copies of the website as a test needs. It is always 10:00 on Tuesday 13 January 2026.</summary>
public sealed partial class TestSite : IDisposable
{
    private static readonly string SqlServer = Environment.GetEnvironmentVariable("HANDOVER_TEST_SERVER")
        ?? @"Server=(localdb)\MSSQLLocalDB;Integrated Security=true;Encrypt=false;Connect Timeout=60";

    private readonly string _name = "Handover_Test_" + Guid.NewGuid().ToString("N");
    private readonly string _keyFolder = Directory.CreateTempSubdirectory("handover-keys").FullName;
    private readonly List<WebApplicationFactory<Program>> _servers = [];
    private Task<HttpClient>? _sam;

    private string ConnectionString => $"{SqlServer};Database={_name}";
    public WebApplicationFactory<Program> Server { get; }

    public TestSite()
    {
        DatabaseInstaller.Install(Settings);
        DatabaseInstaller.Install(Settings); // Running it again must be safe.
        Server = StartServer();
    }

    private IConfiguration Settings => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["ConnectionStrings:Handover"] = ConnectionString,
        ["Users:0:Name"] = "sam",
        ["Users:0:Password"] = "sam-password"
    }).Build();

    public WebApplicationFactory<Program> StartServer(bool shareKeys = true)
    {
        var server = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Handover", ConnectionString);
            builder.UseSetting("DataProtection:KeyFolder", shareKeys ? _keyFolder : Path.Combine(_keyFolder, "separate"));
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FixedTime()));
        });
        _servers.Add(server);
        return server;
    }

    /// <summary>One login shared by the tests, because logins are limited to ten a minute.</summary>
    public Task<HttpClient> SamAsync() => _sam ??= LogInAsync();

    private async Task<HttpClient> LogInAsync()
    {
        var http = Server.CreateClient();
        var response = await PostAsync(http, "/Account/Login", "/Account/Login", ("UserName", "sam"), ("Password", "sam-password"));
        Assert.Equal("/", response.RequestMessage!.RequestUri!.AbsolutePath);
        return http;
    }

    /// <summary>Opens a page, takes the hidden token from its form and submits the form, as a browser would.</summary>
    public static async Task<HttpResponseMessage> PostAsync(HttpClient http, string page, string action, params (string Name, string Value)[] fields)
    {
        var token = Token().Match(await http.GetStringAsync(page)).Groups[1].Value;
        return await http.PostAsync(action, new FormUrlEncodedContent(
            fields.Append(("__RequestVerificationToken", token)).Select(f => KeyValuePair.Create(f.Item1, f.Item2))));
    }

    public static async Task<string> TextOf(HttpResponseMessage response) => WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    public T Query<T>(string sql, object? parameters = null)
    {
        using var connection = new SqlConnection(ConnectionString);
        return connection.ExecuteScalar<T>(sql, parameters)!;
    }

    public int AddClient(string name, bool isLive = false) => Query<int>(
        """
        INSERT dbo.Client (Name, AccountManager, TargetGoLiveOn, WentLiveOn, SignedOffBy)
        VALUES (@name, 'Test Manager', '20260101', IIF(@isLive = 1, '20260101', NULL), IIF(@isLive = 1, 'Someone', NULL));
        SELECT CAST(SCOPE_IDENTITY() AS INT);
        """, new { name, isLive });

    /// <summary>A high priority ticket raised at 9:00, so it is due at 13:00 and has three hours left.</summary>
    public int AddTicket(int clientId, string title = "Test ticket") => Query<int>(
        """
        INSERT dbo.Ticket (ClientId, Title, Description, Priority, RaisedBy, RaisedAtUtc, DueAtUtc)
        VALUES (@clientId, @title, 'Details', 1, 'sam', '20260113 09:00', '20260113 13:00');
        SELECT CAST(SCOPE_IDENTITY() AS INT);
        """, new { clientId, title });

    public void Dispose()
    {
        _servers.ForEach(s => s.Dispose());
        SqlConnection.ClearAllPools();
        using var connection = new SqlConnection($"{SqlServer};Database=master");
        connection.Execute($"ALTER DATABASE [{_name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_name}];");
        Directory.Delete(_keyFolder, recursive: true);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex Token();

    private class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 1, 13, 10, 0, 0, TimeSpan.Zero);
    }
}

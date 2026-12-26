using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;

namespace Handover.Tests;

public class SecurityTests(TestSite site) : IClassFixture<TestSite>
{
    [Theory]
    [InlineData("/")]
    [InlineData("/Clients")]
    [InlineData("/Clients/Details/1")]
    [InlineData("/Tickets/Details/1001")]
    [InlineData("/Tickets/BoardData")]
    public async Task EveryPageNeedsALogin(string path)
    {
        var http = site.Server.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var response = await http.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/Login", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task AFormWithoutTheHiddenTokenIsRefused()
    {
        var response = await (await site.SamAsync()).PostAsync("/Clients/Create", new FormUrlEncodedContent([KeyValuePair.Create("Name", "Fake")]));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task LoggingInNeverLeadsToAnotherWebsite()
    {
        var http = site.Server.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var page = "/Account/Login?returnUrl=https%3A%2F%2Fevil.example.com";
        var response = await TestSite.PostAsync(http, page, page, ("UserName", "sam"), ("Password", "sam-password"));
        Assert.Equal("/", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task AWrongPasswordIsRefused()
    {
        var response = await TestSite.PostAsync(site.Server.CreateClient(), "/Account/Login", "/Account/Login", ("UserName", "sam"), ("Password", "wrong"));
        Assert.Contains("The user name or password is wrong.", await TestSite.TextOf(response));
    }

    [Fact]
    public void TheWebsiteAccountCanRunProceduresButNotReadTables()
    {
        site.Query<int>("CREATE USER web_account WITHOUT LOGIN; ALTER ROLE handover_web ADD MEMBER web_account; SELECT 1");
        site.Query<int>("EXECUTE AS USER = 'web_account'; EXEC dbo.usp_GetClients; EXEC dbo.usp_GetTicket 1; REVERT;");
        var error = Assert.Throws<SqlException>(() =>
            site.Query<int>("EXECUTE AS USER = 'web_account'; BEGIN TRY SELECT COUNT(*) FROM dbo.AppUser; END TRY BEGIN CATCH REVERT; THROW; END CATCH"));
        Assert.Contains("SELECT permission was denied", error.Message);
    }
}

public class WebFarmTests(TestSite site) : IClassFixture<TestSite>
{
    private static async Task<HttpStatusCode> OpenWith(WebApplicationFactory<Program> server, string cookie)
    {
        var http = server.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        http.DefaultRequestHeaders.Add("Cookie", cookie);
        return (await http.GetAsync("/Clients")).StatusCode;
    }

    [Fact]
    public async Task ALoginFromOneServerWorksOnAnotherOnlyIfTheyShareKeys()
    {
        var first = site.Server.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var response = await TestSite.PostAsync(first, "/Account/Login", "/Account/Login", ("UserName", "sam"), ("Password", "sam-password"));
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("Handover=")).Split(';')[0];

        Assert.Equal(HttpStatusCode.OK, await OpenWith(site.StartServer(), cookie));
        Assert.Equal(HttpStatusCode.Redirect, await OpenWith(site.StartServer(shareKeys: false), cookie));
    }

    [Fact]
    public async Task TheHealthCheckGivesTheVersion() =>
        Assert.Equal("""{"status":"Healthy","version":"1.0.0"}""", await site.Server.CreateClient().GetStringAsync("/health"));
}

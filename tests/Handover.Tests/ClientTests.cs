using System.Net;

namespace Handover.Tests;

public class ClientTests(TestSite site) : IClassFixture<TestSite>
{
    private static (string, string)[] Settings(params string[] values) =>
        values.SelectMany((value, i) => new[] { ($"settings[{i}].SettingId", $"{i + 1}"), ($"settings[{i}].Value", value) }).ToArray();

    private async Task<string> Submit(int client, string action, params (string, string)[] fields) =>
        await TestSite.TextOf(await TestSite.PostAsync(await site.SamAsync(), $"/Clients/Details/{client}", $"/Clients/{action}/{client}", fields));

    [Fact]
    public async Task AClientGoesLiveOnlyWhenEveryRequiredSettingIsSaved()
    {
        var client = site.AddClient("Go Live Ltd");
        await Submit(client, "SaveSettings", Settings("a.example.com", "Password", "Ann"));

        Assert.Contains("Still needed before going live: User import, Data retention.", await Submit(client, "GoLive", ("signedOffBy", "Ann")));
        Assert.Equal(0, site.Query<int>("SELECT COUNT(*) FROM dbo.Client WHERE ClientId = @client AND WentLiveOn IS NOT NULL", new { client }));

        await Submit(client, "SaveSettings", Settings("a.example.com", "Password", "Ann", "By hand", "3 years"));
        Assert.Contains("signed off by Ann", await Submit(client, "GoLive", ("signedOffBy", "Ann")));
        Assert.Contains("already live", await Submit(client, "GoLive", ("signedOffBy", "Ann")));
    }

    [Fact]
    public async Task OnlyRealChangesAreRecorded()
    {
        var client = site.AddClient("Changes Ltd");
        await Submit(client, "SaveSettings", Settings("old.example.com", "Password"));
        await Submit(client, "SaveSettings", Settings("new.example.com", "Password"));
        await Submit(client, "SaveSettings", Settings("new.example.com", "password")); // Capital letters count.

        Assert.Equal(4, site.Query<int>("SELECT COUNT(*) FROM dbo.SettingChange WHERE ClientId = @client", new { client }));
        Assert.Equal("old.example.com > new.example.com", site.Query<string>(
            "SELECT CONCAT(OldValue, ' > ', NewValue) FROM dbo.SettingChange WHERE ClientId = @client AND SettingId = 1 AND OldValue IS NOT NULL", new { client }));
    }

    [Fact]
    public async Task ALiveClientCannotLoseARequiredSetting()
    {
        var client = site.AddClient("Live Ltd");
        await Submit(client, "SaveSettings", Settings("a.example.com", "Password", "Ann", "By hand", "3 years", "Red"));
        await Submit(client, "GoLive", ("signedOffBy", "Ann"));

        Assert.Contains("must keep every required setting", await Submit(client, "SaveSettings", Settings("", "Password")));
        Assert.Equal("a.example.com", site.Query<string>("SELECT Value FROM dbo.ClientSetting WHERE ClientId = @client AND SettingId = 1", new { client }));
        Assert.Contains("Settings saved.", await Submit(client, "SaveSettings", Settings("a.example.com", "Password", "Ann", "By hand", "3 years", ""))); // Branding is optional.
    }

    [Fact]
    public async Task ClientNamesMustBeUnique()
    {
        site.AddClient("Same Name");
        var response = await TestSite.PostAsync(await site.SamAsync(), "/Clients/Create", "/Clients/Create",
            ("Name", "Same Name"), ("AccountManager", "Ann"), ("TargetGoLiveOn", "2026-02-01"));
        Assert.Contains("already a client with that name", await TestSite.TextOf(response));
    }

    [Fact]
    public async Task TheListShowsHowMuchSetupIsDone()
    {
        var client = site.AddClient("Progress Ltd");
        await Submit(client, "SaveSettings", Settings("a.example.com", "", "Ann"));
        var page = await (await site.SamAsync()).GetStringAsync("/Clients");
        Assert.Contains("2 of 5 done", page[page.IndexOf("Progress Ltd", StringComparison.Ordinal)..]);
    }

    [Fact]
    public async Task AMissingClientIsNotFound() =>
        Assert.Equal(HttpStatusCode.NotFound, (await (await site.SamAsync()).GetAsync("/Clients/Details/99999")).StatusCode);
}

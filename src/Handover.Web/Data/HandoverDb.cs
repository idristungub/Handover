using System.Data;
using System.Text.Json;
using Dapper;
using Handover.Web.Models;
using Handover.Web.Support;
using Microsoft.Data.SqlClient;

namespace Handover.Web.Data;

/// <summary>Every database call the website makes. All of them are stored procedures.</summary>
public class HandoverDb(IConfiguration configuration)
{
    private readonly string _connectionString = configuration.GetConnectionString("Handover")
        ?? throw new InvalidOperationException("The Handover connection string is missing.");

    public Task<IReadOnlyList<ClientRow>> GetClientsAsync() => ListAsync<ClientRow>("dbo.usp_GetClients");

    public Task<IReadOnlyList<TicketRow>> GetBoardAsync() => ListAsync<TicketRow>("dbo.usp_GetBoard");

    public async Task<WorkingHours> GetWorkingHoursAsync() =>
        new((await ListAsync<DateTime>("dbo.usp_GetBankHolidays")).Select(DateOnly.FromDateTime));

    public Task<ClientDetails?> GetClientAsync(int clientId) => RunAsync(async connection =>
    {
        await using var results = await connection.QueryMultipleAsync("dbo.usp_GetClient",
            new { ClientId = clientId }, commandType: CommandType.StoredProcedure);
        var client = await results.ReadSingleOrDefaultAsync<ClientRow>();
        return client is null ? null : new ClientDetails(client,
            (await results.ReadAsync<SettingRow>()).AsList(),
            (await results.ReadAsync<SettingChangeRow>()).AsList(),
            (await results.ReadAsync<TicketRow>()).AsList());
    });

    public Task<TicketDetails?> GetTicketAsync(int ticketId) => RunAsync(async connection =>
    {
        await using var results = await connection.QueryMultipleAsync("dbo.usp_GetTicket",
            new { TicketId = ticketId }, commandType: CommandType.StoredProcedure);
        var ticket = await results.ReadSingleOrDefaultAsync<TicketRow>();
        return ticket is null ? null : new TicketDetails(ticket,
            (await results.ReadAsync<SettingRow>()).AsList(),
            (await results.ReadAsync<SettingChangeRow>()).AsList(),
            (await results.ReadAsync<NoteRow>()).AsList());
    });

    public Task<int> AddClientAsync(NewClientForm form) => ScalarAsync<int>("dbo.usp_AddClient",
        new { Name = form.Name.Trim(), AccountManager = form.AccountManager.Trim(), form.TargetGoLiveOn });

    public Task SaveSettingsAsync(int clientId, IEnumerable<SettingAnswer> answers, DateTime nowUtc, string userName) =>
        ScalarAsync<object>("dbo.usp_SaveClientSettings", new
        {
            ClientId = clientId,
            Settings = JsonSerializer.Serialize(answers, JsonSerializerOptions.Web),
            NowUtc = nowUtc,
            UserName = userName
        });

    public Task GoLiveAsync(int clientId, string signedOffBy, DateTime today) =>
        ScalarAsync<object>("dbo.usp_GoLive", new { ClientId = clientId, SignedOffBy = signedOffBy, Today = today });

    public Task<int> AddTicketAsync(NewTicketForm form, DateTime raisedAtUtc, DateTime dueAtUtc, string userName) =>
        ScalarAsync<int>("dbo.usp_AddTicket", new
        {
            form.ClientId,
            Title = form.Title.Trim(),
            Description = form.Description.Trim(),
            form.Priority,
            RaisedAtUtc = raisedAtUtc,
            DueAtUtc = dueAtUtc,
            UserName = userName
        });

    public Task UpdateTicketAsync(int ticketId, byte[] version, TicketTimes times, string note, DateTime nowUtc, string userName) =>
        ScalarAsync<object>("dbo.usp_UpdateTicket", new
        {
            TicketId = ticketId,
            Version = version,
            times.DueAtUtc,
            times.WaitingSinceUtc,
            times.ResolvedAtUtc,
            Note = note,
            NowUtc = nowUtc,
            UserName = userName
        });

    public Task AddNoteAsync(int ticketId, string note, DateTime nowUtc, string userName) =>
        ScalarAsync<object>("dbo.usp_AddNote", new { TicketId = ticketId, Note = note, NowUtc = nowUtc, UserName = userName });

    public Task<string?> GetPasswordHashAsync(string userName) =>
        ScalarAsync<string>("dbo.usp_GetPasswordHash", new { UserName = userName });

    public async Task<bool> IsHealthyAsync()
    {
        try
        {
            return await ScalarAsync<int>("dbo.usp_CheckHealth") > 0;
        }
        catch (SqlException)
        {
            return false;
        }
    }

    private Task<IReadOnlyList<T>> ListAsync<T>(string procedure) => RunAsync(async connection =>
        (IReadOnlyList<T>)(await connection.QueryAsync<T>(procedure, commandType: CommandType.StoredProcedure)).AsList());

    private Task<T?> ScalarAsync<T>(string procedure, object? parameters = null) => RunAsync(connection =>
        connection.ExecuteScalarAsync<T>(procedure, parameters, commandType: CommandType.StoredProcedure));

    /// <summary>Opens a connection and turns the errors thrown on purpose by the procedures into exceptions the website understands.</summary>
    private async Task<T> RunAsync<T>(Func<SqlConnection, Task<T>> work)
    {
        await using var connection = new SqlConnection(_connectionString);
        try
        {
            return await work(connection);
        }
        catch (SqlException error) when (error.Number == 50409)
        {
            throw new RuleException(error.Message);
        }
        catch (SqlException error) when (error.Number == 50404)
        {
            throw new KeyNotFoundException(error.Message);
        }
    }
}

# Handover

[![Build and test](https://github.com/idristungub/Handover/actions/workflows/build.yml/badge.svg)](https://github.com/idristungub/Handover/actions/workflows/build.yml)

Helps a software company take new clients live and then support them.

**The problem:** the people who set a client up learn how that client works, but support often doesn't. When a ticket arrives, support has to ask around while the deadline gets closer.

**What Handover does:**

- Lists what must be decided for each client, and refuses to go live until it is all saved and someone at the client has signed it off.
- Shows the client's setup, and what changed recently, beside every support ticket.
- Works out deadlines in working hours, skipping evenings, weekends and bank holidays. The clock stops while waiting for the client.
- Stops two people overwriting each other's changes to a ticket.

![The ticket list, with overdue tickets in red](docs/images/tickets.jpg)

![A ticket, with the client's setup beside it](docs/images/ticket.jpg)

## Built with

C# and ASP.NET Core MVC on .NET 10, SQL Server, Vue 3, Bootstrap 5 and PowerShell. The website only uses the database through stored procedures.

## Run it

You need Windows, the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [SQL Server LocalDB](https://learn.microsoft.com/sql/database-engine/configure-windows/sql-server-express-localdb).

```powershell
dotnet run --project src/Handover.Web
```

Open http://localhost:5100 and log in as `sam` with the password `demo-sam`. The first start creates the database and adds invented clients and tickets.

## Test it

```powershell
dotnet test Handover.slnx
```

The tests use a temporary SQL Server database, which they delete afterwards.

## Find your way around

| Folder | What is in it |
| --- | --- |
| `database` | Tables, stored procedures and reference lists |
| `src/Handover.Web/Controllers` | One method for each page or button |
| `src/Handover.Web/Support` | The working-hours and deadline rules |
| `src/Handover.Web/Data` | Calls to the stored procedures |
| `src/Handover.Web/wwwroot/board.js` | The Vue ticket list |
| `scripts` | PowerShell scripts for updating and checking a group of web servers |
| `tests` | Tests of the rules, pages, database and security |

More detail: [design decisions](docs/design.md) and [putting it on IIS servers](docs/deployment.md).

## Not included yet

- Email alerts when a ticket is close to its deadline
- Different permissions for different people
- A page for managing users, settings and bank holidays
- Pages of results, which the lists would need with thousands of rows

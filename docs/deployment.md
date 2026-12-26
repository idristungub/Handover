# Putting it on IIS servers

The scripts have been tested on simulated servers, and two copies of the published website have been run side by side. They have **not** been tried on real IIS servers, so try them on a test server first.

```mermaid
flowchart LR
    Users --> LB[Load balancer, HTTPS]
    LB --> W1[Web server 1]
    LB --> W2[Web server 2]
    W1 & W2 --> DB[(SQL Server)]
    W1 & W2 --> Keys[Shared key folder]
```

## Set up once

On each web server:

1. Install IIS and the .NET 10 Hosting Bundle.
2. Create an application pool with **No Managed Code** and a site that uses it. Copy the first build into its folder.
3. Add these environment variables to the application pool. Updates replace every file in the site's folder, so don't keep settings there.

| Name | Value |
| --- | --- |
| `ConnectionStrings__Handover` | The database, using an account that is only in the `handover_web` role |
| `DataProtection__KeyFolder` | A folder that every web server can reach |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | `true`, if a load balancer handles HTTPS. Users must then only be able to reach the servers through it. |

**The shared key folder matters.** Login cookies are encrypted. If each server has its own keys, a user is logged out whenever the load balancer sends them to a different server. The files are not encrypted, so only the application pools' accounts should be able to open the folder.

Set the load balancer to check `/health` and stop using a server that does not answer 200.

## Install or update the database

Run this from a published build, with an account that can change the database:

```powershell
$env:ConnectionStrings__Handover = "Server=...;Database=Handover;Integrated Security=true"
dotnet Handover.Web.dll --install-database
```

The scripts can be run again safely. To add a user, also set `Users__0__Name` and `Users__0__Password` before running it. Remove the variables afterwards.

During an update, old and new versions of the website use the same database for a short time, so database changes must work with both. For example, give a new procedure parameter a default value.

## Update the website

1. Change `Version` in `Handover.Web.csproj`.
2. Publish it:

   ```powershell
   dotnet publish src/Handover.Web -c Release -o publish
   ```

3. Update the database if needed.
4. List the servers in `servers.csv`:

   ```
   Folder,Url
   \\web1\sites\handover,http://web1
   \\web2\sites\handover,http://web2
   ```

5. Run:

   ```powershell
   .\scripts\Deploy-Farm.ps1 -Build .\publish -ServerList .\servers.csv -Version 1.1.0
   ```

For each server in turn, the script makes a backup, takes the site offline, copies the build and waits for `/health` to report the new version. If that fails, it puts the old files back and stops, so the other servers are never touched. It does not undo database changes.

To check every server at any time:

```powershell
.\scripts\Test-Farm.ps1 -Url http://web1, http://web2
```

## If something goes wrong

| What you see | Look at |
| --- | --- |
| `/health` answers 503 with `Unhealthy` | The connection string, and whether SQL Server is running |
| "Handover is being updated" does not go away | An `app_offline.htm` file left in the site's folder |
| 500.30 or 502.5 | The Windows event log. Often the Hosting Bundle or a setting is missing. |
| Users keep getting logged out | Every server uses the same `DataProtection__KeyFolder` and can write to it |

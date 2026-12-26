# Design decisions

## Tables

```mermaid
erDiagram
    Client ||--o{ ClientSetting : "has answers"
    Setting ||--o{ ClientSetting : "is answered by"
    Client ||--o{ SettingChange : "has history"
    Setting ||--o{ SettingChange : "changed in"
    Client ||--o{ Ticket : raises
    Ticket ||--o{ TicketNote : has
```

`BankHoliday` and `AppUser` stand alone.

**Settings are rows, not columns.** Asking clients a new question means adding a row to `Setting`. The cost is that every answer is text, so the database can't check that a date is a date.

**Status is not stored.** A client is live if it has a go-live date. A ticket is waiting if it has a waiting date, and resolved if it has a resolved date. A separate status column could disagree with the dates.

## Where the rules are

| Rule | Where | Why |
| --- | --- | --- |
| What is needed to go live | Stored procedure | The check and the change happen in one transaction |
| Tickets need a live client | Stored procedure | It depends on another table |
| Two people editing one ticket | Stored procedure | Only the database sees both changes |
| Working hours and deadlines | C# | Easier to read and test than in SQL |

## Everything through stored procedures

The website's database account can run procedures but can't read or change tables directly, so a mistake in the website can't run any other SQL. A test checks this. The cost is that most changes need both C# and SQL.

Procedures use `THROW 50409` for a broken rule and `THROW 50404` for something missing. `HandoverDb` turns those into C# exceptions, and `RuleFilter` turns them into a message or a 404 page.

## Two people editing one ticket

SQL Server gives each ticket a `ROWVERSION` that changes on every update. The page remembers the version it was opened with and the update only works if it still matches. Otherwise the second person sees a message and nothing is changed. Nobody is locked out while a page is open.

Going live is different: `UPDLOCK` makes saving settings and going live wait for each other, so a required answer can't be removed at the moment of going live.

## Deadlines

| Priority | Working time |
| --- | --- |
| High | 4 hours |
| Medium | 1 day (8.5 hours) |
| Low | 3 days |

Times are stored in UTC and converted to UK time for the sums. The clocks change on a Sunday, outside working hours. When a client replies, the deadline moves on by the working time spent waiting.

The deadline is saved when the ticket is raised. Adding a bank holiday later does not change existing tickets.

## Vue for one page

Most pages are plain Razor forms. The ticket list filters as you type and updates every 30 seconds, so it uses Vue. Vue and Bootstrap are stored in the project, so there is no JavaScript build step.

Vue builds the page's template in the browser, which needs `'unsafe-eval'` in the content security policy. A build step would remove that need.

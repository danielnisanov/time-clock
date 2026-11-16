# Plan 003: Data model, migration, constraints and first tests

**Date:** 2026-11-16
**Status:** Approved on 2026-11-16. Decisions on section 9: (1) `datetime2(3)` approved, with **floor** truncation to milliseconds in the time provider; (2) a second, narrow exception in `CLAUDE.md` rule 2 for marked demo passwords in the Development-only seed and the README; (3) no `IsActive`; open item 4 closed. The API in Docker Compose runs in `Development`, so the reviewer flow ends with migrations applied and demo employees present. The red and green outputs of test 1 are kept as evidence in the `DECISIONS.md` verification table.
**Covers:** Plan 001 step 3.
**Related:** `DECISIONS.md` Decisions 2, 7 and 8; open item 4

**Outcome (2026-11-16):** Implemented and verified (see the `DECISIONS.md` verification table and red-green evidence). Deviations from this plan:

- `global.json` opts in to Microsoft.Testing.Platform, and the VSTest packages are not used: required by the .NET 10 SDK for xUnit v3 (Decision 7).
- `Microsoft.Extensions.Identity.Core` is not referenced as a package, because `PasswordHasher` is part of the ASP.NET Core shared framework (NuGet warning NU1510).
- The model test checks the configured relational annotations instead of `GetDefaultValue()`, which reports the CLR default for non-nullable properties. A mutation check (temporary `GETUTCDATE()` default) confirmed that the test catches a database default.

## 1. Entities

`Employee`

| Property | SQL type | Notes |
|---|---|---|
| `Id` | `int` identity, PK | |
| `Username` | `nvarchar(64)`, not null, unique | The default collation is case-insensitive, so `Anna` and `anna` count as the same user, both for uniqueness and for login lookup. |
| `DisplayName` | `nvarchar(100)`, not null | |
| `PasswordHash` | `nvarchar(256)`, not null | ASP.NET Core `PasswordHasher` output (salted, iterated; assumption A6). |
| `IsActive` | see section 8 | Not included unless decided otherwise. |

`Shift`

| Property | SQL type | Notes |
|---|---|---|
| `Id` | `int` identity, PK | |
| `EmployeeId` | `int`, not null, FK to `Employees` | `ON DELETE NO ACTION`: deleting an employee must never silently delete attendance data. |
| `ClockInUtc` | `datetime2(3)`, not null | No default value. |
| `ClockOutUtc` | `datetime2(3)`, null | `NULL` means active. No default value. |

No concurrency token (rowversion) is needed: Clock Out is a conditional update (`WHERE ClockOutUtc IS NULL`) with an affected-row check (Decision 2), implemented in step 5.

## 2. Constraints and indexes (in the migration)

| Name | Definition | Purpose |
|---|---|---|
| `IX_Shifts_EmployeeId_Active` | Unique index on `Shifts(EmployeeId)` `WHERE [ClockOutUtc] IS NULL` | At most one active shift per employee, enforced by the database. |
| `CK_Shifts_ClockOutUtc_NotBeforeClockInUtc` | `CHECK ([ClockOutUtc] IS NULL OR [ClockOutUtc] >= [ClockInUtc])` | No shift ends before it starts. |
| `IX_Employees_Username` | Unique index on `Employees(Username)` | Login lookup; no duplicate users. |
| `IX_Shifts_EmployeeId_ClockInUtc` | Index on `Shifts(EmployeeId, ClockInUtc)` | Serves the foreign key, the shift history, and the "latest shift" plausibility check (Decision 3). It replaces the single-column FK index that EF Core would otherwise create. |

One migration, `InitialCreate`. Before approval of the result, the generated SQL (`dotnet ef migrations script`) is reviewed and searched for `GETDATE`, `GETUTCDATE`, `SYSDATETIME`, `SYSUTCDATETIME`, `CURRENT_TIMESTAMP` and `DEFAULT`. None may appear on time columns.

## 3. Time columns: `datetime2(3)`

**Proposal:** `datetime2(3)` (millisecond precision, 7 bytes).

| Option | Assessment |
|---|---|
| `datetime` | Legacy type with 3.33 ms rounding and a narrower range. Rejected. |
| `datetimeoffset` | Stores an offset next to the instant. Decision 2 already chose plain UTC; the offset would always be `+00:00`. Rejected. |
| `datetime2(0)` (seconds) | Enough for payroll, but drops information the provider gives us; clock in and clock out within the same second become equal. |
| **`datetime2(3)` (chosen)** | Milliseconds are far finer than the real accuracy of the timestamp (network latency to the time API is about 0.3 s), so nothing meaningful is lost. One byte smaller than `datetime2(7)`. |
| `datetime2(7)` (100 ns, the EF Core default) | Matches .NET ticks exactly, but implies a precision the source cannot deliver. The API returns microseconds and its accuracy is limited by latency. |

Consequences, handled in code:

- **Truncation in one place, by floor.** The time provider (step 4) floors the instant to whole milliseconds before it is used (for example `…:05.853685Z` becomes `…:05.853Z`, never `.854`). The recorded time is therefore never later than the time the API returned, the value returned to the client equals the stored value, and no implicit rounding by SQL Server or SqlClient is involved.
- **UTC kind on read.** SQL Server does not store `DateTimeKind`. A value converter on both time columns marks values read from the database as `DateTimeKind.Utc`, and rejects writes of values whose kind is not `Utc`. Without it, values come back as `Unspecified`, which breaks JSON serialization (no `Z`) and the Zurich conversion.
- **No database defaults:** no `HasDefaultValueSql` or `HasDefaultValue` on any time column. A model test (section 6, test 4) guards this.

## 4. Applying migrations (Decision 8)

- `Program.cs`, `Development` only: `await db.Database.MigrateAsync()` before the app starts serving.
- Other environments: no schema changes by the app. Command: `dotnet ef database update` (with the connection string supplied), or `dotnet ef migrations script --idempotent` for review.
- Effect on the Compose flow: `/health` becomes `Healthy` after startup.

## 5. Demo employees seed

**Proposal:** EF Core `UseAsyncSeeding` (EF Core 9 and later; it runs as part of `MigrateAsync`), registered **only in `Development`**.

- The seed is idempotent: it inserts each demo user only if the username does not exist.
- Hashes are computed at seed time with `PasswordHasher<Employee>` (package `Microsoft.Extensions.Identity.Core` 10.0.15). There are no hash literals in the migration.
- Three demo employees, for example `anna.keller`, `marco.rossi` and `lea.meier`, each with a different demo password.

Alternatives:

| Option | Assessment |
|---|---|
| `HasData` in the migration | The hashes must be precomputed and hard-coded in the migration, and demo users would be created in every environment that applies migrations, including production. Rejected. |
| SQL script run manually | One more reviewer step. Rejected. |
| **`UseAsyncSeeding`, Development only (chosen)** | No demo accounts outside Development; real hashing code path; idempotent. |

**README:** a "Demo accounts" table (username, display name, password), marked as demo-only and valid only in the Development setup.

**Conflict with `CLAUDE.md` rule 2:** the demo passwords will be in the repository twice, in the seed source code and in the README. Rule 2 currently allows only one exception, the dev SA password. This needs a decision (section 9, point 2).

## 6. Test project and first tests

- Project: `tests/TimeClock.Api.Tests` (xUnit v3, `Testcontainers.MsSql`), referencing the API project, added to `TimeClock.sln`.
- Fixture: one SQL Server container per test run (image `2022-CU28-ubuntu-22.04`, as in Compose). The schema is created by applying the real migrations. Each test creates its own employee rows, so tests do not interfere.
- Test data uses fixed literal instants (for example `2026-03-02T07:00:00Z`). Tests never read the clock.

Tests in this step:

1. **`Second_active_shift_for_same_employee_is_rejected_by_database`**: insert an employee and an open shift, then a second open shift for the same employee. Expect `DbUpdateException` with SQL Server error 2601. Inserted directly through EF Core, so only the database stands in the way.
2. `Active_shifts_for_different_employees_are_allowed`, and `New_active_shift_is_allowed_after_previous_one_is_closed`: these prove the index is per employee and filtered. An unfiltered or global unique index would fail them.
3. `Clock_out_before_clock_in_is_rejected_by_database`: expect SQL Server error 547 (check constraint).
4. `Time_columns_have_no_database_default`: inspects the EF Core model; no time property has a default value or default SQL.

### Red-green demonstration for test 1

1. Write test 1. Configure the entities without the filtered index and generate `InitialCreate`.
2. Run `dotnet test --filter Second_active_shift_for_same_employee_is_rejected_by_database`. **Expected: red.** The second insert succeeds, so no exception is thrown.
3. Add the filtered unique index to the configuration, remove and regenerate `InitialCreate` (it has never been committed), and run the same command. **Expected: green.**
4. Show both outputs to the developer and record them in `docs/claude-code-log.md`.

Then run the full test suite.

The red step only ever exists in the working tree. No commit contains a failing test or a migration without the index.

## 7. Verification before reporting

- `dotnet build` and `dotnet test` (all tests green), with the outputs shown.
- Generated SQL reviewed, with the search for clock functions shown.
- `docker compose up -d --build` from an empty volume (`down -v` first): migrations applied, three demo users present (queried with `sqlcmd`, hashes not printed), `/health` returns `200`.
- Restart: the seed does not duplicate users.

## 8. `IsActive` (open item 4)

**Recommendation: do not add it in this step.**

- The MVP has no admin UI and no deactivation flow, so the flag could only be changed by hand in SQL. It would be an unused column, which "avoid speculative features" in `CLAUDE.md` advises against.
- Checking it per request would cost a database lookup on every call, for a scenario the MVP cannot produce.
- If it is omitted: close open item 4 as "no deactivation in the MVP", and add a known limitation: removing access requires a database change, and an issued token stays valid until it expires.
- If it is wanted anyway, the cheapest meaningful version is `IsActive bit NOT NULL DEFAULT 1`, checked at login only (step 5). That `DEFAULT` is a constant, not a clock function, so it does not conflict with the time rules.

## 9. Decisions needed before implementation

1. `datetime2(3)`, with truncation to milliseconds in the time provider: approve, or choose another precision.
2. Demo passwords in the seed source and the README: extend `CLAUDE.md` rule 2 with a second explicit exception ("demo account passwords for the Development seed, documented in the README"), or choose another approach.
3. `IsActive`: omit it and close open item 4 (recommended), or add it with a login-only check.

## 10. Planned commits (after approval)

1. Entities, configuration, `InitialCreate` migration, Development-only migrate-at-startup.
2. Test project with the database constraint tests.
3. Development-only demo seed, README demo accounts, `CLAUDE.md` rule 2 (if approved).
4. Commands, verification table, log entry.

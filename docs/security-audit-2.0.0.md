# Security review for BinaryCoffee.AnyDataBaseFluent 2.0.0

## Scope

The baseline is commit `9d94f1f` on master. The review covers the public builders, seven built-in providers, emitted scripts, package contents, dependency graph and CI definitions. The library produces text. A database or client is affected only if an application later executes that text. The review did not exercise any production database or review the permissions of consuming applications.

## Findings and remediations

| Priority | Finding in the baseline | Control in 2.0.0 | Evidence |
| --- | --- | --- | --- |
| High | Database, schema and table names were copied into SQL and client commands. Caller-controlled text could change the meaning of a script. | Validate each identifier as a bounded ASCII token. Apply provider-specific delimiters. Limit Firebird to an alias and psql to a single database name. Apply the same policy to newly implemented column, constraint and reference fields. | `ValidationTests.RejectsInvalidTokensAtEveryEntryPoint` and length boundaries for all providers |
| High | Column and constraint writers were empty. Generated definitions failed to express required integrity rules. | Generate typed columns and constraints, check identity requirements, emit table-level foreign keys, and reject unsupported combinations. | `ScriptTests.RendersEachDialect`, SQL snapshots, and insert tests against SQLite |
| Medium | Validation took place during output. Invalid tables could leave earlier statements in the destination. A missing resource could mask the table-name error. | Validate the complete builder graph before output. Return provider-specific errors for missing table names without loading an absent resource. | Tests with a valid first table and an invalid last table, plus per-provider exception tests |
| Medium | A single default schema and mutation of nested builders could target an unintended schema or reference. | Reserve the default dbo schema for SQL Server. Resolve inherited and explicit schemas during writing. Reject unsupported qualifiers. | `ScriptTests.SchemaInheritanceDoesNotMutateNestedDefinitions` |
| Medium | CI built older targets without regression tests or a dependency audit gate. | Use .NET 10, locked restores, a single HTTPS source, security analyzers, warnings as errors, read-only GitHub permissions and pinned Actions revisions. | `Directory.Build.props`, both pipelines, lock files and `eng/Test-Package.ps1` |

The earlier `WithExpression` stored free-form text but the writers did not emit it. The new implementation never forwards that text. It parses a bounded comparison against a signed integer, checks the owning column and renders the value with invariant culture. This is a preventive measure for the new renderer.

## Verification

- Build the solution in Release and run the tests with all .NET security rules enabled. Run `dotnet package list --vulnerable --include-transitive` after a locked restore. No known advisories were reported for the library or test dependencies during this review.
- Check the declared package ID, release notes, target assembly and runtime dependencies. Compare the packaged icon and README with the repository files. Install the local package with an empty package cache, compile both README examples and compare their output with the documented SQL.
- Execute representative schemas in SQLite, SQL Server LocalDB, PostgreSQL, Firebird, MySQL and Access. Verify inserts and constraint behavior or catalog metadata. Oracle is covered by generation tests only. Live checks outside SQLite are manual release checks.
- To reproduce the automated checks, run the development commands in the README and then `pwsh -File eng/Test-Package.ps1` from the repository root.

## Remaining responsibilities

Identifier validation limits syntax. Applications must independently authorize database and object selection, choose trusted client settings and output paths, limit the number of definitions and use least-privileged database roles. Keep the schema search path trusted and qualify names where supported. Use one builder per operation. Write to a temporary file and replace the destination only after closing the writer successfully when atomic replacement is required.

Validation does not inspect an existing catalog, database permissions, collations, engine settings, inter-table dependencies or the caller's custom code. Test the script against the target server version before deployment. The dependency result reflects the advisory data available at restore time.

The controls follow the [OWASP SQL injection prevention guidance](https://cheatsheetseries.owasp.org/cheatsheets/SQL_Injection_Prevention_Cheat_Sheet.html), [NuGet auditing guidance](https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages) and [GitHub Actions secure use guidance](https://docs.github.com/en/actions/reference/security/secure-use).

## 2.1.1

### Licensing and packaging

- Publish the [MIT License](https://github.com/stescobedo92/AnyDataBaseFluent/blob/v2.1.1/LICENSE) for the library and the optional `adbf` tool.
- Declare the MIT license in both package manifests and include the full license text in each package.
- Verify the license metadata and bundled files in CI. The public API and SQL output are unchanged.

## 2.1.0

### Schema generation

- Map model properties with typed lambda selectors and define typed literal defaults.
- Add composite primary, unique and foreign keys. Generate unique, multi-column and supported filtered indexes.
- Order tables by foreign keys, validate local key targets, reject cycles and stream asynchronously with cancellation.

### Schema tooling

- Compare schema definitions and capture increasing versions to generate forward and rollback SQL. Dropping tables or columns requires explicit opt-in.
- Read SQLite catalogs and common ADO.NET table and column metadata. Export validated JSON and compilable fluent C#.
- Package the optional adbf .NET tool separately. Validate, generate, compare, migrate and scaffold from the terminal.

### Compatibility

- Existing fluent interfaces remain unchanged. In-script references must match a primary or unique key. Cyclic table dependencies now fail before writing.
- Keep the core library dependency-free. The separate CLI includes Microsoft.Data.Sqlite for read-only catalog import.

## 2.0.0

### Breaking changes

- Target .NET 10 exclusively. Applications targeting .NET 6, 7 or 8 need to upgrade before installing this release.
- Pass individual, unquoted ASCII identifiers. Use separate schema arguments and a Firebird alias. Raw expressions, unsupported type and size combinations, and unsupported schema qualifiers now fail explicitly.
- The fluent interfaces remain available. Custom subclasses must use the new provider constructors and typed factories. Rendering is shared by the built-in providers.

### Security and correctness

- Validate database, schema, table, column, constraint and reference names before emitting SQL or client commands. Parse CHECK expressions as a single numeric comparison.
- Validate all table definitions before writing the first statement. Detect missing fields, conflicting constraints, duplicate names within a table and invalid identities.
- Emit columns, primary and foreign keys, uniqueness, nullability and supported checks for all seven dialects. Qualify references consistently and generate explicit InnoDB foreign keys for MySQL.
- Stream output without buffering the script. Reuse validation sets within each write and avoid changing child definitions during rendering.

### Packaging and verification

- Embed the Binary Coffee PNG and README with installation steps, two runnable examples and migration guidance.
- Add provider regression tests, SQLite integration checks, locked restores, transitive NuGet auditing and .NET security analyzers.
- Verify the package and run both README examples in GitHub Actions and Azure Pipelines.

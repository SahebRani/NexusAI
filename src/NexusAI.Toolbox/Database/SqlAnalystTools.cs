using System.Text.Json;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NexusAI.Core.Abstractions;
using Npgsql;

namespace NexusAI.Toolbox.Database;

/// <summary>
/// Safe SQL analysis tools - read-only SELECT queries only.
/// Supports both PostgreSQL and SQL Server via Dapper.
/// </summary>
public sealed class SqlAnalystTools(
    IConfiguration configuration,
    ILogger<SqlAnalystTools> logger) : IInvocableTool
{
    public string Name => "sql";
    public string Description => "SQL database analysis: schema exploration and safe SELECT queries";
    public string Category => "data";

    private string AnalysisConnectionString =>
        configuration.GetConnectionString("AnalysisDb") ?? string.Empty;

    private bool IsPostgres =>
        configuration.GetValue<string>("Database:Provider")?.ToLower() == "postgres";

    [AIFunction("sql_schema", "Get the database schema including tables, columns, and relationships")]
    public async Task<string> GetSchemaAsync(
        [System.ComponentModel.Description("Schema name to inspect (default: public for Postgres, dbo for SQL Server)")] string? schema = null,
        [System.ComponentModel.Description("Filter by specific table name (optional)")] string? tableName = null)
    {
        if (string.IsNullOrEmpty(AnalysisConnectionString))
            return JsonSerializer.Serialize(new { error = "No analysis database connection string configured." });

        try
        {
            if (IsPostgres)
                return await GetPostgresSchemaAsync(schema ?? "public", tableName);
            else
                return await GetSqlServerSchemaAsync(schema ?? "dbo", tableName);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Schema query failed.");
            return JsonSerializer.Serialize(new { error = ex.Message });
        }
    }

    [AIFunction("sql_query", "Execute a safe SELECT query on the database (read-only)")]
    public async Task<string> ExecuteQueryAsync(
        [System.ComponentModel.Description("The SELECT SQL query to execute (INSERT/UPDATE/DELETE not allowed)")] string query,
        [System.ComponentModel.Description("Maximum rows to return")] int maxRows = 100)
    {
        if (string.IsNullOrWhiteSpace(query))
            return JsonSerializer.Serialize(new { error = "Query cannot be empty." });

        // Safety: ensure only SELECT statements
        var trimmed = query.TrimStart().ToUpperInvariant();
        if (!trimmed.StartsWith("SELECT") && !trimmed.StartsWith("WITH") && !trimmed.StartsWith("EXPLAIN"))
        {
            logger.LogWarning("Attempted non-SELECT query via agent tool: {Query}", query[..Math.Min(100, query.Length)]);
            return JsonSerializer.Serialize(new
            {
                error = "Only SELECT, WITH (CTE), and EXPLAIN statements are permitted for safety.",
                attempted_query_type = trimmed.Split(' ')[0]
            });
        }

        if (string.IsNullOrEmpty(AnalysisConnectionString))
            return JsonSerializer.Serialize(new { error = "No analysis database connection string configured." });

        try
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            IEnumerable<dynamic> results;

            if (IsPostgres)
            {
                await using var conn = new NpgsqlConnection(AnalysisConnectionString);
                results = await conn.QueryAsync(
                    new CommandDefinition(query, commandTimeout: 30));
            }
            else
            {
                await using var conn = new SqlConnection(AnalysisConnectionString);
                results = await conn.QueryAsync(query, commandTimeout: 30);
            }

            sw.Stop();

            var resultList = results.Take(maxRows).ToList();
            var truncated = resultList.Count >= maxRows;

            return JsonSerializer.Serialize(new
            {
                success = true,
                row_count = resultList.Count,
                truncated,
                max_rows = maxRows,
                execution_ms = sw.ElapsedMilliseconds,
                columns = resultList.FirstOrDefault() is IDictionary<string, object> firstRow
                    ? firstRow.Keys.ToList()
                    : [],
                data = resultList
            }, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "SQL query execution failed.");
            return JsonSerializer.Serialize(new
            {
                success = false,
                error = ex.Message,
                query_snippet = query[..Math.Min(200, query.Length)]
            });
        }
    }

    [AIFunction("sql_analyze", "Get statistics and row counts for database tables")]
    public async Task<string> AnalyzeTableAsync(
        [System.ComponentModel.Description("Table name to analyze")] string tableName,
        [System.ComponentModel.Description("Schema name")] string schema = "public")
    {
        if (string.IsNullOrEmpty(AnalysisConnectionString))
            return JsonSerializer.Serialize(new { error = "No analysis database connection string configured." });

        try
        {
            if (IsPostgres)
            {
                await using var conn = new NpgsqlConnection(AnalysisConnectionString);

                var rowCount = await conn.ExecuteScalarAsync<long>(
                    $"SELECT COUNT(*) FROM {schema}.{tableName}");

                var stats = await conn.QueryAsync(
                    $"""
                    SELECT 
                        column_name,
                        data_type,
                        is_nullable,
                        column_default
                    FROM information_schema.columns
                    WHERE table_schema = @schema AND table_name = @table
                    ORDER BY ordinal_position
                    """,
                    new { schema, table = tableName });

                return JsonSerializer.Serialize(new
                {
                    table = $"{schema}.{tableName}",
                    row_count = rowCount,
                    columns = stats
                }, new JsonSerializerOptions { WriteIndented = true });
            }

            return JsonSerializer.Serialize(new { error = "SQL Server analysis not implemented yet." });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message });
        }
    }

    // ─── Private helpers ──────────────────────────────────────────────────

    private async Task<string> GetPostgresSchemaAsync(string schema, string? tableName)
    {
        await using var conn = new NpgsqlConnection(AnalysisConnectionString);

        var tableFilter = tableName is not null ? "AND t.table_name = @tableName" : string.Empty;

        var query = $"""
            SELECT 
                t.table_name,
                c.column_name,
                c.data_type,
                c.is_nullable,
                c.column_default,
                c.character_maximum_length,
                COALESCE(
                    (SELECT string_agg(tc.constraint_type, ', ')
                     FROM information_schema.table_constraints tc
                     JOIN information_schema.constraint_column_usage ccu 
                         ON tc.constraint_name = ccu.constraint_name
                     WHERE ccu.table_name = t.table_name 
                     AND ccu.column_name = c.column_name), 
                    ''
                ) as constraints
            FROM information_schema.tables t
            JOIN information_schema.columns c ON c.table_name = t.table_name AND c.table_schema = t.table_schema
            WHERE t.table_schema = @schema
            AND t.table_type = 'BASE TABLE'
            {tableFilter}
            ORDER BY t.table_name, c.ordinal_position
            """;

        var rows = await conn.QueryAsync(query, new { schema, tableName });

        var tables = rows
            .GroupBy(r => r.table_name)
            .Select(g => new
            {
                table = g.Key,
                columns = g.Select(c => new
                {
                    name = c.column_name,
                    type = c.data_type,
                    nullable = c.is_nullable == "YES",
                    default_value = c.column_default,
                    max_length = c.character_maximum_length,
                    constraints = c.constraints
                }).ToList()
            })
            .ToList();

        return JsonSerializer.Serialize(new
        {
            database_type = "PostgreSQL",
            schema,
            table_count = tables.Count,
            tables
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    private async Task<string> GetSqlServerSchemaAsync(string schema, string? tableName)
    {
        await using var conn = new SqlConnection(AnalysisConnectionString);

        var tableFilter = tableName is not null ? "AND TABLE_NAME = @tableName" : string.Empty;

        var query = $"""
            SELECT 
                TABLE_NAME as table_name,
                COLUMN_NAME as column_name,
                DATA_TYPE as data_type,
                IS_NULLABLE as is_nullable,
                COLUMN_DEFAULT as column_default,
                CHARACTER_MAXIMUM_LENGTH as character_maximum_length
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_SCHEMA = @schema
            {tableFilter}
            ORDER BY TABLE_NAME, ORDINAL_POSITION
            """;

        var rows = await conn.QueryAsync(query, new { schema, tableName });

        var tables = rows
            .GroupBy(r => (string)r.table_name)
            .Select(g => new
            {
                table = g.Key,
                columns = g.Select(c => new
                {
                    name = c.column_name,
                    type = c.data_type,
                    nullable = c.is_nullable == "YES",
                    default_value = c.column_default,
                    max_length = c.character_maximum_length
                }).ToList()
            })
            .ToList();

        return JsonSerializer.Serialize(new
        {
            database_type = "SQL Server",
            schema,
            table_count = tables.Count,
            tables
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    public async Task<ToolResult> InvokeAsync(ToolInvocation invocation, CancellationToken ct = default)
    {
        var result = invocation.ToolName switch
        {
            "sql_schema" => await GetSchemaAsync(
                invocation.Parameters.GetValueOrDefault("schema")?.ToString(),
                invocation.Parameters.GetValueOrDefault("tableName")?.ToString()),
            "sql_query" => await ExecuteQueryAsync(
                invocation.Parameters.GetValueOrDefault("query")?.ToString() ?? string.Empty,
                int.TryParse(invocation.Parameters.GetValueOrDefault("maxRows")?.ToString(), out var mr) ? mr : 100),
            "sql_analyze" => await AnalyzeTableAsync(
                invocation.Parameters.GetValueOrDefault("tableName")?.ToString() ?? string.Empty,
                invocation.Parameters.GetValueOrDefault("schema")?.ToString() ?? "public"),
            _ => JsonSerializer.Serialize(new { error = $"Unknown SQL tool: {invocation.ToolName}" })
        };

        return ToolResult.Ok(result);
    }
}

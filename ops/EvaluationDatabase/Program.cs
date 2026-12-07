using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

try { await Execute(args.Single()); }
catch (Exception ex)
{
    // Keep data, connection strings and SQL parameters out of workflow logs.
    Console.Error.WriteLine($"Database operation failed ({ex.GetType().Name}, SQL {(ex as SqlException)?.Number}).");
    Environment.ExitCode = 1;
}

static async Task Execute(string action)
{
    string Setting(string key) => Environment.GetEnvironmentVariable(key) ?? throw new ArgumentException(key);
    if (action == "migrate")
    {
        using var db = new Store(new DbContextOptionsBuilder<Store>().UseSqlServer(Setting("TARGET_CONNECTION")).Options);
        await db.Database.MigrateAsync();
        return;
    }
    // Parents precede children on insert (reverse this order on delete).
    string[] tables = ["__EFMigrationsHistory", "AspNetRoles", "AspNetUsers", "Preferences", "Programmes",
        "Alerts", "AspNetUserClaims", "AspNetUserLogins", "AspNetUserRoles", "AspNetUserTokens",
        "AspNetRoleClaims", "Tickets"];
    await using var source = new SqlConnection(Setting("SOURCE_CONNECTION"));
    await source.OpenAsync();
    using var readTx = source.BeginTransaction(IsolationLevel.Serializable);
    var sourceData = await Snapshot(source, readTx, tables);
    string sourceHash = Digest(sourceData);
    if (action == "digest") { Console.WriteLine(sourceHash); return; }
    if (action != "copy") throw new ArgumentException("action");
    await using var target = new SqlConnection(Setting("TARGET_CONNECTION"));
    await target.OpenAsync();
    if (source.DataSource == target.DataSource && source.Database == target.Database) throw new InvalidOperationException();
    using var writeTx = target.BeginTransaction(IsolationLevel.Serializable);
    var previous = await Snapshot(target, writeTx, tables);
    var targetHash = Digest(previous);
    if (sourceHash != targetHash)
    {
        var expected = Setting("EXPECTED_TARGET");
        if (expected == "empty" ? previous.Skip(1).Any(t => t.Rows.Count != 0) : targetHash != expected)
            throw new InvalidOperationException("Destination changed");
        if (Digest(sourceData.Take(1)) != Digest(previous.Take(1))) throw new InvalidOperationException("Schema versions differ");
        foreach (var t in tables.Skip(1).Reverse())
            await new SqlCommand($"DELETE FROM dbo.[{t}]", target, writeTx).ExecuteNonQueryAsync();
        foreach (var rows in sourceData.Skip(1))
        {
            using var bulk = new SqlBulkCopy(target, SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.KeepNulls |
                SqlBulkCopyOptions.KeepIdentity, writeTx) { DestinationTableName = $"dbo.[{rows.TableName}]" };
            foreach (DataColumn column in rows.Columns) bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
            await bulk.WriteToServerAsync(rows);
        }
        var copied = await Snapshot(target, writeTx, tables);
        if (Digest(copied) != sourceHash) throw new InvalidOperationException("Data verification failed");
        // Preserve identity high-water marks when historical rows have been deleted.
        foreach (var table in tables)
        {
            var seed = await new SqlCommand("SELECT CONVERT(bigint,last_value) FROM sys.identity_columns WHERE object_id=OBJECT_ID('dbo.[" + table + "]')",source,readTx).ExecuteScalarAsync();
            if (seed is long n) await new SqlCommand($"DBCC CHECKIDENT ('dbo.[{table}]', RESEED, {n}) WITH NO_INFOMSGS",target,writeTx).ExecuteNonQueryAsync();
        }
    }
    writeTx.Commit();
    readTx.Commit();
    Console.WriteLine(sourceHash);
}

static async Task<List<DataTable>> Snapshot(SqlConnection c, SqlTransaction tx, string[] tables)
{
    var present = new HashSet<string>();
    using (var r = await new SqlCommand("SELECT name FROM sys.tables WHERE schema_id=SCHEMA_ID('dbo')",c,tx).ExecuteReaderAsync())
        while (await r.ReadAsync()) present.Add(r.GetString(0));
    if (!present.SetEquals(tables)) throw new InvalidOperationException("Unexpected schema");
    var data = new List<DataTable>();
    foreach (var table in tables)
    {
        var order = (string?)await new SqlCommand($"""
            SELECT STRING_AGG(CONVERT(nvarchar(max), QUOTENAME(c.name)), ',') WITHIN GROUP (ORDER BY k.key_ordinal)
            FROM sys.indexes i JOIN sys.index_columns k ON k.object_id=i.object_id AND k.index_id=i.index_id
            JOIN sys.columns c ON c.object_id=k.object_id AND c.column_id=k.column_id
            WHERE i.object_id=OBJECT_ID('dbo.[{table}]') AND i.is_primary_key=1 AND k.key_ordinal>0
            """,c,tx).ExecuteScalarAsync();
        if (string.IsNullOrEmpty(order)) throw new InvalidOperationException("Missing primary key");
        using var reader = await new SqlCommand($"SELECT * FROM dbo.[{table}] WITH (HOLDLOCK) ORDER BY {order}",c,tx).ExecuteReaderAsync();
        var rows = new DataTable(table);
        rows.Load(reader);
        data.Add(rows);
    }
    return data;
}

static string Digest(IEnumerable<DataTable> data)
{
    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    void Add(object value) => hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(value));
    foreach (var table in data)
    {
        Add(table.TableName);
        Add(table.Columns.Cast<DataColumn>().Select(c => new[] { c.ColumnName, c.DataType.Name }).ToArray());
        foreach (DataRow row in table.Rows) Add(row.ItemArray.Select(v => v == DBNull.Value ? null : v).ToArray());
    }
    return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
}

using Lab06.Shared.Protocol;
using Microsoft.Data.Sqlite;

namespace Lab06.Server.Data;

// Callers must serialize writes (InventoryService holds a single write lock).
public sealed class InventoryRepository(string databasePath)
{
    private const string STATUS_APPLIED = "APPLIED";
    private const string STATUS_CONFLICT = "CONFLICT";

    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = databasePath,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Pooling = false,
    }.ToString();

    public void Initialize()
    {
        using var connection = Open();
        Execute(connection, null, "PRAGMA journal_mode = WAL;");
        Execute(connection, null, """
            CREATE TABLE IF NOT EXISTS Products (
                sku     TEXT    PRIMARY KEY,
                name    TEXT    NOT NULL,
                qty     INTEGER NOT NULL,
                version INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Transactions (
                tx_id            TEXT    PRIMARY KEY,
                type             TEXT    NOT NULL,
                branch_id        TEXT    NOT NULL,
                sku              TEXT    NOT NULL REFERENCES Products(sku),
                delta            INTEGER NULL,
                new_name         TEXT    NULL,
                base_version     INTEGER NULL,
                status           TEXT    NOT NULL,
                client_timestamp INTEGER NOT NULL,
                received_at      TEXT    NOT NULL
            );

            CREATE TABLE IF NOT EXISTS ConflictLog (
                id             INTEGER PRIMARY KEY AUTOINCREMENT,
                tx_id          TEXT    NOT NULL,
                sku            TEXT    NOT NULL,
                branch_id      TEXT    NOT NULL,
                local_name     TEXT    NOT NULL,
                server_name    TEXT    NOT NULL,
                base_version   INTEGER NOT NULL,
                server_version INTEGER NOT NULL,
                logged_at      TEXT    NOT NULL
            );
            """);

        using var count = Command(connection, null, "SELECT COUNT(*) FROM Products;");
        if (Convert.ToInt64(count.ExecuteScalar()) == 0)
        {
            Seed(connection);
        }
    }

    public IReadOnlyList<ProductDto> GetAllProducts()
    {
        using var connection = Open();
        using var command = Command(connection, null, "SELECT sku, name, qty, version FROM Products ORDER BY sku;");
        using var reader = command.ExecuteReader();
        var products = new List<ProductDto>();
        while (reader.Read())
        {
            products.Add(ReadProduct(reader));
        }

        return products;
    }

    public ApplyResult ApplyInventory(TxInventoryPayload tx)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        if (FindTransactionStatus(connection, transaction, tx.TxId) is not null)
        {
            return new ApplyResult(ApplyOutcome.Duplicate, FindProduct(connection, transaction, tx.Sku));
        }

        if (FindProduct(connection, transaction, tx.Sku) is null)
        {
            return ApplyResult.Rejected($"Unknown sku {tx.Sku}.");
        }

        // Insert and stock update commit together: a crash can never leave one without the other.
        InsertTransaction(connection, transaction, tx.TxId, MessageTypes.TX_INVENTORY, tx.BranchId, tx.Sku,
            tx.Delta, newName: null, baseVersion: null, STATUS_APPLIED, tx.Timestamp);
        using (var update = Command(connection, transaction,
            "UPDATE Products SET qty = qty + $delta WHERE sku = $sku;",
            ("$delta", tx.Delta), ("$sku", tx.Sku)))
        {
            update.ExecuteNonQuery();
        }

        var updated = FindProduct(connection, transaction, tx.Sku);
        transaction.Commit();
        return new ApplyResult(ApplyOutcome.Applied, updated, HasChanged: true);
    }

    public ApplyResult ApplyRename(UpdateNamePayload tx)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        var existingStatus = FindTransactionStatus(connection, transaction, tx.TxId);
        if (existingStatus is not null)
        {
            // A resent conflicting rename gets the same CONFLICT answer again, never a late apply.
            var outcome = existingStatus == STATUS_CONFLICT ? ApplyOutcome.Conflict : ApplyOutcome.Duplicate;
            return new ApplyResult(outcome, FindProduct(connection, transaction, tx.Sku));
        }

        var product = FindProduct(connection, transaction, tx.Sku);
        if (product is null)
        {
            return ApplyResult.Rejected($"Unknown sku {tx.Sku}.");
        }

        var newName = tx.NewName.Trim();
        if (product.Name == newName)
        {
            InsertRename(connection, transaction, tx, newName, STATUS_APPLIED);
            transaction.Commit();
            return new ApplyResult(ApplyOutcome.Applied, product);
        }

        if (tx.BaseVersion != product.Version)
        {
            InsertRename(connection, transaction, tx, newName, STATUS_CONFLICT);
            InsertConflictLog(connection, transaction, tx, newName, product);
            transaction.Commit();
            return new ApplyResult(ApplyOutcome.Conflict, product);
        }

        using (var update = Command(connection, transaction,
            "UPDATE Products SET name = $name, version = version + 1 WHERE sku = $sku;",
            ("$name", newName), ("$sku", tx.Sku)))
        {
            update.ExecuteNonQuery();
        }

        InsertRename(connection, transaction, tx, newName, STATUS_APPLIED);
        var renamed = FindProduct(connection, transaction, tx.Sku);
        transaction.Commit();
        return new ApplyResult(ApplyOutcome.Applied, renamed, HasChanged: true);
    }

    private void Seed(SqliteConnection connection)
    {
        using var transaction = connection.BeginTransaction();
        (string Sku, string Name, int Qty)[] seed =
        [
            ("SKU-100", "But bi", 50),
            ("SKU-200", "Vo o li", 100),
            ("SKU-300", "Thuoc ke", 30),
        ];
        foreach (var (sku, name, qty) in seed)
        {
            using var insert = Command(connection, transaction,
                "INSERT INTO Products (sku, name, qty, version) VALUES ($sku, $name, $qty, 1);",
                ("$sku", sku), ("$name", name), ("$qty", qty));
            insert.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static string? FindTransactionStatus(SqliteConnection connection, SqliteTransaction transaction, string txId)
    {
        using var command = Command(connection, transaction,
            "SELECT status FROM Transactions WHERE tx_id = $txId;", ("$txId", txId));
        return command.ExecuteScalar() as string;
    }

    private static ProductDto? FindProduct(SqliteConnection connection, SqliteTransaction transaction, string sku)
    {
        using var command = Command(connection, transaction,
            "SELECT sku, name, qty, version FROM Products WHERE sku = $sku;", ("$sku", sku));
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadProduct(reader) : null;
    }

    private static void InsertRename(
        SqliteConnection connection, SqliteTransaction transaction, UpdateNamePayload tx, string newName, string status) =>
        InsertTransaction(connection, transaction, tx.TxId, MessageTypes.UPDATE_NAME, tx.BranchId, tx.Sku,
            delta: null, newName, tx.BaseVersion, status, tx.Timestamp);

    private static void InsertTransaction(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string txId,
        string type,
        string branchId,
        string sku,
        int? delta,
        string? newName,
        int? baseVersion,
        string status,
        long clientTimestamp)
    {
        using var command = Command(connection, transaction, """
            INSERT INTO Transactions
                (tx_id, type, branch_id, sku, delta, new_name, base_version, status, client_timestamp, received_at)
            VALUES
                ($txId, $type, $branchId, $sku, $delta, $newName, $baseVersion, $status, $clientTimestamp, $receivedAt);
            """,
            ("$txId", txId), ("$type", type), ("$branchId", branchId), ("$sku", sku),
            ("$delta", delta), ("$newName", newName), ("$baseVersion", baseVersion),
            ("$status", status), ("$clientTimestamp", clientTimestamp), ("$receivedAt", Now()));
        command.ExecuteNonQuery();
    }

    private static void InsertConflictLog(
        SqliteConnection connection, SqliteTransaction transaction, UpdateNamePayload tx, string localName, ProductDto current)
    {
        using var command = Command(connection, transaction, """
            INSERT INTO ConflictLog
                (tx_id, sku, branch_id, local_name, server_name, base_version, server_version, logged_at)
            VALUES
                ($txId, $sku, $branchId, $localName, $serverName, $baseVersion, $serverVersion, $loggedAt);
            """,
            ("$txId", tx.TxId), ("$sku", tx.Sku), ("$branchId", tx.BranchId), ("$localName", localName),
            ("$serverName", current.Name), ("$baseVersion", tx.BaseVersion),
            ("$serverVersion", current.Version), ("$loggedAt", Now()));
        command.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        Execute(connection, null, "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;");
        return connection;
    }

    private static void Execute(SqliteConnection connection, SqliteTransaction? transaction, string sql)
    {
        using var command = Command(connection, transaction, sql);
        command.ExecuteNonQuery();
    }

    private static SqliteCommand Command(
        SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }

    private static ProductDto ReadProduct(SqliteDataReader reader) =>
        new(reader.GetString(0), reader.GetString(1), reader.GetInt32(2), reader.GetInt32(3));

    private static string Now() => DateTime.UtcNow.ToString("O");
}

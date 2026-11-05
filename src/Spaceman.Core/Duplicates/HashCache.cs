using Microsoft.Data.Sqlite;

namespace Spaceman.Core.Duplicates;

/// <summary>A remembered checksum of a file as it was at a certain size and modification time.</summary>
/// <param name="Kind">"partial" (start and end of the file) or "full" (whole file).</param>
public readonly record struct HashCacheEntry(string Path, long Size, long ModifiedTicks, string Algorithm, string Kind, string Hash);

/// <summary>Remembers checksums between runs, so unchanged files do not have to be read again.</summary>
public interface IHashCache
{
    /// <summary>Returns the stored hash only if path, kind, algorithm, size and modification time all match.</summary>
    bool TryGet(string path, long size, long modifiedTicks, string algorithm, string kind, out string hash);

    void Store(IEnumerable<HashCacheEntry> entries);
}

/// <summary>Hash cache in a SQLite file. Safe to use from several threads.</summary>
public sealed class SqliteHashCache : IHashCache, IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly object _gate = new();

    public SqliteHashCache(string filePath)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        _connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = filePath, Pooling = false }.ToString());
        _connection.Open();
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS hashes (
                path TEXT NOT NULL COLLATE NOCASE,
                kind TEXT NOT NULL,
                algo TEXT NOT NULL,
                size INTEGER NOT NULL,
                mtime INTEGER NOT NULL,
                hash TEXT NOT NULL,
                PRIMARY KEY (path, kind, algo)
            );
            """;
        cmd.ExecuteNonQuery();
    }

    public bool TryGet(string path, long size, long modifiedTicks, string algorithm, string kind, out string hash)
    {
        lock (_gate)
        {
            using var cmd = _connection.CreateCommand();
            cmd.CommandText = "SELECT hash FROM hashes WHERE path = $p AND kind = $k AND algo = $a AND size = $s AND mtime = $m";
            cmd.Parameters.AddWithValue("$p", path);
            cmd.Parameters.AddWithValue("$k", kind);
            cmd.Parameters.AddWithValue("$a", algorithm);
            cmd.Parameters.AddWithValue("$s", size);
            cmd.Parameters.AddWithValue("$m", modifiedTicks);
            if (cmd.ExecuteScalar() is string found)
            {
                hash = found;
                return true;
            }
        }

        hash = string.Empty;
        return false;
    }

    public void Store(IEnumerable<HashCacheEntry> entries)
    {
        lock (_gate)
        {
            using var transaction = _connection.BeginTransaction();
            using var cmd = _connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText =
                "INSERT OR REPLACE INTO hashes(path, kind, algo, size, mtime, hash) VALUES($p, $k, $a, $s, $m, $h)";
            var p = cmd.Parameters.Add("$p", SqliteType.Text);
            var k = cmd.Parameters.Add("$k", SqliteType.Text);
            var a = cmd.Parameters.Add("$a", SqliteType.Text);
            var s = cmd.Parameters.Add("$s", SqliteType.Integer);
            var m = cmd.Parameters.Add("$m", SqliteType.Integer);
            var h = cmd.Parameters.Add("$h", SqliteType.Text);
            foreach (var entry in entries)
            {
                p.Value = entry.Path;
                k.Value = entry.Kind;
                a.Value = entry.Algorithm;
                s.Value = entry.Size;
                m.Value = entry.ModifiedTicks;
                h.Value = entry.Hash;
                cmd.ExecuteNonQuery();
            }

            transaction.Commit();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _connection.Dispose();
        }
    }
}

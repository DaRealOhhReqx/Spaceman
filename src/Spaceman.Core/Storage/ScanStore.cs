using Microsoft.Data.Sqlite;
using Spaceman.Core.Model;
using Spaceman.Core.Scanning;

namespace Spaceman.Core.Storage;

/// <summary>Saves a scan to a SQLite file and loads it again, so large scans do not have to be repeated.</summary>
public static class ScanStore
{
    private const string SchemaVersion = "2";

    public static void Save(string filePath, ScanResult result)
    {
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }

        using var connection = Open(filePath);
        Execute(connection, "PRAGMA journal_mode=OFF");
        Execute(connection, "PRAGMA synchronous=OFF");
        Execute(connection, """
            CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE errors (path TEXT NOT NULL, message TEXT NOT NULL);
            CREATE TABLE nodes (
                id INTEGER PRIMARY KEY,
                parent_id INTEGER NULL,
                name TEXT NOT NULL,
                is_dir INTEGER NOT NULL,
                size INTEGER NOT NULL,
                files INTEGER NOT NULL,
                dirs INTEGER NOT NULL,
                created INTEGER NOT NULL,
                modified INTEGER NOT NULL,
                accessed INTEGER NOT NULL,
                attrs INTEGER NOT NULL,
                flags INTEGER NOT NULL,
                owner INTEGER NOT NULL DEFAULT -1
            );
            CREATE TABLE owners (id INTEGER PRIMARY KEY, sid TEXT NOT NULL, name TEXT NOT NULL);
            """);

        using var transaction = connection.BeginTransaction();

        void Meta(string key, string value)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "INSERT INTO meta(key, value) VALUES($k, $v)";
            cmd.Parameters.AddWithValue("$k", key);
            cmd.Parameters.AddWithValue("$v", value);
            cmd.ExecuteNonQuery();
        }

        Meta("version", SchemaVersion);
        Meta("source", result.Source);
        Meta("started_utc_ticks", result.StartedUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Meta("duration_ticks", result.Duration.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Meta("cancelled", result.Cancelled ? "1" : "0");

        foreach (var error in result.Errors)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "INSERT INTO errors(path, message) VALUES($p, $m)";
            cmd.Parameters.AddWithValue("$p", error.Path);
            cmd.Parameters.AddWithValue("$m", error.Message);
            cmd.ExecuteNonQuery();
        }

        for (var i = 0; i < result.Owners.Count; i++)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "INSERT INTO owners(id, sid, name) VALUES($i, $s, $n)";
            cmd.Parameters.AddWithValue("$i", (long)i);
            cmd.Parameters.AddWithValue("$s", result.Owners[i].Sid);
            cmd.Parameters.AddWithValue("$n", result.Owners[i].Name);
            cmd.ExecuteNonQuery();
        }

        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText =
            "INSERT INTO nodes(id, parent_id, name, is_dir, size, files, dirs, created, modified, accessed, attrs, flags, owner) " +
            "VALUES($id, $parent, $name, $dir, $size, $files, $dirs, $created, $modified, $accessed, $attrs, $flags, $owner)";

        SqliteParameter Param(string name)
        {
            var p = insert.CreateParameter();
            p.ParameterName = name;
            insert.Parameters.Add(p);
            return p;
        }

        var pId = Param("$id");
        var pParent = Param("$parent");
        var pName = Param("$name");
        var pDir = Param("$dir");
        var pSize = Param("$size");
        var pFiles = Param("$files");
        var pDirs = Param("$dirs");
        var pCreated = Param("$created");
        var pModified = Param("$modified");
        var pAccessed = Param("$accessed");
        var pAttrs = Param("$attrs");
        var pFlags = Param("$flags");
        var pOwner = Param("$owner");

        // Pre-order numbering: a parent always has a smaller id than its children.
        long nextId = 1;
        var stack = new Stack<(Node Node, long ParentId)>();
        stack.Push((result.Root, 0));
        while (stack.Count > 0)
        {
            var (node, parentId) = stack.Pop();
            var id = nextId++;

            pId.Value = id;
            pParent.Value = parentId == 0 ? DBNull.Value : parentId;
            pName.Value = node.Name;
            pDir.Value = node.IsDirectory ? 1L : 0L;
            pSize.Value = node.Size;
            pFiles.Value = node.FileCount;
            pDirs.Value = node.DirectoryCount;
            pCreated.Value = node.Created.Ticks;
            pModified.Value = node.Modified.Ticks;
            pAccessed.Value = node.Accessed.Ticks;
            pAttrs.Value = (long)node.Attributes;
            pFlags.Value = (long)node.Flags;
            pOwner.Value = (long)node.OwnerId;
            insert.ExecuteNonQuery();

            var children = node.Children;
            for (var i = children.Count - 1; i >= 0; i--)
            {
                stack.Push((children[i], id));
            }
        }

        transaction.Commit();
    }

    public static ScanResult Load(string filePath)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("Scan file not found.", filePath);
        }

        using var connection = Open(filePath);

        var meta = new Dictionary<string, string>();
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT key, value FROM meta";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                meta[reader.GetString(0)] = reader.GetString(1);
            }
        }

        var errors = new List<ScanError>();
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT path, message FROM errors";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                errors.Add(new ScanError(reader.GetString(0), reader.GetString(1)));
            }
        }

        // Files written by version 1 have neither an owners table nor an owner column.
        var owners = new List<OwnerInfo>();
        if (TableExists(connection, "owners"))
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT sid, name FROM owners ORDER BY id";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                owners.Add(new OwnerInfo(reader.GetString(0), reader.GetString(1)));
            }
        }

        var hasOwnerColumn = ColumnExists(connection, "nodes", "owner");
        var nodes = new List<Node>();
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText =
                "SELECT id, parent_id, name, is_dir, size, files, dirs, created, modified, accessed, attrs, flags" +
                (hasOwnerColumn ? ", owner" : string.Empty) +
                " FROM nodes ORDER BY id";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var parent = reader.IsDBNull(1) ? null : nodes[(int)reader.GetInt64(1) - 1];
                var node = new Node(reader.GetString(2), reader.GetInt64(3) != 0, parent)
                {
                    Size = reader.GetInt64(4),
                    FileCount = reader.GetInt64(5),
                    DirectoryCount = reader.GetInt64(6),
                    Created = new DateTime(reader.GetInt64(7), DateTimeKind.Utc),
                    Modified = new DateTime(reader.GetInt64(8), DateTimeKind.Utc),
                    Accessed = new DateTime(reader.GetInt64(9), DateTimeKind.Utc),
                    Attributes = (FileAttributes)reader.GetInt64(10),
                    Flags = (NodeFlags)reader.GetInt64(11),
                    OwnerId = hasOwnerColumn ? (int)reader.GetInt64(12) : -1,
                };
                parent?.AddChild(node);
                nodes.Add(node);
            }
        }

        if (nodes.Count == 0)
        {
            throw new InvalidDataException("The scan file contains no data.");
        }

        return new ScanResult
        {
            Root = nodes[0],
            Source = meta.GetValueOrDefault("source", nodes[0].Name),
            StartedUtc = new DateTime(long.Parse(meta.GetValueOrDefault("started_utc_ticks", "0"), System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc),
            Duration = TimeSpan.FromTicks(long.Parse(meta.GetValueOrDefault("duration_ticks", "0"), System.Globalization.CultureInfo.InvariantCulture)),
            Cancelled = meta.GetValueOrDefault("cancelled", "0") == "1",
            Errors = errors,
            Owners = owners,
        };
    }

    private static SqliteConnection Open(string filePath)
    {
        var builder = new SqliteConnectionStringBuilder { DataSource = filePath, Pooling = false };
        var connection = new SqliteConnection(builder.ToString());
        connection.Open();
        return connection;
    }

    private static bool TableExists(SqliteConnection connection, string table)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $name";
        cmd.Parameters.AddWithValue("$name", table);
        return cmd.ExecuteScalar() is not null;
    }

    private static bool ColumnExists(SqliteConnection connection, string table, string column)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info({table})"; // table is a constant of this class, never user input
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}

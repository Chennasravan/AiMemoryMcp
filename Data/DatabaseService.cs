using Microsoft.Data.Sqlite;
using AiMemoryMcp.Models;

namespace AiMemoryMcp.Data;

public static class DatabaseService
{
    private static readonly string DbPath = ResolveDbPath();
    private static readonly bool IsEnvDbPathConfigured =
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AI_MEMORY_DB_PATH"));

    private static string ConnectionString => $"Data Source={DbPath}";

    private static string ResolveDbPath()
    {
        var configuredPath = Environment.GetEnvironmentVariable("AI_MEMORY_DB_PATH");
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            var expandedPath = ExpandHome(configuredPath.Trim());
            var directory = Path.GetDirectoryName(expandedPath);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);
            return expandedPath;
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".ai_memory.db"
        );
    }

    private static string ExpandHome(string path)
    {
        if (!path.StartsWith("~/"))
            return path;

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, path[2..]);
    }

    public static void Initialize()
    {
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS responses (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                question   TEXT NOT NULL,
                answer     TEXT NOT NULL,
                source_ai  TEXT DEFAULT 'unknown',
                tags       TEXT DEFAULT '',
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_source ON responses(source_ai);
            CREATE INDEX IF NOT EXISTS idx_created ON responses(created_at);

            CREATE TABLE IF NOT EXISTS attachments (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                response_id INTEGER NOT NULL,
                file_name   TEXT NOT NULL,
                file_type   TEXT NOT NULL,
                file_size   INTEGER NOT NULL,
                data        BLOB NOT NULL,
                created_at  TEXT NOT NULL,
                FOREIGN KEY (response_id) REFERENCES responses(id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS idx_attach_response ON attachments(response_id);
        """;
        // Enable foreign key enforcement for CASCADE deletes
        using var pragmaCmd = conn.CreateCommand();
        pragmaCmd.CommandText = "PRAGMA foreign_keys = ON;";
        pragmaCmd.ExecuteNonQuery();
        cmd.ExecuteNonQuery();
    }

    public static string GetConfigSummary()
    {
        var source = IsEnvDbPathConfigured
            ? "AI_MEMORY_DB_PATH"
            : "default (~/.ai_memory.db)";
        return $"Database path: {DbPath}\nPath source: {source}";
    }

    public static string Save(string question, string answer, string sourceAi, string tags)
    {
        SaveAndReturnId(question, answer, sourceAi, tags);
        return "✅ Response saved successfully!";
    }

    public static long SaveAndReturnId(string question, string answer, string sourceAi, string tags)
    {
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO responses (question, answer, source_ai, tags, created_at)
            VALUES ($q, $a, $s, $t, $d);
            SELECT last_insert_rowid();
        """;
        cmd.Parameters.AddWithValue("$q", question);
        cmd.Parameters.AddWithValue("$a", answer);
        cmd.Parameters.AddWithValue("$s", sourceAi);
        cmd.Parameters.AddWithValue("$t", tags);
        cmd.Parameters.AddWithValue("$d", DateTime.UtcNow.ToString("o"));
        return (long)cmd.ExecuteScalar()!;
    }

    public static long SaveAttachment(int responseId, string fileName, string fileType, byte[] data)
    {
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO attachments (response_id, file_name, file_type, file_size, data, created_at)
            VALUES ($rid, $fn, $ft, $fs, $d, $ca);
            SELECT last_insert_rowid();
        """;
        cmd.Parameters.AddWithValue("$rid", responseId);
        cmd.Parameters.AddWithValue("$fn", fileName);
        cmd.Parameters.AddWithValue("$ft", fileType);
        cmd.Parameters.AddWithValue("$fs", data.Length);
        cmd.Parameters.AddWithValue("$d", data);
        cmd.Parameters.AddWithValue("$ca", DateTime.UtcNow.ToString("o"));
        return (long)cmd.ExecuteScalar()!;
    }

    public static List<AttachmentEntry> GetAttachmentsByResponseId(int responseId)
    {
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, response_id, file_name, file_type, file_size, created_at
            FROM attachments
            WHERE response_id = $rid
            ORDER BY id
        """;
        cmd.Parameters.AddWithValue("$rid", responseId);

        var results = new List<AttachmentEntry>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            results.Add(new AttachmentEntry
            {
                Id         = reader.GetInt32(0),
                ResponseId = reader.GetInt32(1),
                FileName   = reader.GetString(2),
                FileType   = reader.GetString(3),
                FileSize   = reader.GetInt64(4),
                CreatedAt  = reader.GetString(5)
            });
        }
        return results;
    }

    public static byte[]? GetAttachmentData(int attachmentId)
    {
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT data FROM attachments WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", attachmentId);
        var result = cmd.ExecuteScalar();
        return result as byte[];
    }

    public static AttachmentEntry? GetAttachmentInfo(int attachmentId)
    {
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, response_id, file_name, file_type, file_size, created_at
            FROM attachments
            WHERE id = $id
        """;
        cmd.Parameters.AddWithValue("$id", attachmentId);
        using var reader = cmd.ExecuteReader();
        if (reader.Read())
        {
            return new AttachmentEntry
            {
                Id         = reader.GetInt32(0),
                ResponseId = reader.GetInt32(1),
                FileName   = reader.GetString(2),
                FileType   = reader.GetString(3),
                FileSize   = reader.GetInt64(4),
                CreatedAt  = reader.GetString(5)
            };
        }
        return null;
    }

    public static List<ResponseEntry> Search(string query, string? sourceAi = null)
    {
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        var cmd = conn.CreateCommand();

        var filter = string.IsNullOrWhiteSpace(sourceAi)
            ? ""
            : "AND r.source_ai = $s";

        cmd.CommandText = $"""
            SELECT r.id, r.question, r.answer, r.source_ai, r.tags, r.created_at,
                   (SELECT COUNT(*) FROM attachments a WHERE a.response_id = r.id) AS attachment_count
            FROM responses r
            WHERE (r.question LIKE $q OR r.answer LIKE $q OR r.tags LIKE $q)
            {filter}
            ORDER BY r.created_at DESC
            LIMIT 5
        """;
        cmd.Parameters.AddWithValue("$q", $"%{query}%");
        if (!string.IsNullOrWhiteSpace(sourceAi))
            cmd.Parameters.AddWithValue("$s", sourceAi);

        return ReadEntries(cmd);
    }

    public static List<ResponseEntry> GetRecent(int limit)
    {
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT r.id, r.question, r.answer, r.source_ai, r.tags, r.created_at,
                   (SELECT COUNT(*) FROM attachments a WHERE a.response_id = r.id) AS attachment_count
            FROM responses r
            ORDER BY r.created_at DESC
            LIMIT $l
        """;
        cmd.Parameters.AddWithValue("$l", limit);
        return ReadEntries(cmd);
    }

    public static string Delete(int id)
    {
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        // Enable foreign keys so ON DELETE CASCADE removes attachments
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON;";
        pragma.ExecuteNonQuery();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM responses WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        var affected = cmd.ExecuteNonQuery();
        return affected > 0
            ? $"✅ Response #{id} deleted."
            : $"❌ No response found with ID {id}.";
    }

    public static List<string> ListSources()
    {
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT source_ai, COUNT(*) as count
            FROM responses
            GROUP BY source_ai
            ORDER BY count DESC
        """;
        var results = new List<string>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            results.Add($"{reader.GetString(0)} ({reader.GetInt32(1)} saved)");
        return results;
    }

    private static List<ResponseEntry> ReadEntries(SqliteCommand cmd)
    {
        var results = new List<ResponseEntry>();
        using var reader = cmd.ExecuteReader();
        var hasAttachmentCount = reader.FieldCount > 6;
        while (reader.Read())
        {
            results.Add(new ResponseEntry
            {
                Id              = reader.GetInt32(0),
                Question        = reader.GetString(1),
                Answer          = reader.GetString(2),
                SourceAi        = reader.GetString(3),
                Tags            = reader.GetString(4),
                CreatedAt       = reader.GetString(5),
                AttachmentCount = hasAttachmentCount ? reader.GetInt32(6) : 0
            });
        }
        return results;
    }
}

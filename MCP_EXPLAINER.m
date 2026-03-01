AiMemoryMcp - How Your MCP Works
================================

1) Big Picture
--------------
Your project is an MCP server built with .NET 8.
It exposes "tools" over stdio transport.
Any MCP client (for example Codex or Claude Desktop) can call those tools.
Those tool calls are persisted into a local SQLite database.

Main files:
- Program.cs
- Tools/MemoryTools.cs
- Data/DatabaseService.cs
- Models/ResponseEntry.cs


2) Startup Flow (Program.cs)
----------------------------
On process start:
1. `DatabaseService.Initialize()` runs first.
2. SQLite table/indexes are created if they do not exist.
3. Host builder is created.
4. MCP server is registered:
   - `.AddMcpServer()`
   - `.WithStdioServerTransport()`
   - `.WithTools<MemoryTools>()`
5. Host starts and waits for MCP client messages on stdio.

Meaning:
- Your executable is not a web API server.
- It communicates through stdin/stdout using MCP protocol messages.


3) Tool Layer (Tools/MemoryTools.cs)
------------------------------------
`[McpServerToolType]` marks class `MemoryTools` as a tool container.
Each method marked with `[McpServerTool]` becomes a callable MCP tool.

Tools exposed:
1. `SaveCodexResponse(question, response, tags)`
   - Stores answer with source_ai fixed to `codex`.

2. `SaveResponse(question, answer, source_ai, tags)`
   - Generic save endpoint for any AI source.

3. `SearchResponses(query, source_ai)`
   - Searches question/answer/tags with SQL LIKE.
   - Optional exact source filter.
   - Returns max 5 items, newest first.

4. `GetRecent(limit)`
   - Returns most recent N saved responses.

5. `DeleteResponse(id)`
   - Deletes one row by numeric ID.

6. `ListSources()`
   - Aggregates response counts by source_ai.

7. `GetConfig()`
   - Returns active database path and path source.

Important detail:
- `MemoryTools` does not do SQL directly.
- It delegates all persistence logic to `DatabaseService`.


4) Data Layer (Data/DatabaseService.cs)
---------------------------------------
This is your persistence engine.

DB path resolution:
- If env var `AI_MEMORY_DB_PATH` is set, that path is used.
- `~/...` is expanded to user home.
- Directory is auto-created when needed.
- Else fallback path is `~/.ai_memory.db`.

Connection:
- Each operation opens a new `SqliteConnection` using:
  `Data Source=<resolved path>`

Schema created in Initialize():
- Table `responses`
  - `id` INTEGER PRIMARY KEY AUTOINCREMENT
  - `question` TEXT NOT NULL
  - `answer` TEXT NOT NULL
  - `source_ai` TEXT DEFAULT 'unknown'
  - `tags` TEXT DEFAULT ''
  - `created_at` TEXT NOT NULL (ISO-8601 UTC string)
- Indexes:
  - `idx_source` on `source_ai`
  - `idx_created` on `created_at`

Methods:
- `Save(...)`: insert row with timestamp `DateTime.UtcNow.ToString("o")`
- `Search(...)`: LIKE filter over question/answer/tags, optional source filter
- `GetRecent(limit)`: order by created_at desc
- `Delete(id)`: delete row by id
- `ListSources()`: group by source_ai with counts
- `GetConfigSummary()`: exposes selected DB path and whether env var is used


5) Request Lifecycle (End-to-End)
---------------------------------
Flow when client calls a tool, example `SaveResponse`:

1. MCP client sends tool call message over stdio.
2. MCP framework resolves method in `MemoryTools`.
3. `MemoryTools.SaveResponse(...)` executes.
4. It calls `DatabaseService.Save(...)`.
5. `DatabaseService` opens SQLite connection and executes parameterized INSERT.
6. Method returns success text.
7. MCP framework sends tool result back to client.


6) Mental Model
---------------
[MCP Client]
    |
    | stdio MCP message
    v
[Program.cs host + MCP runtime]
    |
    v
[MemoryTools method]
    |
    v
[DatabaseService SQL]
    |
    v
[SQLite file: ~/.ai_memory.db OR AI_MEMORY_DB_PATH]
    |
    v
[Result string back to client]


7) Practical Notes About Current Behavior
-----------------------------------------
1. Search is case sensitivity dependent on SQLite collation/settings.
2. Search uses `%query%` (substring match), so broad queries can match many rows.
3. `Search` returns max 5 rows only.
4. `GetRecent(limit)` has no explicit validation for negative/huge limit.
5. Timestamps are stored as text in ISO format, which still sorts correctly by DESC.
6. Output text formatting happens in `MemoryTools`, not in DB layer.


8) Quick Debug Checklist
------------------------
If tool calls fail:
1. Check process starts and host is running.
2. Call `GetConfig` tool and verify DB path.
3. Confirm DB file exists and is writable.
4. Save one record with `SaveResponse`.
5. Validate via `GetRecent`.
6. If empty, verify client is connected to this exact server binary.


9) File-to-Responsibility Map
-----------------------------
- Program.cs: bootstrapping, host config, MCP transport/tool registration
- Tools/MemoryTools.cs: MCP tool surface and response formatting
- Data/DatabaseService.cs: DB path selection, schema, CRUD/search SQL
- Models/ResponseEntry.cs: DTO used to map DB rows into C# objects


10) One-Line Summary
--------------------
Your MCP is a stdio-based tool server where `MemoryTools` exposes operations and `DatabaseService` persists/retrieves memory in SQLite.

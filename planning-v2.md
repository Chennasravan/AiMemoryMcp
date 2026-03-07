# AI Memory MCP — v2 Feature Planning Document

## Current State (v1 Complete)

- .NET 8 MCP Server (stdio) + REST API (HTTP port 5100)
- SQLite database with `responses` and `attachments` tables
- 8 MCP tools: SaveResponse, SearchResponses, GetRecent, DeleteResponse, ListSources, GetConfig, ListAttachments, GetAttachmentInfo
- REST endpoints mirroring MCP tools + file upload support
- Chrome Extension (Phase 2 in progress)

---

## v2 Feature Roadmap

### Phase 3: Smart Memory (Context Intelligence)

> Make the memory system intelligent — not just storage, but understanding.

#### 3.1 Auto-Tagging (Medium Effort | High Impact)
- **What**: Automatically extract keywords/tags from question + answer on save
- **How**: Use TF-IDF or keyword extraction (e.g., split on spaces, remove stop words, pick top 5 terms)
- **Where**: `DatabaseService.SaveResponse()` — generate tags if user provides none
- **Files to modify**:
  - `Data/DatabaseService.cs` — add `AutoGenerateTags(string question, string answer)` method
  - `Tools/MemoryTools.cs` — update SaveResponse to call auto-tag if tags are empty
  - `Api/MemoryApi.cs` — same for REST endpoint
- **New file**: `Services/TaggingService.cs` — keyword extraction logic
- **Acceptance criteria**: When a response is saved without tags, 3-5 relevant tags are auto-generated

#### 3.2 Memory Staleness Detection (Low Effort | Medium Impact)
- **What**: Flag memories older than N days as "potentially outdated"
- **How**: Add a `is_stale` computed field when returning results (based on `created_at` age)
- **Where**: Search and GetRecent results
- **Files to modify**:
  - `Data/DatabaseService.cs` — add staleness check (default: 90 days)
  - `Models/ResponseEntry.cs` — add `IsStale` property
- **Config**: `AI_MEMORY_STALE_DAYS` env var (default 90)
- **Acceptance criteria**: Responses older than configured days show a `[STALE]` marker in results

#### 3.3 Duplicate Detection (Low Effort | Medium Impact)
- **What**: Warn when saving a Q&A that is very similar to an existing one
- **How**: Before saving, search for existing entries with similar question text (LIKE match)
- **Where**: Save operations
- **Files to modify**:
  - `Data/DatabaseService.cs` — add `FindSimilar(string question)` method
  - `Tools/MemoryTools.cs` — check before save, warn if duplicate found
  - `Api/MemoryApi.cs` — return warning in response body
- **Acceptance criteria**: Saving a near-duplicate shows "Similar entry found (ID: X). Saved anyway."

---

### Phase 4: Organization & Namespaces

> Let users organize memories by project, topic, or workspace.

#### 4.1 Project/Namespace Support (Medium Effort | High Impact)
- **What**: Group memories into projects/namespaces (e.g., "work", "personal", "project-alpha")
- **How**: Add `namespace` column to `responses` table
- **Schema change**:
  ```sql
  ALTER TABLE responses ADD COLUMN namespace TEXT DEFAULT 'default';
  CREATE INDEX idx_namespace ON responses(namespace);
  ```
- **Files to modify**:
  - `Data/DatabaseService.cs` — migration + all queries filter by namespace
  - `Models/ResponseEntry.cs` — add `Namespace` property
  - `Tools/MemoryTools.cs` — add optional `namespace` param to all tools
  - `Api/MemoryApi.cs` — add `namespace` query param to all endpoints
- **New MCP tools**:
  - `ListNamespaces` — show all namespaces with counts
  - `SetDefaultNamespace` — set session default namespace
- **Acceptance criteria**: User can save to and search within specific namespaces

#### 4.2 Memory Favorites / Pinning (Low Effort | Medium Impact)
- **What**: Pin important memories so they surface first
- **How**: Add `is_pinned` column to `responses` table
- **Schema change**:
  ```sql
  ALTER TABLE responses ADD COLUMN is_pinned INTEGER DEFAULT 0;
  ```
- **Files to modify**:
  - `Data/DatabaseService.cs` — add PinResponse/UnpinResponse, order pinned first
  - `Tools/MemoryTools.cs` — add `PinResponse`, `UnpinResponse` tools
  - `Api/MemoryApi.cs` — add `PUT /api/responses/{id}/pin` endpoint
- **Acceptance criteria**: Pinned responses appear at the top of search results

---

### Phase 5: Data Portability & Privacy

> Give users full control over their data.

#### 5.1 Export Memories (Low Effort | High Impact)
- **What**: Export all memories as JSON or Markdown
- **How**: New endpoint + MCP tool that dumps all responses
- **Files to modify**:
  - `Data/DatabaseService.cs` — add `GetAllResponses()` method
  - `Api/MemoryApi.cs` — add `GET /api/responses/export?format=json|markdown`
- **Export formats**:
  - **JSON**: Array of response objects
  - **Markdown**: One `.md` file with headers per entry
- **Acceptance criteria**: User can download all memories in chosen format

#### 5.2 Import Memories (Medium Effort | Medium Impact)
- **What**: Import memories from JSON file
- **How**: New endpoint that bulk-inserts responses
- **Files to modify**:
  - `Data/DatabaseService.cs` — add `BulkInsert(List<ResponseEntry>)` method
  - `Api/MemoryApi.cs` — add `POST /api/responses/import`
- **Acceptance criteria**: User can import a previously exported JSON file

#### 5.3 Database Encryption at Rest (Low Effort | High Impact)
- **What**: Encrypt the SQLite database file
- **How**: Use `SQLCipher` (drop-in replacement for Microsoft.Data.Sqlite)
- **NuGet**: Replace `Microsoft.Data.Sqlite` with `SQLitePCLRaw.bundle_sqlcipher`
- **Config**: `AI_MEMORY_DB_KEY` env var for encryption passphrase
- **Files to modify**:
  - `AiMemoryMcp.csproj` — swap NuGet packages
  - `Data/DatabaseService.cs` — add `PRAGMA key = 'passphrase'` on connection open
- **Acceptance criteria**: DB file is unreadable without the key

---

### Phase 6: Advanced Search

> Move beyond keyword matching to semantic understanding.

#### 6.1 Full-Text Search (Low Effort | High Impact)
- **What**: Use SQLite FTS5 for much faster and better text search
- **How**: Create FTS5 virtual table mirroring `responses`
- **Schema change**:
  ```sql
  CREATE VIRTUAL TABLE responses_fts USING fts5(question, answer, tags, content=responses, content_rowid=id);
  -- Triggers to keep FTS in sync
  CREATE TRIGGER responses_ai AFTER INSERT ON responses BEGIN
    INSERT INTO responses_fts(rowid, question, answer, tags) VALUES (new.id, new.question, new.answer, new.tags);
  END;
  CREATE TRIGGER responses_ad AFTER DELETE ON responses BEGIN
    INSERT INTO responses_fts(responses_fts, rowid, question, answer, tags) VALUES('delete', old.id, old.question, old.answer, old.tags);
  END;
  ```
- **Files to modify**:
  - `Data/DatabaseService.cs` — migration + new `FtsSearch()` method
  - `Tools/MemoryTools.cs` — use FTS for SearchResponses
- **Acceptance criteria**: Search is faster and supports phrase matching, prefix matching, boolean operators

#### 6.2 Semantic Search with Embeddings (High Effort | Very High Impact)
- **What**: Find memories by meaning, not just keywords
- **How**: Generate vector embeddings on save, use cosine similarity for search
- **Options**:
  - **Option A (Local)**: Use `Microsoft.ML.OnnxRuntime` with a small embedding model (e.g., all-MiniLM-L6-v2)
  - **Option B (API)**: Use OpenAI/Anthropic embedding API
- **Schema change**:
  ```sql
  ALTER TABLE responses ADD COLUMN embedding BLOB;
  ```
- **New files**:
  - `Services/EmbeddingService.cs` — generate embeddings
  - `Services/VectorSearchService.cs` — cosine similarity search
- **Files to modify**:
  - `Data/DatabaseService.cs` — store/retrieve embeddings
  - `Tools/MemoryTools.cs` — add `SemanticSearch` tool
  - `Api/MemoryApi.cs` — add `GET /api/responses/semantic-search?query=X`
- **Acceptance criteria**: Searching "how to sort a list" finds a memory about "ordering array elements"

---

### Phase 7: Memory Intelligence

> Let the system reason about and summarize stored knowledge.

#### 7.1 Memory Statistics & Analytics (Low Effort | Medium Impact)
- **What**: Show usage stats — total memories, by source, by month, top tags
- **How**: SQL aggregation queries
- **Files to modify**:
  - `Data/DatabaseService.cs` — add `GetStats()` method
  - `Tools/MemoryTools.cs` — add `GetMemoryStats` tool
  - `Api/MemoryApi.cs` — add `GET /api/stats`
- **Response format**:
  ```json
  {
    "total_responses": 150,
    "by_source": { "chatgpt": 80, "claude": 50, "gemini": 20 },
    "by_month": { "2026-01": 30, "2026-02": 45, "2026-03": 75 },
    "top_tags": ["csharp", "api", "react", "debugging", "sql"],
    "oldest_memory": "2025-11-01",
    "newest_memory": "2026-03-01"
  }
  ```
- **Acceptance criteria**: Stats returned as structured data

#### 7.2 Contradiction Detection (Medium Effort | High Impact)
- **What**: When saving, check if the new answer contradicts an existing one on the same topic
- **How**: Search for similar questions, compare answer sentiment/keywords
- **Files to modify**:
  - `Services/ContradictionService.cs` (new)
  - `Tools/MemoryTools.cs` — warn on save if contradiction detected
- **Acceptance criteria**: Saving "Python is better for ML" flags existing "JavaScript is best for ML"

#### 7.3 Memory Summarization (High Effort | High Impact)
- **What**: Condense related memories into summaries (e.g., 10 debugging Q&As → 1 summary)
- **How**: Group by tags/namespace, use LLM API to generate summaries
- **New MCP tool**: `SummarizeMemories(tag or namespace)`
- **New file**: `Services/SummarizationService.cs`
- **Acceptance criteria**: User can request a summary of all memories tagged "csharp"

---

### Phase 8: Multi-User & Auth

> Support multiple users with isolated memory spaces.

#### 8.1 User Authentication (High Effort | High Impact)
- **What**: OAuth/Google login to identify users
- **How**: JWT tokens + Google OAuth2
- **NuGet**: `Microsoft.AspNetCore.Authentication.Google`, `System.IdentityModel.Tokens.Jwt`
- **Schema change**:
  ```sql
  ALTER TABLE responses ADD COLUMN user_id TEXT DEFAULT 'local';
  CREATE INDEX idx_user ON responses(user_id);
  ```
- **Files to modify**:
  - `Program.cs` — add auth middleware
  - `Api/MemoryApi.cs` — extract user from JWT, filter all queries by user_id
  - `Data/DatabaseService.cs` — all methods accept user_id parameter
- **Config**: `GOOGLE_CLIENT_ID`, `GOOGLE_CLIENT_SECRET`, `JWT_SECRET` env vars
- **Acceptance criteria**: Multiple users can use the same API with isolated memories

#### 8.2 Shared Team Memories (Medium Effort | Medium Impact)
- **What**: Team namespace where multiple users can contribute
- **Depends on**: 8.1 (User Auth) + 4.1 (Namespaces)
- **How**: Namespace with access control list
- **Schema change**:
  ```sql
  CREATE TABLE namespace_access (
    namespace TEXT NOT NULL,
    user_id TEXT NOT NULL,
    role TEXT DEFAULT 'member', -- 'owner', 'member', 'viewer'
    PRIMARY KEY (namespace, user_id)
  );
  ```
- **Acceptance criteria**: Users can share a namespace and all see the same memories

---

### Phase 9: Integrations & Webhooks

> Connect AI Memory to external tools and workflows.

#### 9.1 Webhook Notifications (Medium Effort | High Impact)
- **What**: Send events to external URLs when memories are saved/deleted
- **How**: Configurable webhook URLs, fire-and-forget HTTP POST on events
- **Schema change**:
  ```sql
  CREATE TABLE webhooks (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    url TEXT NOT NULL,
    event TEXT NOT NULL, -- 'save', 'delete', 'search'
    active INTEGER DEFAULT 1
  );
  ```
- **New files**:
  - `Services/WebhookService.cs` — dispatch events
- **New API endpoints**:
  - `POST /api/webhooks` — register webhook
  - `GET /api/webhooks` — list webhooks
  - `DELETE /api/webhooks/{id}` — remove webhook
- **New MCP tools**: `RegisterWebhook`, `ListWebhooks`
- **Acceptance criteria**: Saving a memory triggers a POST to configured webhook URLs

#### 9.2 Obsidian/Notion Export (Medium Effort | Medium Impact)
- **What**: One-click export to Obsidian vault or Notion database
- **How**: Format memories as Obsidian-compatible markdown files or Notion API calls
- **Acceptance criteria**: User can sync memories to their Obsidian vault

---

### Phase 10: Update Response / Edit Memory

> Allow users to update existing memories.

#### 10.1 Update Response (Low Effort | High Impact)
- **What**: Edit question, answer, tags, or source_ai of an existing memory
- **How**: Add UPDATE query and expose via MCP tool + REST endpoint
- **Files to modify**:
  - `Data/DatabaseService.cs` — add `UpdateResponse(id, question?, answer?, tags?, source_ai?)` method
  - `Tools/MemoryTools.cs` — add `UpdateResponse` MCP tool
  - `Api/MemoryApi.cs` — add `PUT /api/responses/{id}` endpoint
  - `Api/ApiModels.cs` — add `UpdateResponseRequest` DTO
- **Acceptance criteria**: User can update any field of an existing response by ID

---

## Implementation Priority Matrix

| Phase | Feature | Effort | Impact | Priority |
|-------|---------|--------|--------|----------|
| 10 | Update Response | Low | High | **P0 — Do First** |
| 3.1 | Auto-Tagging | Medium | High | **P1** |
| 3.2 | Staleness Detection | Low | Medium | **P1** |
| 3.3 | Duplicate Detection | Low | Medium | **P1** |
| 6.1 | Full-Text Search (FTS5) | Low | High | **P1** |
| 5.1 | Export Memories | Low | High | **P1** |
| 4.1 | Namespaces | Medium | High | **P2** |
| 4.2 | Pinning | Low | Medium | **P2** |
| 7.1 | Stats & Analytics | Low | Medium | **P2** |
| 5.2 | Import Memories | Medium | Medium | **P2** |
| 5.3 | DB Encryption | Low | High | **P2** |
| 6.2 | Semantic Search | High | Very High | **P3** |
| 7.2 | Contradiction Detection | Medium | High | **P3** |
| 9.1 | Webhooks | Medium | High | **P3** |
| 7.3 | Memory Summarization | High | High | **P4** |
| 8.1 | User Auth | High | High | **P4** |
| 8.2 | Team Memories | Medium | Medium | **P4** |
| 9.2 | Obsidian/Notion Export | Medium | Medium | **P4** |

---

## Suggested Implementation Order

```
Sprint 1 (Quick Wins):
  ✦ Phase 10  — Update Response
  ✦ Phase 3.2 — Staleness Detection
  ✦ Phase 3.3 — Duplicate Detection
  ✦ Phase 5.1 — Export Memories

Sprint 2 (Search & Organization):
  ✦ Phase 6.1 — Full-Text Search (FTS5)
  ✦ Phase 3.1 — Auto-Tagging
  ✦ Phase 4.2 — Pinning
  ✦ Phase 7.1 — Stats & Analytics

Sprint 3 (Power Features):
  ✦ Phase 4.1 — Namespaces
  ✦ Phase 5.2 — Import Memories
  ✦ Phase 5.3 — DB Encryption

Sprint 4 (Intelligence):
  ✦ Phase 6.2 — Semantic Search
  ✦ Phase 7.2 — Contradiction Detection
  ✦ Phase 9.1 — Webhooks

Sprint 5 (Scale):
  ✦ Phase 7.3 — Memory Summarization
  ✦ Phase 8.1 — User Auth
  ✦ Phase 8.2 — Team Memories
  ✦ Phase 9.2 — Obsidian/Notion Export
```

---

## Architecture After v2

```
                    ┌──────────────────────┐
                    │   Chrome Extension   │
                    │  (ChatGPT, Gemini)   │
                    └──────────┬───────────┘
                               │ POST /api/responses
                               ▼
┌──────────────┐    ┌──────────────────────┐    ┌──────────────────┐
│  Claude/     │◄──►│   AI Memory MCP      │◄──►│  Webhooks        │
│  Cursor      │    │   Server (.NET 8)    │    │  (Slack, Notion) │
│  (MCP stdio) │    │                      │    └──────────────────┘
└──────────────┘    │  ┌────────────────┐  │
                    │  │ TaggingService │  │
                    │  │ EmbeddingServ. │  │
                    │  │ WebhookService │  │
                    │  │ AuthService    │  │
                    │  └────────────────┘  │
                    │          │           │
                    │    ┌─────▼─────┐     │
                    │    │  SQLite    │     │
                    │    │  + FTS5    │     │
                    │    │  + Vectors │     │
                    │    └───────────┘     │
                    └──────────────────────┘
```

---

## File Structure After v2

```
AiMemoryMcp/
├── Program.cs
├── AiMemoryMcp.csproj
├── Api/
│   ├── MemoryApi.cs
│   └── ApiModels.cs
├── Data/
│   └── DatabaseService.cs
├── Models/
│   ├── ResponseEntry.cs
│   └── AttachmentEntry.cs
├── Tools/
│   └── MemoryTools.cs
├── Services/                    ← NEW
│   ├── TaggingService.cs        ← Auto-tag extraction
│   ├── EmbeddingService.cs      ← Vector embeddings
│   ├── VectorSearchService.cs   ← Cosine similarity
│   ├── WebhookService.cs        ← Event dispatch
│   ├── ContradictionService.cs  ← Conflict detection
│   └── SummarizationService.cs  ← Memory summaries
├── planning.md                  ← Phase 1 & 2
└── planning-v2.md               ← This file
```

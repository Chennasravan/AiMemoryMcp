# AI Memory MCP — Full Planning Document

## Vision

A system where a user can ask a question on **real ChatGPT** (chat.openai.com), and that Q&A automatically becomes available in **Claude, Cursor, or any other AI tool** — without copy-pasting.

---

## How It Works (Full Flow)

```
 USER on chat.openai.com
         │
         │  asks a question, ChatGPT responds
         ▼
┌─────────────────────────┐
│  Chrome Extension        │
│  - watches the page      │
│  - detects new Q&A       │
│  - click "Save" or auto  │
└────────────┬────────────┘
             │ POST /api/responses
             ▼
┌─────────────────────────┐
│  REST API (localhost)    │
│  - receives Q&A          │
│  - saves to SQLite DB    │
└────────────┬────────────┘
             │ shared DB
             ▼
┌─────────────────────────┐
│  Claude / Cursor (MCP)   │
│  - search_responses()    │
│  - "what did ChatGPT     │
│    say about X?"         │
│  - gets the full answer  │
└─────────────────────────┘
```

---

## Two Phases

| Phase | What | Why |
|-------|------|-----|
| **Phase 1** | REST API backend | The brain — stores and serves data |
| **Phase 2** | Chrome Extension | The capture layer — grabs Q&A from ChatGPT |

---

# Phase 1: REST API Backend

### Goal

Expose existing MCP memory as HTTP endpoints so the browser extension can save data to it.

### Endpoints

| Method | URL | Purpose |
|--------|-----|---------|
| `POST` | `/api/responses` | Save a Q&A |
| `GET` | `/api/responses/search?query=X&source_ai=chatgpt` | Search saved Q&A |
| `GET` | `/api/responses/recent?limit=5` | Get latest entries |
| `DELETE` | `/api/responses/{id}` | Delete an entry |
| `GET` | `/api/sources` | List all AI sources |
| `GET` | `/api/health` | Health check |

### Implementation Steps

1. Add ASP.NET Minimal API alongside the existing MCP server
2. Create `Api/MemoryApi.cs` — map all endpoints, reuse `DatabaseService`
3. Create `Api/ApiModels.cs` — request/response DTOs
4. Enable CORS (required for Chrome extension to call the API)
5. Update `DatabaseService` — return IDs on save, ensure thread safety
6. Both MCP (stdio) and REST API (HTTP) share the same SQLite DB

### File Structure

```
AiMemoryMcp/
├── Program.cs              # Runs both MCP + REST API
├── Api/
│   ├── MemoryApi.cs        # REST endpoints
│   └── ApiModels.cs        # DTOs
├── Data/
│   └── DatabaseService.cs  # Shared DB layer (updated)
├── Models/
│   └── ResponseEntry.cs    # No change
├── Tools/
│   └── MemoryTools.cs      # MCP tools (no change)
└── AiMemoryMcp.csproj      # Add ASP.NET Core
```

---

# Phase 2: Chrome Extension

### Goal

Capture questions and answers from **real ChatGPT** (chat.openai.com) and send them to the REST API.

### How It Works

1. User installs the Chrome extension
2. User goes to `chat.openai.com` and chats normally
3. Extension runs a **content script** on the ChatGPT page
4. Content script reads the DOM to extract:
   - The user's question (message with `data-message-author-role="user"`)
   - ChatGPT's answer (message with `data-message-author-role="assistant"`)
5. Extension shows a small floating **"Save to AI Memory"** button next to each response
6. User clicks the button → extension sends Q&A to `POST /api/responses` with `source_ai: "chatgpt"`
7. Done — now searchable from Claude/Cursor via MCP

### Extension Structure

```
ai-memory-extension/
├── manifest.json           # Chrome extension manifest (v3)
├── content.js              # Injected into chat.openai.com
├── content.css             # Styles for the save button
├── popup.html              # Extension popup UI
├── popup.js                # Popup logic (settings, recent saves)
├── background.js           # Service worker (handles API calls)
└── icons/
    ├── icon16.png
    ├── icon48.png
    └── icon128.png
```

### manifest.json Key Parts

```json
{
  "manifest_version": 3,
  "name": "AI Memory Bridge",
  "description": "Save ChatGPT responses to your AI Memory for use in Claude and other tools",
  "permissions": ["storage", "activeTab"],
  "host_permissions": ["https://chat.openai.com/*"],
  "content_scripts": [
    {
      "matches": ["https://chat.openai.com/*", "https://chatgpt.com/*"],
      "js": ["content.js"],
      "css": ["content.css"]
    }
  ],
  "action": {
    "default_popup": "popup.html",
    "default_icon": "icons/icon48.png"
  },
  "background": {
    "service_worker": "background.js"
  }
}
```

### content.js Logic

```
1. MutationObserver watches for new messages in the chat DOM
2. When a new assistant message appears:
   - Find the preceding user message (the question)
   - Extract the text content of both
3. Inject a small "Save" button below the assistant message
4. On button click:
   - Send { question, answer, source_ai: "chatgpt" } to background.js
   - background.js calls POST /api/responses
   - Show success/failure feedback on the button
```

### popup.html Features

- **API URL setting** — configure where the REST API is running (default: `http://localhost:5100`)
- **Recent saves** — show last 5 saved Q&As
- **Status indicator** — green/red dot showing if API is reachable
- **Auto-save toggle** — option to auto-save every ChatGPT response without clicking

### User Flow

```
1. Install extension
2. Open popup → set API URL to http://localhost:5100
3. Go to chat.openai.com
4. Ask ChatGPT anything
5. See "Save to AI Memory" button below the response
6. Click it → saved!
7. Open Claude → "search for what ChatGPT said about X"
8. Claude uses MCP search_responses → shows the answer
```

---

## Supported Platforms (Extensible)

The same Chrome extension approach works for other AI platforms too:

| Platform | URL | Status |
|----------|-----|--------|
| ChatGPT | `chat.openai.com` / `chatgpt.com` | Phase 2 |
| Google Gemini | `gemini.google.com` | Future — different DOM, new content script |
| Perplexity | `perplexity.ai` | Future |
| Claude Web | `claude.ai` | Future (though MCP already covers Claude Code) |

Each platform needs its own content script to parse its specific DOM structure.

---

## Implementation Order

```
Step 1: Build REST API (Phase 1)               ← start here
Step 2: Test REST API with curl/Postman
Step 3: Build Chrome Extension (Phase 2)
Step 4: Test extension on chat.openai.com
Step 5: Verify end-to-end: ChatGPT → Extension → API → Claude MCP
```

---

## Future Enhancements

- **Auto-save mode** — save every ChatGPT response without clicking
- **Multi-platform support** — Gemini, Perplexity, Claude Web
- **User auth** — OAuth/Google login for multi-user isolation
- **Cloud deployment** — deploy REST API to cloud so it works across devices
- **Sync indicator** — show in Claude how many unseen ChatGPT responses exist
- **Two-way sync** — also show Claude responses inside ChatGPT via the extension

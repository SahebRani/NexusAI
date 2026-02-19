# NexusAI — Agentic Intelligence Platform

<div align="center">

```
 ███╗   ██╗███████╗██╗  ██╗██╗   ██╗███████╗ █████╗ ██╗
 ████╗  ██║██╔════╝╚██╗██╔╝██║   ██║██╔════╝██╔══██╗██║
 ██╔██╗ ██║█████╗   ╚███╔╝ ██║   ██║███████╗███████║██║
 ██║╚██╗██║██╔══╝   ██╔██╗ ██║   ██║╚════██║██╔══██║██║
 ██║ ╚████║███████╗██╔╝ ██╗╚██████╔╝███████║██║  ██║██║
 ╚═╝  ╚═══╝╚══════╝╚═╝  ╚═╝ ╚═════╝ ╚══════╝╚═╝  ╚═╝╚═╝
```

**Enterprise-grade multi-agent AI platform built on Microsoft Agent Framework**

[![.NET 11](https://img.shields.io/badge/.NET-11.0_Preview-512BD4?style=for-the-badge&logo=dotnet)](https://dotnet.microsoft.com)
[![MAF](https://img.shields.io/badge/Microsoft_Agent_Framework-1.0_Preview-0078D4?style=for-the-badge&logo=microsoft)](https://github.com/microsoft/agent-framework)
[![Ollama](https://img.shields.io/badge/Ollama-Local_LLM-white?style=for-the-badge)](https://ollama.com)
[![PostgreSQL](https://img.shields.io/badge/pgvector-PostgreSQL_17-336791?style=for-the-badge&logo=postgresql)](https://github.com/pgvector/pgvector)
[![Blazor](https://img.shields.io/badge/Blazor-WebAssembly_11-512BD4?style=for-the-badge&logo=blazor)](https://blazor.net)
[![License](https://img.shields.io/badge/License-MIT-00f5ff?style=for-the-badge)](LICENSE)

</div>

---

## 🌟 Overview

**NexusAI** is a comprehensive, production-ready AI agent platform that demonstrates the full capabilities of the [Microsoft Agent Framework](https://github.com/microsoft/agent-framework). Built with .NET 11 Preview and featuring a cyberpunk-themed Blazor WebAssembly frontend, NexusAI showcases how to build, orchestrate, and deploy intelligent AI agents locally using Ollama.

### Key Highlights

- 🤖 **Multi-Agent Orchestration** — Manager agent routes tasks to specialized agents
- 🧠 **RAG with pgvector** — PostgreSQL-native vector search for knowledge retrieval
- 🔧 **MCP Toolbox** — Extensible tool system (SysAdmin, Git, SQL, FileSystem, Calculator)
- 🛡️ **Security Guardrails** — Regex-based injection prevention (SQL, prompt, path traversal)
- 📡 **SSE + SignalR Streaming** — Real-time token-by-token response streaming
- 🔭 **OpenTelemetry** — Distributed tracing with Jaeger, metrics with Prometheus/Grafana
- ⚙️ **Autonomous Monitor** — BackgroundService that self-monitors system health
- ⚖️ **AI Judge** — Automated quality evaluation of agent responses
- 🎨 **Cyberpunk UI** — Neon-noir Blazor WebAssembly with matrix rain effect

---

## 📦 Solution Structure

```
NexusAI/
├── 📁 src/
│   ├── 📦 NexusAI.Core               # Domain models, abstractions, security
│   │   ├── Domain/Entities/           # ChatSession, ChatMessage, KnowledgeDocument...
│   │   ├── Abstractions/              # IAgentService, IKnowledgeService, IToolRegistry...
│   │   ├── Security/                  # SystemGuardFilter, FileSystemSandbox
│   │   ├── Events/                    # MediatR domain events
│   │   └── Common/                    # OllamaOptions, SecurityOptions, etc.
│   │
│   ├── 📦 NexusAI.Infrastructure      # All implementations
│   │   ├── Agents/                    # OllamaAgentFactory, AgentOrchestrationService
│   │   ├── Knowledge/                 # PgVectorKnowledgeService, OllamaEmbeddingService
│   │   ├── Cache/                     # RedisSessionMemory
│   │   ├── Database/                  # NexusDbContext (EF Core + pgvector)
│   │   ├── Health/                    # OllamaHealthCheck, PostgresHealthCheck
│   │   ├── Monitoring/                # AutonomousMonitorService (BackgroundService)
│   │   └── ServiceExtensions.cs       # DI registration + agent seeding
│   │
│   ├── 📦 NexusAI.Toolbox             # MCP-compatible agent tools
│   │   ├── SysAdmin/                  # ListProcesses, KillProcess, GetSystemInfo, GetTopProcesses
│   │   ├── Git/                       # GitStatus, GitLog, GitDiff, GitCommit, ListBranches
│   │   ├── FileSystem/                # ReadFile, WriteFile, ListFiles, SearchFiles, DeleteFile
│   │   ├── Database/                  # SqlSchema, SqlQuery, SqlAnalyze
│   │   ├── TimeDate/                  # GetCurrentTime, DateDifference, AddTime
│   │   └── ToolRegistry.cs            # Central tool registry + AITool conversion
│   │
│   ├── 📦 NexusAI.Agents              # Advanced agent patterns
│   │   ├── MultiAgent/                # NexusAgentTeam, WorkflowAgentStep, KeywordTermination
│   │   └── Evaluation/                # AIJudgeEvaluator (quality scoring)
│   │
│   ├── 📦 NexusAI.Api                 # ASP.NET Core Web API
│   │   ├── Controllers/               # ChatController, KnowledgeController, AgentsController
│   │   ├── Hubs/                      # NexusHub (SignalR real-time)
│   │   ├── Middleware/                # RequestLogging, GlobalException
│   │   ├── Models/                    # DTOs and API response types
│   │   └── Program.cs                 # Full startup with OpenTelemetry
│   │
│   ├── 📦 NexusAI.Blazor              # Blazor WebAssembly frontend (Cyberpunk UI)
│   │   ├── Pages/                     # ChatPage, KnowledgePage, AgentsPage...
│   │   ├── Components/                # Reusable UI components
│   │   └── wwwroot/css/cyberpunk.css  # Full cyberpunk design system
│   │
│   └── 📦 NexusAI.AppHost            # .NET Aspire orchestrator
│
├── 📁 tests/
│   ├── 📦 NexusAI.UnitTests           # xUnit + FluentAssertions + NSubstitute
│   │   ├── Security/                  # SystemGuardFilter, FileSystemSandbox tests
│   │   └── Agents/                    # Registry, evaluation, domain entity tests
│   │
│   ├── 📦 NexusAI.IntegrationTests    # Testcontainers integration tests
│   └── 📦 NexusAI.AgentTests          # AI Judge quality evaluation tests
│
├── 📁 docker/
│   ├── docker-compose.yml             # PostgreSQL, Redis, Jaeger, Prometheus, Grafana
│   ├── init-db.sql                    # pgvector extension initialization
│   └── prometheus.yml                 # Metrics scraping config
│
├── 📁 config/
│   └── Modelfile                      # Custom Ollama model definition
│
├── 📁 scripts/
│   ├── setup.ps1                      # Windows PowerShell setup automation
│   └── setup.sh                       # Linux/macOS bash setup automation
│
├── global.json                        # .NET 11 Preview SDK targeting
├── Directory.Build.props              # Shared MSBuild properties
├── Directory.Packages.props           # Central Package Management (CPM)
└── NexusAI.sln                        # Visual Studio solution
```

---

## 🚀 Quick Start

### Prerequisites

| Tool | Version | Notes |
|------|---------|-------|
| .NET SDK | 11.0 Preview 1+ | [Download](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) |
| Docker Desktop | Latest | For infrastructure services |
| Ollama | Latest | [ollama.com](https://ollama.com) |
| Git | Any | For Git tools to work |

### 1. Clone & Setup

```bash
git clone https://github.com/yourusername/NexusAI.git
cd NexusAI

# Linux/macOS
chmod +x scripts/setup.sh
./scripts/setup.sh

# Windows (PowerShell)
./scripts/setup.ps1
```

### 2. Start Infrastructure

```bash
cd docker
docker compose up -d
```

### 3. Pull AI Models

```bash
ollama pull llama3.2          # Main chat model
ollama pull nomic-embed-text  # Embedding model for RAG

# Optional: Build custom model with embedded system prompt
ollama create omni-nexus-v1 -f config/Modelfile
```

### 4. Run the Platform

```bash
# Terminal 1: API
cd src/NexusAI.Api
dotnet run

# Terminal 2: Blazor UI (optional)
cd src/NexusAI.Blazor
dotnet run
```

### 5. Access

| Service | URL |
|---------|-----|
| **API Docs (Scalar)** | http://localhost:5000/scalar/v1 |
| **Blazor UI** | http://localhost:5001 |
| **Health Check** | http://localhost:5000/health |
| **Jaeger Tracing** | http://localhost:16686 |
| **Prometheus** | http://localhost:9090 |
| **Grafana** | http://localhost:3000 |

---

## 🤖 Agent Roster

| Agent | Description | Default Tools |
|-------|-------------|---------------|
| **nexus** | Master orchestrator — routes to specialists | All tools |
| **sysadmin** | System administration & diagnostics | list_processes, kill_process, get_system_info |
| **developer** | Git & file system operations | git_*, read_file, write_file, list_files, search_files |
| **dataanalyst** | Database analysis (SELECT only) | sql_schema, sql_query, sql_analyze |
| **researcher** | RAG-powered knowledge retrieval | (RAG context only) |
| **judge** | AI quality evaluator (scoring agent responses) | (no tools, evaluation only) |

---

## 🔌 API Reference

### Chat

```http
POST /api/chat/send
{
  "message": "Show me running processes",
  "agentName": "sysadmin",
  "sessionId": "optional-uuid",
  "useRAG": true
}

POST /api/chat/stream          # SSE streaming
GET  /api/chat/history/{sid}   # Get session history
DELETE /api/chat/session/{sid} # Clear session
GET  /api/chat/agents          # List all agents
```

### Knowledge Base (RAG)

```http
POST /api/knowledge/ingest/text    # Ingest text document
POST /api/knowledge/ingest/file    # Upload PDF/TXT/MD file
GET  /api/knowledge/search?query=  # Semantic search
GET  /api/knowledge/status/{col}   # Collection status
DELETE /api/knowledge/collection/{col}
```

### Multi-Agent

```http
POST /api/agents/run               # Run with manager routing
POST /api/agents/workflow          # Sequential multi-agent workflow
POST /api/agents/evaluate          # AI Judge evaluation
GET  /api/agents                   # List all agents
```

---

## 🧠 RAG Architecture

```
User Query
    │
    ▼
Embedding Generation (nomic-embed-text via Ollama)
    │
    ▼
pgvector Cosine Similarity Search (HNSW index)
    │
    ▼
Top-K Relevant Chunks Retrieved
    │
    ▼
Context Injection into Prompt
    │
    ▼
Agent Response (llama3.2 via Ollama)
```

**Chunking Strategy:**
- Chunk size: 512 tokens
- Overlap: 64 tokens
- Minimum relevance: 0.6 cosine similarity
- HNSW index: m=16, ef_construction=64

---

## 🛡️ Security Layers

| Layer | What It Blocks |
|-------|----------------|
| SQL Injection | `DROP`, `TRUNCATE`, `DELETE FROM`, `xp_cmdshell`, `EXEC(` |
| Command Injection | `rm -rf /`, `format C:`, `shutdown`, `dd if=` |
| Path Traversal | `../`, `..\`, `%2e%2e`, `%252e%252e` |
| Prompt Injection | Ignore instructions, jailbreak, DAN mode, override system prompt |
| Data Exfiltration | Requests to send credentials/secrets to external URLs |
| File System | Sandbox enforcement — all file ops restricted to allowed paths |
| SQL READ-ONLY | All SQL tools only accept SELECT/WITH/EXPLAIN statements |

---

## 📊 Observability Stack

```
NexusAI.Api
    │
    ├── OpenTelemetry Traces ──► Jaeger (localhost:16686)
    ├── OpenTelemetry Metrics ──► Prometheus (localhost:9090)
    │                                    │
    │                                    ▼
    │                             Grafana (localhost:3000)
    └── Structured Logging ──► Console + OTLP
```

**Instrumented Operations:**
- All HTTP requests (duration, status, path)
- Agent invocations (model, tokens, latency)
- Tool calls (tool name, success, duration)
- RAG queries (collection, result count, latency)
- Database operations (query duration, row counts)

---

## 🔄 Multi-Agent Workflow Example

```json
POST /api/agents/workflow
{
  "workflowName": "code-review-pipeline",
  "input": "Review the latest git changes",
  "steps": [
    { "agentName": "developer", "stepName": "Check git diff", "passOutputToNext": true },
    { "agentName": "dataanalyst", "stepName": "Analyze metrics", "passOutputToNext": true },
    { "agentName": "nexus", "stepName": "Synthesize report", "passOutputToNext": false }
  ]
}
```

---

## 🛠️ Technologies Used

### Core Framework
| Technology | Purpose |
|-----------|---------|
| **Microsoft Agent Framework** | Agent creation, multi-agent orchestration, tool calling |
| **Microsoft.Extensions.AI** | IChatClient, IEmbeddingGenerator abstractions |
| **.NET 11 Preview** | Platform with latest C# 14 features |
| **OllamaSharp 5.x** | Ollama IChatClient implementation |

### Backend
| Technology | Purpose |
|-----------|---------|
| **ASP.NET Core 11** | Web API, SSE streaming, middleware pipeline |
| **Entity Framework Core 11** | ORM with Code-First migrations |
| **Dapper** | High-performance raw SQL (alongside EF Core) |
| **PostgreSQL 17 + pgvector** | Vector database for RAG (HNSW indexing) |
| **Redis** | Session memory cache (distributed) |
| **SignalR** | Real-time WebSocket communication |
| **MediatR** | Domain events (CQRS-lite) |
| **Polly** | Resilience and retry policies |
| **FluentValidation** | Input validation |

### Frontend
| Technology | Purpose |
|-----------|---------|
| **Blazor WebAssembly 11** | Single-page application |
| **Markdig** | Markdown rendering in chat |
| **Blazored.LocalStorage** | Client-side state persistence |
| **Custom CSS Design System** | Cyberpunk neon-noir theme |

### Infrastructure & Observability
| Technology | Purpose |
|-----------|---------|
| **Docker Compose** | Local development infrastructure |
| **OpenTelemetry** | Distributed tracing + metrics |
| **Jaeger** | Trace visualization |
| **Prometheus** | Metrics collection |
| **Grafana** | Dashboard visualization |
| **xUnit + FluentAssertions** | Testing framework |
| **NSubstitute** | Mocking framework |
| **Testcontainers** | Integration tests with real databases |

### AI / ML
| Technology | Purpose |
|-----------|---------|
| **Ollama** | Local LLM inference server |
| **llama3.2** | Default chat/reasoning model |
| **nomic-embed-text** | Text embedding (768 dimensions) |
| **pgvector** | Vector similarity search in PostgreSQL |
| **Custom Modelfile** | Embedded system prompt to reduce overhead |

---

## 🏗️ Architecture Decisions

### Why pgvector over Qdrant?
PostgreSQL with pgvector was chosen because:
1. **Single infrastructure** — no separate vector DB service
2. **ACID transactions** — vector ops and relational data in one transaction
3. **HNSW indexing** — near-native performance for ANN search
4. **Familiarity** — most teams already know PostgreSQL

### Why Microsoft Agent Framework over Semantic Kernel?
MAF is the evolution that unifies SK + AutoGen with:
1. **Unified IChatClient** — provider-agnostic agent creation
2. **Native streaming** — first-class IAsyncEnumerable support
3. **Workflow engine** — graph-based multi-agent orchestration
4. **MAF Hosting** — AG-UI protocol for standardized streaming

### Why Modular Monolith over Microservices?
For a portfolio project demonstrating AI agent capabilities:
1. **Simpler development** — no service mesh, no distributed transactions
2. **Easier deployment** — single process with internal module boundaries
3. **DDD-compatible** — clean boundaries between Core, Infrastructure, Toolbox
4. **Scalable later** — each module can be extracted to a service

---

## 📋 Feature Checklist

### Phase 1 — Foundation ✅
- [x] .NET 11 Preview with C# 14 features
- [x] Ollama local LLM integration
- [x] Microsoft Agent Framework with IChatClient
- [x] Session-based chat memory (Redis)
- [x] SSE streaming token-by-token
- [x] SignalR real-time hub

### Phase 2 — Knowledge & RAG ✅
- [x] PostgreSQL + pgvector with HNSW index
- [x] PDF and text document ingestion
- [x] Configurable chunking with overlap
- [x] Semantic similarity search
- [x] Automatic RAG context injection

### Phase 3 — MCP Toolbox ✅
- [x] SysAdmin: ListProcesses, KillProcess, GetSystemInfo, GetTopProcesses
- [x] Git: Status, Log, Diff, Commit, Branches (via LibGit2Sharp)
- [x] FileSystem: Read, Write, List, Search, Delete (sandboxed)
- [x] SQL: Schema, Query (SELECT-only), Analyze
- [x] DateTime: Current time, date diff, add time
- [x] Calculator: Expression evaluation, statistics

### Phase 4 — Security & Testing ✅
- [x] SystemGuardFilter (SQL/command/prompt injection prevention)
- [x] FileSystemSandbox (path restriction)
- [x] xUnit unit tests with FluentAssertions
- [x] NSubstitute mocking
- [x] AI Judge quality evaluator

### Phase 5 — Advanced AI ✅
- [x] Custom Ollama Modelfile (embedded system prompt)
- [x] AutonomousMonitorService (PeriodicTimer BackgroundService)
- [x] Multi-agent team orchestration
- [x] Sequential workflow engine
- [x] Keyword-based termination strategy
- [x] Intent-based agent routing

### Phase 6 — Observability ✅
- [x] OpenTelemetry distributed tracing
- [x] Jaeger trace visualization
- [x] Prometheus metrics
- [x] Grafana dashboards
- [x] Structured logging
- [x] Health check endpoints

---

## 🤝 Contributing

1. Fork the repository
2. Create a feature branch: `git checkout -b feat/my-feature`
3. Commit with conventional commits: `feat: add websocket reconnection`
4. Push and create a Pull Request

---

## 📄 License

MIT License — see [LICENSE](LICENSE) for details.

---

<div align="center">
Built with 💙 using Microsoft Agent Framework + .NET 11 + Ollama
<br/>
<em>100% local AI. Zero cloud dependencies. Full privacy.</em>
</div>

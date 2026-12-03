Corporate HR RAG Assistant 🤖📚
Enterprise-ready modular backend application built with ASP.NET Core (.NET 9), implementing an intelligent HR assistant powered by the RAG (Retrieval-Augmented Generation) pattern. The project integrates with the Azure OpenAI / AI Foundry ecosystem, uses MS SQL Server for data and vector persistence, and leverages Redis for fault-tolerant caching and token budget optimization.

🏗️ Architecture & Key Features
Hybrid Retrieval:
Vector Search: Semantic search based on meaning using cosine similarity over embeddings (text-embedding-3-small).
Lexical Search: Full-text keyword search in the database using built-in SQL Server Full-Text Search (CONTAINSTABLE).
RRF (Reciprocal Rank Fusion): Ranking fusion algorithm combining semantic and lexical search results to surface the most relevant text chunks.
Model Routing & Cost Optimization:
Evaluates incoming user request complexity (Low / Middle / High).
Automatically routes requests to lightweight/cost-effective models (e.g., gpt-4.1-nano) for routine tasks and powerful models for complex reasoning.
Resilience & Caching:
Request complexity caching in Redis (Cache-Aside pattern).
Protection against external call failures using Polly (timeouts, exponential backoff retries against transient network faults and 429 Too Many Requests errors).
Graceful Degradation: If Redis is temporarily unavailable, the application falls back seamlessly to AI evaluation without crashing.
Secret Management:
Secure configuration and connection string management via Azure Key Vault and .NET User Secrets.
🛠️ Tech Stack
Platform: .NET 9, ASP.NET Core Minimal API
Database: MS SQL Server, Entity Framework Core 9 (with Full-Text Search and custom SQL stored procedures)
Caching: Redis (StackExchange.Redis)
AI & Embeddings: Azure OpenAI / Azure AI Foundry (gpt-4.1-mini, gpt-4.1-nano, text-embedding-3-small)
Resilience: Polly
Logging: Serilog (Console & File sinks with daily rolling)
Testing: NUnit, Moq, FluentAssertions, SQLite In-Memory
📂 Project Structure
TEXT


CorporateHRBot/
│
├── Endpoints/              # Minimal API endpoints (DocumentEndpoints, etc.)
├── Entities/               # Domain and database models (DocumentChunkEntity, etc.)
├── Extensions/             # Dependency Injection extensions
├── Helpers/                # Utility classes and helpers
├── Infrastructure/
│   ├── Migrations/         # EF Core migrations (including FTS and stored procedures)
│   ├── Repositories/       # Data access repositories (DocumentsRepository)
│   └── HrRagDbContext.cs   # EF Core database context
├── Options/                # Configuration classes (AzureOpenAIOptions, RedisOptions)
├── Services/               # Business logic (HrRagService, ModelEvaluatorToolService)
├── appsettings.json        # Base configuration
└── Program.cs              # Entry point, pipeline configuration, and middleware setup
🚀 Quick Start (Local Development)
Prerequisites
.NET 11 SDK installed
Running SQL Server (LocalDB, SQL Server Express, or Developer Edition)
Running Redis (via Docker)
1. Clone the Repository
BASH


git clone https://github.com/your-username/corporate-hr-rag-bot.git
cd corporate-hr-rag-bot
2. Run Local Redis via Docker
BASH


docker run --name corporate-hr-redis -p 6379:6379 -d redis:7-alpine
3. Configure User Secrets
For security reasons, secrets are not stored in the repository. Configure them locally using .NET User Secrets:

BASH


dotnet user-secrets init

# Database
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost\\SQLEXPRESS;Database=HrRagDatabase;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true"

# Azure OpenAI
dotnet user-secrets set "AzureOpenAI:Endpoint" "https://<your-resource>.openai.azure.com/"
dotnet user-secrets set "AzureOpenAI:ApiKey" "your-api-key"
dotnet user-secrets set "AzureOpenAI:EmbeddingModel" "text-embedding-3-small"
dotnet user-secrets set "AzureOpenAI:BaseEvaluateModel" "complexity-evaluator"
dotnet user-secrets set "AzureOpenAI:LowComplexityModel" "hr-rag-fast"
dotnet user-secrets set "AzureOpenAI:MiddleComplexityModel" "hr-rag-standard"
dotnet user-secrets set "AzureOpenAI:HighComplexityModel" "hr-rag-advanced"

# Redis
dotnet user-secrets set "Redis:ConnectionString" "localhost:6379"
dotnet user-secrets set "Redis:InstanceName" "CorporateHRBot:"
4. Run the Application
EF Core migrations will be applied automatically upon startup.

BASH


dotnet run --project CorporateHRBot/CorporateHRBot.csproj
Once running, open your browser and navigate to:
https://localhost:5001/swagger (or the port specified in your console output).

🧪 Testing
The project includes unit and integration tests covering repositories, hybrid search logic, and RRF merging.

Run tests:

BASH


dotnet test
📈 Roadmap

 Offload document parsing and chunking to a background worker (BackgroundService) with job statuses (Processing / Ready / Failed).

 Implement multi-tenancy (CompanyId / TenantId filtering at the database and FTS levels).

 Add an automated evaluation suite to measure RAG answer quality (RAG Evaluation Suite).

 Migrate vector search to Azure AI Search for large-scale enterprise databases.
📄 License
This project is licensed under the MIT License. See the LICENSE file for details.
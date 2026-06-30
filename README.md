# AgenticAI-Logistics-Usecase

**Logistics Email Intelligence Platform** — an enterprise email automation pipeline for logistics & transportation companies, built with **C# (.NET 8)**, **Azure OpenAI**, and **Semantic Kernel**.

The system ingests inbound operational emails (load status inquiries, freight rate requests, new order requests), classifies them, extracts structured entities, calls the relevant backend logistics API, drafts a context-aware reply, and routes the draft to a human reviewer before it's sent.

## Problem It Solves

Logistics companies receive high volumes of inbound email across categories like load status inquiries, quick quote requests, and order creation requests. Manually triaging, extracting data from, and replying to these emails is slow and error-prone. This pipeline automates classification, entity extraction, and reply drafting end-to-end, while keeping a human reviewer in the loop before anything is sent.

## Pipeline

```
Inbound Email (subject + body)
        │
        ▼
┌─────────────────────────────┐
│   EmailPipelineOrchestrator   │  ← Semantic Kernel orchestration layer
└─────────────────────────────┘
        │
        ├──► [1] ClassificationPlugin (SK semantic function)
        │         └─► Azure OpenAI GPT-4o → LoadStatus | QuickQuote | OrderCreate | Unknown
        │
        ├──► [2] EntityExtractionPlugin (SK semantic function, type-specific prompt)
        │         └─► Azure OpenAI GPT-4o → structured JSON entities
        │
        ├──► [3] ExternalApiPlugin (SK native function)
        │         └─► LogisticsApiService → LoadStatus / QuickQuote / OrderCreate API
        │
        ├──► [4] ReplyGenerationPlugin (SK semantic function)
        │         └─► Azure OpenAI GPT-4o → draft subject + body
        │
        └──► [5] HumanReviewService
                  └─► Draft queued for approve / edit / reject before sending
```

If the classifier can't confidently categorize an email, it's routed straight to a manual-review queue instead of attempting extraction.

## Tech Stack

| Layer | Technology |
|---|---|
| Runtime | .NET 8 (C#), ASP.NET Core minimal APIs |
| Agent orchestration | Microsoft Semantic Kernel 1.32 |
| LLM | Azure OpenAI (GPT-4o), via `DefaultAzureCredential` |
| Secrets | Azure Key Vault |
| Resilience | Polly (exponential backoff retry on the logistics API HTTP client) |
| Logging / Telemetry | Serilog (console sink) + Application Insights |
| Testing | xUnit, Moq, FluentAssertions; `WebApplicationFactory` for integration tests |

## Repository Structure

```
AgenticAI-Logistics-Usecase/
├── logistics-email-processor-spec.md          # Full functional/non-functional spec for the system
└── LogisticsEmailProcessor/
    ├── LogisticsEmailProcessor.sln
    ├── src/
    │   ├── LogisticsEmailProcessor.Api/         # ASP.NET Core minimal API host
    │   │   ├── Program.cs                       # DI wiring, Semantic Kernel setup, route mapping
    │   │   ├── Functions/
    │   │   │   └── ProcessEmailFunction.cs       # /api/email/* endpoint handlers
    │   │   ├── Prompts/                          # Semantic Kernel prompt templates (one folder per skill)
    │   │   │   ├── ClassifyEmail/
    │   │   │   ├── ExtractLoadStatus/
    │   │   │   ├── ExtractQuickQuote/
    │   │   │   ├── ExtractOrderCreate/
    │   │   │   └── GenerateReply/
    │   │   ├── appsettings.json
    │   │   └── appsettings.Development.json
    │   └── LogisticsEmailProcessor.Core/        # Domain logic, plugins, services, models
    │       ├── Services/
    │       │   ├── EmailPipelineOrchestrator.cs  # Coordinates the 5-step pipeline
    │       │   ├── LogisticsApiService.cs        # HTTP client wrapper for the external logistics API
    │       │   └── HumanReviewService.cs         # In-memory pending-review queue + decision handling
    │       ├── Plugins/
    │       │   ├── ClassificationPlugin.cs        # SK semantic function wrapper
    │       │   ├── EntityExtractionPlugin.cs      # SK semantic function wrapper (per classification)
    │       │   ├── ExternalApiPlugin.cs            # SK native function — calls LogisticsApiService
    │       │   └── ReplyGenerationPlugin.cs        # SK semantic function wrapper
    │       ├── Models/
    │       │   ├── EmailMessage.cs / EmailDraft.cs / ClassificationResult.cs / ReviewDecision.cs
    │       │   ├── Entities/                       # LoadStatusEntities, QuickQuoteEntities, OrderCreateEntities
    │       │   ├── ApiRequest/                      # Per-classification request DTOs
    │       │   └── ApiResponse/                     # Per-classification response DTOs
    │       └── Configuration/
    │           └── AppSettings.cs
    └── tests/
        ├── LogisticsEmailProcessor.Core.Tests/        # Unit tests (Classification, EntityExtraction, Orchestrator)
        └── LogisticsEmailProcessor.Integration.Tests/  # End-to-end pipeline tests via WebApplicationFactory
```

## Email Classification & Entity Extraction

| Classification | Extracted Entities |
|---|---|
| `LoadStatus` | LoadId, ShipperName, OriginCity, DestinationCity, ExpectedDeliveryDate |
| `QuickQuote` | OriginCity, DestinationCity, CargoType, Weight, PickupDate, ServiceLevel |
| `OrderCreate` | ShipperName, ConsigneeName, OriginAddress, DestinationAddress, CargoDescription, Weight, Dimensions, PickupDate, SpecialInstructions |
| `Unknown` | Routed to manual review queue with a rationale; no extraction attempted |

Each classification's extraction prompt lives under `LogisticsEmailProcessor.Api/Prompts/Extract<Type>/skprompt.txt`, paired with a `config.json` defining the Semantic Kernel function settings.

## REST API

| Method | Endpoint | Description |
|---|---|---|
| `POST` | `/api/email/process` | Run an inbound email through the full classify → extract → call API → draft pipeline |
| `GET` | `/api/email/pending` | List all drafts currently awaiting human review |
| `POST` | `/api/email/{messageId}/review` | Submit a reviewer decision (`Approved`, `EditedAndApproved`, or `Rejected`) |
| `GET` | `/health` | Health check |

## Non-Functional Requirements (from the spec)

| Attribute | Requirement |
|---|---|
| Latency | End-to-end pipeline under 10 seconds, excluding human review time |
| Security | Azure Managed Identity for OpenAI access; secrets stored in Azure Key Vault |
| Observability | Structured logging via Serilog; Application Insights telemetry |
| Scalability | Stateless pipeline; deployable as an Azure Function or Worker Service |
| Testability | Unit-testable Semantic Kernel functions; mockable external API |
| Extensibility | New classification types can be added without changing the core pipeline |

## Prerequisites

- .NET 8 SDK
- An Azure OpenAI resource with a GPT-4o deployment
- Azure credentials available to `DefaultAzureCredential` (e.g. via `az login`, a managed identity, or environment variables) for both Azure OpenAI and (optionally) Key Vault
- A reachable logistics backend API (or a mock/stub) implementing the load status, quick quote, and order creation endpoints

## Configuration

Settings live in `LogisticsEmailProcessor.Api/appsettings.json` (override per-environment in `appsettings.Development.json`):

```json
{
  "AppSettings": {
    "AzureOpenAI": {
      "Endpoint": "https://<your-resource-name>.openai.azure.com/",
      "DeploymentName": "gpt-4o"
    },
    "LogisticsApi": {
      "BaseUrl": "https://<your-logistics-api-host>/",
      "LoadStatusPath": "/api/loads/status",
      "QuickQuotePath": "/api/quotes/quick",
      "OrderCreatePath": "/api/orders/create",
      "TimeoutSeconds": 30,
      "MaxRetries": 3
    },
    "Pipeline": {
      "UnknownClassificationThreshold": 0.5,
      "EnableHumanReview": true
    },
    "KeyVaultUri": "https://<your-key-vault-name>.vault.azure.net/"
  }
}
```

Replace the placeholder values with your actual Azure OpenAI endpoint/deployment, logistics API host, and (optionally) Key Vault URI before running.

## Build & Run

```bash
git clone https://github.com/technology-reboot/AgenticAI-Logistics-Usecase.git
cd AgenticAI-Logistics-Usecase/LogisticsEmailProcessor

dotnet restore
dotnet build

# Run the API
dotnet run --project src/LogisticsEmailProcessor.Api
```

The API listens for requests at the configured Kestrel endpoint (see `launchSettings.json` / console output for the exact port) and exposes `/api/email/*` and `/health`.

### Example request

```bash
curl -X POST http://localhost:<port>/api/email/process \
  -H "Content-Type: application/json" \
  -d '{
    "messageId": "msg-001",
    "from": "ops@shipperco.com",
    "subject": "Status update needed",
    "body": "Hi, can you give me an update on load LD-48213 from Chicago to Dallas?"
  }'
```

## Running Tests

```bash
dotnet test
```

This runs both the unit test suite (`LogisticsEmailProcessor.Core.Tests` — classification, entity extraction, and orchestrator logic with mocked dependencies) and the integration suite (`LogisticsEmailProcessor.Integration.Tests` — full pipeline exercised through `WebApplicationFactory`).

## Project Documentation

See [`logistics-email-processor-spec.md`](logistics-email-processor-spec.md) for the full functional and non-functional specification this implementation follows, including detailed requirements for classification, entity extraction, external API integration, reply generation, and the human review workflow.

## About

Part of the **Technology Reboot** Agentic AI training series, demonstrating a production-style enterprise agentic workflow built on Microsoft's Semantic Kernel and Azure OpenAI rather than a Python-based agent framework — useful as a reference for .NET shops adopting agentic patterns.

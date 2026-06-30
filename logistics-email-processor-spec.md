# Claude Spec: Logistics Email Processing System
## Azure OpenAI + Semantic Kernel (C#)

---

## 1. Project Overview

**Solution Name:** Logistics Email Intelligence Platform  
**Technology Stack:** C# (.NET 8), Azure OpenAI, Semantic Kernel  
**Domain:** Logistics & Transportation  
**Pattern:** Email → Classify → Extract Entities → Call External API → Draft Reply → Human Review

---

## 2. Problem Statement

Enterprises in the logistics domain receive high volumes of inbound emails across operational categories such as load status inquiries, quick quote requests, and order creation requests. Manual triaging, entity extraction, and response generation is slow and error-prone.

This solution automates the pipeline using Azure OpenAI via Semantic Kernel, routing each email to the correct handler, extracting structured entities, invoking the appropriate external API, and drafting a response for human review before dispatch.

---

## 3. Functional Requirements

### 3.1 Email Classification
- Accept raw inbound email (subject + body) as input
- Classify into one of the following categories:
  - `LoadStatus` — Inquiry about the status of an existing shipment/load
  - `QuickQuote` — Request for freight pricing/rate quote
  - `OrderCreate` — Request to create a new shipment order
  - `Unknown` — Cannot be classified with confidence
- Return classification label and confidence rationale

### 3.2 Entity Extraction (per classification)
| Classification | Entities to Extract |
|---|---|
| `LoadStatus` | LoadId, ShipperName, OriginCity, DestinationCity, ExpectedDeliveryDate |
| `QuickQuote` | OriginCity, DestinationCity, CargoType, Weight, PickupDate, ServiceLevel |
| `OrderCreate` | ShipperName, ConsigneeName, OriginAddress, DestinationAddress, CargoDescription, Weight, Dimensions, PickupDate, SpecialInstructions |

### 3.3 External API Integration
- For each classification, call a corresponding external REST API endpoint
- Pass extracted entities as the request payload
- Handle success and error responses gracefully
- Return structured API response for use in reply generation

### 3.4 Reply Generation
- Generate a professional, context-aware email reply based on the API response
- Include relevant data points from the API response inline
- Maintain tone appropriate for B2B logistics communication
- Flag any missing entity values or API errors in the draft

### 3.5 Human Review Interface
- Present draft reply to a human reviewer before sending
- Allow the reviewer to edit, approve, or reject the draft
- Log the review decision and any edits made

---

## 4. Non-Functional Requirements

| Attribute | Requirement |
|---|---|
| Latency | End-to-end pipeline < 10 seconds (excluding human review) |
| Security | Azure Managed Identity for OpenAI; secrets in Azure Key Vault |
| Observability | Structured logging via Serilog; Application Insights telemetry |
| Scalability | Stateless pipeline; deployable as Azure Function or Worker Service |
| Testability | Unit-testable kernel functions; mock external API in test mode |
| Extensibility | New classification types added without changing core pipeline |

---

## 5. Solution Architecture

```
Inbound Email (raw text)
        │
        ▼
┌─────────────────────────┐
│  EmailPipelineOrchestrator │  ← Semantic Kernel Orchestration Layer
└─────────────────────────┘
        │
        ├──► [1] ClassificationPlugin (SK Semantic Function)
        │         └─► Azure OpenAI GPT-4o
        │
        ├──► [2] EntityExtractionPlugin (SK Semantic Function, type-specific prompt)
        │         └─► Azure OpenAI GPT-4o → JSON structured output
        │
        ├──► [3] ExternalApiPlugin (SK Native Function)
        │         └─► HTTP client → LogisticsApiService
        │              (LoadStatusApi | QuoteApi | OrderApi)
        │
        ├──► [4] ReplyGenerationPlugin (SK Semantic Function)
        │         └─► Azure OpenAI GPT-4o
        │
        └──► [5] HumanReviewService
                  └─► Draft presented for approval/edit/reject
```

---

## 6. Project Structure

```
LogisticsEmailProcessor/
├── src/
│   ├── LogisticsEmailProcessor.Core/
│   │   ├── Models/
│   │   │   ├── EmailMessage.cs
│   │   │   ├── ClassificationResult.cs
│   │   │   ├── Entities/
│   │   │   │   ├── LoadStatusEntities.cs
│   │   │   │   ├── QuickQuoteEntities.cs
│   │   │   │   └── OrderCreateEntities.cs
│   │   │   ├── ApiRequest/
│   │   │   │   ├── LoadStatusApiRequest.cs
│   │   │   │   ├── QuickQuoteApiRequest.cs
│   │   │   │   └── OrderCreateApiRequest.cs
│   │   │   ├── ApiResponse/
│   │   │   │   ├── LoadStatusApiResponse.cs
│   │   │   │   ├── QuickQuoteApiResponse.cs
│   │   │   │   └── OrderCreateApiResponse.cs
│   │   │   ├── EmailDraft.cs
│   │   │   └── ReviewDecision.cs
│   │   ├── Plugins/
│   │   │   ├── ClassificationPlugin.cs
│   │   │   ├── EntityExtractionPlugin.cs
│   │   │   ├── ExternalApiPlugin.cs
│   │   │   └── ReplyGenerationPlugin.cs
│   │   ├── Prompts/
│   │   │   ├── ClassifyEmail/
│   │   │   │   ├── skprompt.txt
│   │   │   │   └── config.json
│   │   │   ├── ExtractLoadStatus/
│   │   │   │   ├── skprompt.txt
│   │   │   │   └── config.json
│   │   │   ├── ExtractQuickQuote/
│   │   │   │   ├── skprompt.txt
│   │   │   │   └── config.json
│   │   │   ├── ExtractOrderCreate/
│   │   │   │   ├── skprompt.txt
│   │   │   │   └── config.json
│   │   │   └── GenerateReply/
│   │   │       ├── skprompt.txt
│   │   │       └── config.json
│   │   ├── Services/
│   │   │   ├── IEmailPipelineOrchestrator.cs
│   │   │   ├── EmailPipelineOrchestrator.cs
│   │   │   ├── ILogisticsApiService.cs
│   │   │   ├── LogisticsApiService.cs
│   │   │   └── HumanReviewService.cs
│   │   └── Configuration/
│   │       └── AppSettings.cs
│   │
│   └── LogisticsEmailProcessor.Api/      ← Host: Azure Function / ASP.NET Core
│       ├── Program.cs
│       ├── Functions/
│       │   └── ProcessEmailFunction.cs
│       └── appsettings.json
│
└── tests/
    ├── LogisticsEmailProcessor.Core.Tests/
    │   ├── ClassificationPluginTests.cs
    │   ├── EntityExtractionPluginTests.cs
    │   └── OrchestratorTests.cs
    └── LogisticsEmailProcessor.Integration.Tests/
        └── PipelineIntegrationTests.cs
```

---

## 7. Data Models

### 7.1 EmailMessage
```csharp
public record EmailMessage(
    string MessageId,
    string From,
    string To,
    string Subject,
    string Body,
    DateTime ReceivedAt
);
```

### 7.2 ClassificationResult
```csharp
public enum EmailClassification
{
    LoadStatus,
    QuickQuote,
    OrderCreate,
    Unknown
}

public record ClassificationResult(
    EmailClassification Classification,
    double Confidence,
    string Rationale
);
```

### 7.3 LoadStatusEntities
```csharp
public record LoadStatusEntities(
    string? LoadId,
    string? ShipperName,
    string? OriginCity,
    string? DestinationCity,
    string? ExpectedDeliveryDate
);
```

### 7.4 QuickQuoteEntities
```csharp
public record QuickQuoteEntities(
    string? OriginCity,
    string? DestinationCity,
    string? CargoType,
    string? Weight,
    string? PickupDate,
    string? ServiceLevel
);
```

### 7.5 OrderCreateEntities
```csharp
public record OrderCreateEntities(
    string? ShipperName,
    string? ConsigneeName,
    string? OriginAddress,
    string? DestinationAddress,
    string? CargoDescription,
    string? Weight,
    string? Dimensions,
    string? PickupDate,
    string? SpecialInstructions
);
```

### 7.6 EmailDraft
```csharp
public record EmailDraft(
    string MessageId,
    EmailClassification Classification,
    string DraftSubject,
    string DraftBody,
    string ApiResponseSummary,
    bool HasMissingEntities,
    List<string> MissingEntityNames,
    DateTime GeneratedAt
);
```

### 7.7 ReviewDecision
```csharp
public enum ReviewAction { Approved, EditedAndApproved, Rejected }

public record ReviewDecision(
    string MessageId,
    ReviewAction Action,
    string FinalBody,
    string ReviewerNotes,
    DateTime ReviewedAt
);
```

---

## 8. Semantic Kernel Plugins

### 8.1 ClassificationPlugin

**Type:** Semantic Function (prompt-based)  
**Input:** Raw email subject + body  
**Output:** JSON `{ "classification": "LoadStatus|QuickQuote|OrderCreate|Unknown", "confidence": 0.0-1.0, "rationale": "..." }`

**Prompt file (`ClassifyEmail/skprompt.txt`):**
```
You are an expert email classifier for a Logistics and Transportation enterprise.

Classify the following email into exactly one of these categories:
- LoadStatus: The sender wants to know the current status, location, or ETA of a shipment or load.
- QuickQuote: The sender is requesting a freight rate, price estimate, or quote for moving cargo.
- OrderCreate: The sender wants to create, book, or place a new shipment order.
- Unknown: The email does not clearly fit any of the above categories.

Return ONLY a JSON object in this exact format, no markdown, no explanation:
{"classification":"<category>","confidence":<0.0-1.0>,"rationale":"<brief reason>"}

Email Subject: {{$subject}}
Email Body:
{{$body}}
```

**Config (`ClassifyEmail/config.json`):**
```json
{
  "schema": 1,
  "description": "Classifies an inbound logistics email",
  "execution_settings": {
    "default": {
      "max_tokens": 200,
      "temperature": 0.0,
      "top_p": 1.0
    }
  },
  "input_variables": [
    { "name": "subject", "description": "Email subject line" },
    { "name": "body", "description": "Email body text" }
  ]
}
```

---

### 8.2 EntityExtractionPlugin

**Type:** Semantic Function (three prompt variants, one per classification)  
**Input:** Email body + classification type  
**Output:** JSON object with typed entity fields; use `null` for missing values

**Prompt file (`ExtractLoadStatus/skprompt.txt`):**
```
You are an entity extraction assistant for a Logistics company.

Extract the following entities from the email body below. 
Return ONLY a JSON object. Use null for any field that is not mentioned.

Fields to extract:
- loadId: The load, shipment, or tracking number (string or null)
- shipperName: Name of the shipper or sender company (string or null)
- originCity: City where shipment originated (string or null)
- destinationCity: City where shipment is going (string or null)
- expectedDeliveryDate: Expected or requested delivery date (ISO 8601 string or null)

Email Body:
{{$body}}
```

*(Similar prompts exist for ExtractQuickQuote and ExtractOrderCreate with their respective fields.)*

---

### 8.3 ExternalApiPlugin

**Type:** Native Function (C# HTTP client)  
**Routing logic:** Switch on `EmailClassification` enum → call appropriate API endpoint  
**Error handling:** Retry with exponential backoff (Polly); return structured error on failure

```csharp
[KernelFunction("call_logistics_api")]
[Description("Calls the appropriate external Logistics API based on classification and extracted entities")]
public async Task<string> CallLogisticsApiAsync(
    string classification,
    string entitiesJson,
    CancellationToken cancellationToken = default)
```

---

### 8.4 ReplyGenerationPlugin

**Type:** Semantic Function  
**Input:** Original email, classification, extracted entities, API response  
**Output:** Draft reply (subject + body)

**Prompt file (`GenerateReply/skprompt.txt`):**
```
You are a professional email response writer for a Logistics and Transportation company.

Using the information below, draft a clear, professional, and helpful reply to the customer email.

Guidelines:
- Be concise and professional (B2B logistics tone)
- Include all relevant data from the API response
- If any required information was missing, politely note what the customer should provide
- Do not invent data; only use what is in the API response
- Format the reply as: Subject on first line, blank line, then body

Classification: {{$classification}}
Customer Email:
{{$originalEmail}}

Extracted Entities:
{{$entities}}

API Response Data:
{{$apiResponse}}
```

---

## 9. Core Service: EmailPipelineOrchestrator

### Interface
```csharp
public interface IEmailPipelineOrchestrator
{
    Task<EmailDraft> ProcessAsync(EmailMessage email, CancellationToken ct = default);
}
```

### Pipeline Steps (sequential)
1. **Classify** — invoke `ClassificationPlugin` with subject + body
2. **Extract** — invoke appropriate `EntityExtractionPlugin` variant based on classification
3. **Validate** — check for null/missing required entities; populate `MissingEntityNames`
4. **API Call** — invoke `ExternalApiPlugin` with classification + entities JSON
5. **Draft** — invoke `ReplyGenerationPlugin` with all context
6. **Return** — return `EmailDraft` for human review

### Error Handling Strategy
| Stage | Error | Behavior |
|---|---|---|
| Classification | LLM returns Unknown | Route to manual queue; skip API call |
| Entity Extraction | JSON parse failure | Retry once; on failure, mark entities as empty |
| External API | HTTP 4xx | Include error detail in draft; flag for review |
| External API | HTTP 5xx / timeout | Retry 3× with backoff; surface error in draft |
| Reply Generation | LLM error | Return raw API response as fallback draft |

---

## 10. Configuration & DI Setup

### AppSettings
```csharp
public class AppSettings
{
    public AzureOpenAISettings AzureOpenAI { get; set; } = new();
    public LogisticsApiSettings LogisticsApi { get; set; } = new();
}

public class AzureOpenAISettings
{
    public string Endpoint { get; set; } = string.Empty;
    public string DeploymentName { get; set; } = string.Empty;
    // API Key sourced from Azure Key Vault at runtime; not stored here
}

public class LogisticsApiSettings
{
    public string BaseUrl { get; set; } = string.Empty;
    public string LoadStatusPath { get; set; } = "/api/loads/status";
    public string QuickQuotePath { get; set; } = "/api/quotes/quick";
    public string OrderCreatePath { get; set; } = "/api/orders/create";
    public int TimeoutSeconds { get; set; } = 30;
}
```

### Program.cs (DI Registration)
```csharp
builder.Services.AddSingleton<Kernel>(sp =>
{
    var settings = sp.GetRequiredService<IOptions<AppSettings>>().Value;
    var kernelBuilder = Kernel.CreateBuilder();
    kernelBuilder.AddAzureOpenAIChatCompletion(
        deploymentName: settings.AzureOpenAI.DeploymentName,
        endpoint: settings.AzureOpenAI.Endpoint,
        credentials: new DefaultAzureCredential()  // Managed Identity
    );
    var kernel = kernelBuilder.Build();
    kernel.ImportPluginFromPromptDirectory("Prompts/ClassifyEmail", "ClassifyEmail");
    kernel.ImportPluginFromPromptDirectory("Prompts/ExtractLoadStatus", "ExtractLoadStatus");
    kernel.ImportPluginFromPromptDirectory("Prompts/ExtractQuickQuote", "ExtractQuickQuote");
    kernel.ImportPluginFromPromptDirectory("Prompts/ExtractOrderCreate", "ExtractOrderCreate");
    kernel.ImportPluginFromPromptDirectory("Prompts/GenerateReply", "GenerateReply");
    return kernel;
});

builder.Services.AddHttpClient<ILogisticsApiService, LogisticsApiService>()
    .AddPolicyHandler(GetRetryPolicy());

builder.Services.AddScoped<IEmailPipelineOrchestrator, EmailPipelineOrchestrator>();
builder.Services.AddScoped<HumanReviewService>();
```

---

## 11. Key NuGet Packages

| Package | Version | Purpose |
|---|---|---|
| `Microsoft.SemanticKernel` | 1.x latest | Orchestration, plugins, prompt management |
| `Microsoft.SemanticKernel.Connectors.AzureOpenAI` | 1.x latest | Azure OpenAI chat completion connector |
| `Azure.Identity` | latest | Managed Identity / DefaultAzureCredential |
| `Azure.Security.KeyVault.Secrets` | latest | Secrets management |
| `Polly.Extensions.Http` | latest | Retry / circuit breaker for external API |
| `Serilog.AspNetCore` | latest | Structured logging |
| `Microsoft.ApplicationInsights.AspNetCore` | latest | Telemetry |
| `System.Text.Json` | built-in | JSON serialization |

---

## 12. Prompt Engineering Guidelines

| Concern | Guideline |
|---|---|
| JSON output | Always instruct the model to return only raw JSON (no markdown fences) |
| Temperature | Use `0.0` for classification and extraction; `0.3–0.5` for reply generation |
| Null handling | Explicitly instruct `null` (not empty string) for missing entities |
| Hallucination guard | Instruct reply generator "do not invent data; only use API response" |
| Token budget | Classification: 200 max; Extraction: 400 max; Reply: 800 max |
| Versioning | Store prompt versions in source control; track prompt changes alongside model deployments |

---

## 13. Human Review Interface Contract

The `HumanReviewService` exposes:

```csharp
// Present draft for review (returns reviewer's decision)
Task<ReviewDecision> SubmitForReviewAsync(EmailDraft draft, CancellationToken ct);

// Retrieve all pending drafts
Task<IEnumerable<EmailDraft>> GetPendingDraftsAsync(CancellationToken ct);

// Log final decision
Task LogDecisionAsync(ReviewDecision decision, CancellationToken ct);
```

The review UI (out of scope for this spec) calls `GetPendingDraftsAsync` and renders each draft for the agent. The agent can edit the body inline before approving.

---

## 14. Observability & Logging

- Log structured events at each pipeline stage: `EmailReceived`, `Classified`, `EntitiesExtracted`, `ApiCalled`, `DraftGenerated`, `ReviewCompleted`
- Capture `MessageId`, `Classification`, `ConfidenceScore`, `ApiStatusCode`, `ReviewAction` in every log entry
- Push telemetry to Application Insights via the SK built-in telemetry hooks
- Alert on: classification `Unknown` rate > 10%; API failure rate > 5%; review rejection rate > 20%

---

## 15. Security Considerations

- Azure OpenAI accessed via Managed Identity (`DefaultAzureCredential`); no API keys in code or config files
- External Logistics API credentials stored in Azure Key Vault; injected at startup via `SecretClient`
- Email content treated as PII; do not log raw email bodies — log only metadata (sender domain, message ID, classification)
- Input sanitization: strip HTML tags from email body before passing to LLM
- Output validation: validate LLM JSON output schema before use; reject and retry on schema violation

---

## 16. Testing Strategy

### Unit Tests
- `ClassificationPluginTests`: mock SK kernel; assert correct classification JSON parsing
- `EntityExtractionPluginTests`: mock SK responses; assert entity mapping for each classification type
- `ExternalApiPluginTests`: mock `HttpClient`; assert correct API endpoint routing and payload construction
- `OrchestratorTests`: mock all plugins; verify pipeline sequencing and error propagation

### Integration Tests
- Run against Azure OpenAI with real prompts using curated email fixtures (10 per classification)
- Assert classification accuracy ≥ 90% on test set
- Assert entity recall ≥ 85% on test set
- Mock external Logistics API with WireMock.Net

### Test Data
Create a fixture library of 30+ representative emails:
- 10 × LoadStatus (varied: tracking number present/absent, multiple languages)
- 10 × QuickQuote (varied: partial information, different cargo types)
- 10 × OrderCreate (varied: complete vs incomplete entities)
- 5 × Unknown / ambiguous
- 5 × Edge cases (empty body, non-English, very long email)

---

## 17. Extension Points

| Extension | Approach |
|---|---|
| New classification type | Add enum value + prompt directory + entity model + API route; no orchestrator changes |
| Multi-language support | Add language detection step before classification; pass `language` hint to prompts |
| Confidence threshold routing | Add configurable threshold; route low-confidence emails to manual review |
| Async email processing | Wrap orchestrator in Azure Service Bus consumer for high-volume scenarios |
| Reply send automation | Add post-review step to call email dispatch API when reviewer approves |
| Audit trail | Persist full pipeline state (email → classification → entities → API → draft → review) to Cosmos DB |

---

## 18. Out of Scope (This Spec)

- Email ingestion mechanism (Exchange, IMAP, SendGrid Inbound Parse — pluggable)
- Review UI front-end implementation
- Actual external Logistics API implementation (mocked via interface)
- Authentication/authorization for the review workflow
- Multi-tenant support
- Fine-tuning of the Azure OpenAI models

---

## 19. Acceptance Criteria

| ID | Criterion |
|---|---|
| AC-01 | Given a LoadStatus email with LoadId present, system classifies correctly and returns load status from API in the draft |
| AC-02 | Given a QuickQuote email with all entities, system returns a formatted rate quote in the draft |
| AC-03 | Given an OrderCreate email with missing Destination, draft flags the missing field and prompts customer to provide it |
| AC-04 | Given an Unknown email, system routes to manual queue and does not call external API |
| AC-05 | Given an external API 500 error, system retries 3 times and surfaces error message in draft without crashing |
| AC-06 | Human reviewer can edit draft body and approve; decision is logged with timestamp |
| AC-07 | Classification accuracy ≥ 90% on test fixture set |
| AC-08 | Full pipeline executes in < 10 seconds under normal load |

---

*Spec version: 1.0 | Domain: Logistics & Transportation | Stack: C# .NET 8 + Azure OpenAI + Semantic Kernel*

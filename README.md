# ADOm8 Dynatrace Capability Pack

Ingests Dynatrace Davis AI problem events into the ADOm8 autonomous engineering platform.
When Davis detects an actionable problem it publishes to an Azure Service Bus topic; this
pack consumes the event, normalizes it into an `ADOm8WorkItemRequest`, and forwards it to
the ADOm8 core ingestion pipeline via HTTP POST, where the Coding Agent picks it up and
begins remediation.

```
Dynatrace Davis AI
       │  Azure Service Bus notification
       ▼
adom8-incidents (topic)
       │
  adom8 (subscription)
       │  ServiceBusTrigger
       ▼
DynatraceIngestFunction
       │  HTTP POST /api/workitems
       ▼
ADOm8 Core Ingestion API
       │
       ▼
Coding Agent → Azure DevOps PR
```

---

## ADOm8 Setup

### 1. Deploy Infrastructure

```bash
# Create or target an existing resource group
az group create --name rg-adom8-dynatrace --location eastus

# Deploy — creates Service Bus, Key Vault, Function App
az deployment group create \
  --resource-group rg-adom8-dynatrace \
  --template-file bicep/main.bicep \
  --parameters \
      adom8IngestionUrl="https://<your-adom8-core-host>" \
      environment="prod"
```

To reuse an **existing** Service Bus namespace:

```bash
az deployment group create \
  --resource-group rg-adom8-dynatrace \
  --template-file bicep/main.bicep \
  --parameters \
      existingServiceBusNamespace="my-existing-ns" \
      adom8IngestionUrl="https://<your-adom8-core-host>" \
      environment="prod"
```

The deployment outputs the `dynatraceSendConnectionStringSecretUri` — copy this value,
you will need it when configuring the Dynatrace integration below.

### 2. Publish the Function App

```bash
dotnet publish src/ADOm8.Dynatrace/ADOm8.Dynatrace.csproj -c Release -o ./publish

func azure functionapp publish adom8-dynatrace-prod-func --dotnet-isolated
```

### 3. Required Application Settings

All secrets are injected via Key Vault references by the Bicep template. The table below
documents every setting the Function App reads:

| Setting | Source | Description |
|---|---|---|
| `ServiceBusConnection` | Key Vault ref → `ServiceBus--ADOm8ListenConnectionString` | Connection string for the `adom8-listen` SAP |
| `ADOM8_INGESTION_URL` | Key Vault ref → `ADOm8--IngestionUrl` | Base URL of the ADOm8 core ingestion API |
| `FUNCTIONS_WORKER_RUNTIME` | Bicep hardcoded | Must be `dotnet-isolated` |
| `FUNCTIONS_EXTENSION_VERSION` | Bicep hardcoded | Must be `~4` |

For local development, copy `src/ADOm8.Dynatrace/local.settings.json.example` to
`local.settings.json` and fill in the values.  `local.settings.json` is `.gitignore`d.

### 4. Azure DevOps Pipeline Variables (optional CI/CD)

If you deploy via an ADO pipeline, add these as secret pipeline variables or link them
from an Azure Key Vault variable group:

```yaml
variables:
  - group: adom8-dynatrace-secrets  # links KV secrets via variable group
```

---

## Dynatrace Setup

### 1. Configure an Alerting Profile

Alerting Profiles let you control **which** Davis problems are forwarded to ADOm8. Sending
every problem (including infrastructure noise) will create unnecessary work items.

1. In Dynatrace, navigate to **Settings → Alerting → Alerting profiles**.
2. Create a new profile named `ADOm8 Ingestion`.
3. Under **Problem filters**, configure:
   - **Severity rules**: enable `Availability`, `Error`, `Performance`, `Resource contention`.
   - **Impact**: recommend enabling `Application` and `Service`; optionally include `Infrastructure`.
   - **Tag filters**: add a tag filter such as `monitored-by:adom8` if you want to restrict
     forwarding to tagged services only. This is the recommended approach for initial rollout.
4. Save the profile.

**Tuning recommendations to avoid noise:**
- Start with `Availability` + `Application` only. Expand to other severity/impact combinations
  once you have validated end-to-end flow and confirmed the Coding Agent is resolving problems.
- Use tag filters to restrict to production environments (`environment:prod`).
- Set a minimum **problem duration** of 3–5 minutes to avoid spurious alerts from transient spikes.

### 2. Configure the Azure Service Bus Integration

Dynatrace publishes problem events to Service Bus via its **Azure Service Bus integration**
(Cloud Automation → Workflows, or the classic Notifications integration):

#### Classic Notifications (simpler)

1. Navigate to **Settings → Integrations → Problem notifications**.
2. Click **Add notification → Custom integration**.
3. Set the notification URL to the Service Bus REST endpoint:
   ```
   https://<namespace>.servicebus.windows.net/adom8-incidents/messages
   ```
4. Add the HTTP header:
   ```
   Authorization: SharedAccessSignature sr=...&sig=...&se=...&skn=dynatrace-send
   ```
   Generate the SAS token from the `dynatrace-send` connection string output by the
   Bicep deployment (use `az servicebus topic authorization-rule keys list` or the
   Azure Portal).
5. Set **Content type** to `application/json`.
6. Use the **Custom payload** below.
7. Assign the `ADOm8 Ingestion` alerting profile.

#### Workflows (recommended for Dynatrace SaaS)

1. Navigate to **Automation → Workflows → + Workflow**.
2. Trigger: **Davis problem** → attach the `ADOm8 Ingestion` alerting profile.
3. Action: **Send Azure Service Bus message**.
   - Namespace: `<namespace>.servicebus.windows.net`
   - Topic: `adom8-incidents`
   - Connection string: paste the `dynatrace-send` connection string (store it as a
     Credential Vault secret first, then reference it).
4. Message body: use the payload template below.

### 3. Expected Message Format

The Service Bus message body must be a JSON object matching `DynatraceProblemPayload`.
Use the following notification payload template in Dynatrace (placeholders in `{}`):

```json
{
  "problemId": "{ProblemID}",
  "title": "{ProblemTitle}",
  "status": "{State}",
  "severity": "{SeverityLevel}",
  "impactLevel": "{ImpactedEntity}",
  "affectedEntities": {ImpactedEntities},
  "rootCauseEntity": "{RootCauseEntity}",
  "tags": {Tags},
  "startTime": {StartTime},
  "problemUrl": "{ProblemURL}"
}
```

> **Note:** `{ImpactedEntities}` and `{Tags}` expand to JSON arrays in Dynatrace
> problem notification templates. Verify the exact placeholder syntax against your
> Dynatrace version in **Settings → Integrations → Problem notifications → Custom payload**.

### 4. Verify End-to-End

1. Trigger a test problem in Dynatrace (or use the **Send test notification** button).
2. Confirm the message appears in the `adom8-incidents` topic → `adom8` subscription
   in the Azure Portal (Service Bus Explorer).
3. Check Function App logs (Application Insights or Log Stream) for a successful
   `Successfully forwarded Davis problem to ADOm8` log line.
4. Confirm a work item appears in Azure DevOps via ADOm8 core.

---

## Local Development

```bash
# Install dependencies
dotnet restore

# Run the function host locally (requires Azurite for storage emulation)
cd src/ADOm8.Dynatrace
cp local.settings.json.example local.settings.json
# Edit local.settings.json with your connection strings
func start

# Run tests
dotnet test tests/ADOm8.Dynatrace.Tests/
```

## Architecture Notes

- The function uses the **isolated worker model** (not in-process) for full .NET 8 support.
- Dead-lettering is enabled on the subscription; failed messages after 10 delivery attempts
  land in the dead-letter sub-queue for manual inspection.
- All secrets are referenced via Azure Key Vault references — no secrets are stored in
  application settings or committed to source control.
- The `ContextPayload` field carries the full serialized Davis payload through to the
  Coding Agent, which uses `.agent/skills/dynatrace-context.md` to interpret it.

using System.Net.Http.Json;
using System.Text.Json;
using ADOm8.Dynatrace.Models;
using Azure.Messaging.ServiceBus;
using Microsoft.Azure.Functions.Worker;

namespace ADOm8.Dynatrace;

/// <summary>
/// Azure Function that consumes Dynatrace Davis AI problem events from the
/// <c>adom8-incidents</c> Service Bus topic, normalizes them, and forwards
/// them to the ADOm8 core ingestion pipeline.
/// </summary>
public sealed class DynatraceIngestFunction
{
    private readonly HttpClient _httpClient;
    private readonly DynatraceNormalizer _normalizer;
    private readonly ILogger<DynatraceIngestFunction> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public DynatraceIngestFunction(
        HttpClient httpClient,
        DynatraceNormalizer normalizer,
        ILogger<DynatraceIngestFunction> logger)
    {
        _httpClient = httpClient;
        _normalizer = normalizer;
        _logger = logger;
    }

    [Function(nameof(DynatraceIngestFunction))]
    public async Task Run(
        [ServiceBusTrigger(
            topicName: "adom8-incidents",
            subscriptionName: "adom8",
            Connection = "ServiceBusConnection")]
        ServiceBusReceivedMessage message,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Received Dynatrace Davis message. MessageId={MessageId} EnqueuedAt={EnqueuedTime}",
            message.MessageId,
            message.EnqueuedTime);

        DynatraceProblemPayload payload;
        try
        {
            var body = message.Body.ToString();
            payload = JsonSerializer.Deserialize<DynatraceProblemPayload>(body, JsonOptions)
                ?? throw new InvalidOperationException("Deserialized payload was null.");
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex,
                "Failed to deserialize Dynatrace payload. MessageId={MessageId}",
                message.MessageId);
            // Re-throw so the Service Bus SDK can dead-letter the message after max delivery attempts.
            throw;
        }

        _logger.LogInformation(
            "Processing Davis problem. ProblemId={ProblemId} Severity={Severity} ImpactLevel={ImpactLevel} Status={Status}",
            payload.ProblemId,
            payload.Severity,
            payload.ImpactLevel,
            payload.Status);

        ADOm8WorkItemRequest workItemRequest;
        try
        {
            workItemRequest = _normalizer.Normalize(payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Failed to normalize Dynatrace payload. ProblemId={ProblemId}",
                payload.ProblemId);
            throw;
        }

        _logger.LogInformation(
            "Normalized work item. SourceId={SourceId} AutonomyLevel={AutonomyLevel} Priority={Priority} Title={Title}",
            workItemRequest.SourceId,
            workItemRequest.AutonomyLevel,
            workItemRequest.Priority,
            workItemRequest.Title);

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.PostAsJsonAsync(
                "/api/workitems",
                workItemRequest,
                JsonOptions,
                cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex,
                "HTTP request to ADOm8 ingestion endpoint failed. ProblemId={ProblemId}",
                payload.ProblemId);
            throw;
        }

        if (!response.IsSuccessStatusCode)
        {
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError(
                "ADOm8 ingestion endpoint returned non-success status. ProblemId={ProblemId} StatusCode={StatusCode} Body={ResponseBody}",
                payload.ProblemId,
                (int)response.StatusCode,
                responseBody);
            response.EnsureSuccessStatusCode(); // causes retry / dead-letter
        }

        _logger.LogInformation(
            "Successfully forwarded Davis problem to ADOm8. ProblemId={ProblemId} HttpStatus={StatusCode}",
            payload.ProblemId,
            (int)response.StatusCode);
    }
}

using System.Text.Json.Serialization;

namespace ADOm8.Dynatrace.Models;

/// <summary>
/// Represents a Davis AI problem event payload published to the Service Bus topic.
/// Schema mirrors the Dynatrace Problem Notification v2 webhook format.
/// </summary>
public sealed class DynatraceProblemPayload
{
    [JsonPropertyName("problemId")]
    public string ProblemId { get; init; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    [JsonPropertyName("severity")]
    public string Severity { get; init; } = string.Empty;

    [JsonPropertyName("impactLevel")]
    public string ImpactLevel { get; init; } = string.Empty;

    [JsonPropertyName("affectedEntities")]
    public List<AffectedEntity> AffectedEntities { get; init; } = [];

    [JsonPropertyName("rootCauseEntity")]
    public string RootCauseEntity { get; init; } = string.Empty;

    [JsonPropertyName("tags")]
    public List<ProblemTag> Tags { get; init; } = [];

    /// <summary>Unix epoch milliseconds.</summary>
    [JsonPropertyName("startTime")]
    public long StartTime { get; init; }

    [JsonPropertyName("problemUrl")]
    public string ProblemUrl { get; init; } = string.Empty;
}

public sealed class AffectedEntity
{
    [JsonPropertyName("entityId")]
    public string EntityId { get; init; } = string.Empty;

    [JsonPropertyName("entityName")]
    public string EntityName { get; init; } = string.Empty;
}

public sealed class ProblemTag
{
    [JsonPropertyName("key")]
    public string Key { get; init; } = string.Empty;

    [JsonPropertyName("value")]
    public string? Value { get; init; }
}

/// <summary>Dynatrace Davis severity levels.</summary>
public static class DynatraceSeverity
{
    public const string Availability = "AVAILABILITY";
    public const string Error = "ERROR";
    public const string Performance = "PERFORMANCE";
    public const string ResourceContention = "RESOURCE_CONTENTION";
}

/// <summary>Dynatrace Davis impact levels.</summary>
public static class DynatraceImpactLevel
{
    public const string Application = "APPLICATION";
    public const string Service = "SERVICE";
    public const string Infrastructure = "INFRASTRUCTURE";
}

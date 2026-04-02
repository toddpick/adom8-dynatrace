using System.Text.Json.Serialization;

namespace ADOm8.Dynatrace.Models;

/// <summary>
/// Normalized work item request forwarded to the ADOm8 core ingestion pipeline.
/// </summary>
public sealed class ADOm8WorkItemRequest
{
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; init; } = string.Empty;

    [JsonPropertyName("acceptanceCriteria")]
    public string AcceptanceCriteria { get; init; } = string.Empty;

    /// <summary>
    /// ADOm8 autonomy level 1–5.
    /// Higher values grant the Coding Agent more latitude to make decisions autonomously.
    /// </summary>
    [JsonPropertyName("autonomyLevel")]
    public int AutonomyLevel { get; init; }

    /// <summary>Originating system identifier. Always "Dynatrace" for this pack.</summary>
    [JsonPropertyName("sourceSystem")]
    public string SourceSystem { get; init; } = "Dynatrace";

    /// <summary>Maps from <see cref="DynatraceProblemPayload.ProblemId"/>.</summary>
    [JsonPropertyName("sourceId")]
    public string SourceId { get; init; } = string.Empty;

    /// <summary>Work item priority (1 = highest).</summary>
    [JsonPropertyName("priority")]
    public int Priority { get; init; }

    /// <summary>
    /// Serialized original Davis payload. Passed through to the Coding Agent as
    /// contextual grounding material; see .agent/skills/dynatrace-context.md.
    /// </summary>
    [JsonPropertyName("contextPayload")]
    public string ContextPayload { get; init; } = string.Empty;
}

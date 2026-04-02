using System.Text;
using System.Text.Json;
using ADOm8.Dynatrace.Models;

namespace ADOm8.Dynatrace;

/// <summary>
/// Maps a <see cref="DynatraceProblemPayload"/> to an <see cref="ADOm8WorkItemRequest"/>
/// using Davis severity and impact level as the primary routing dimensions.
/// </summary>
public sealed class DynatraceNormalizer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public ADOm8WorkItemRequest Normalize(DynatraceProblemPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var (autonomyLevel, priority) = DetermineAutonomyAndPriority(payload.Severity, payload.ImpactLevel);

        return new ADOm8WorkItemRequest
        {
            Title = BuildTitle(payload),
            Description = BuildDescription(payload),
            AcceptanceCriteria = BuildAcceptanceCriteria(payload),
            AutonomyLevel = autonomyLevel,
            Priority = priority,
            SourceSystem = "Dynatrace",
            SourceId = payload.ProblemId,
            ContextPayload = JsonSerializer.Serialize(payload, JsonOptions)
        };
    }

    /// <summary>
    /// Mapping rules:
    /// AVAILABILITY + APPLICATION  → autonomy 4, priority 1 (critical outage, agent acts boldly)
    /// ERROR + SERVICE             → autonomy 3, priority 2 (exception spike, targeted fix)
    /// PERFORMANCE (any impact)    → autonomy 3, priority 2 (degradation, investigate query/cache)
    /// RESOURCE_CONTENTION         → autonomy 2, priority 3 (resource pressure, conservative change)
    /// Fallback                    → autonomy 2, priority 3
    /// </summary>
    internal static (int AutonomyLevel, int Priority) DetermineAutonomyAndPriority(string severity, string impactLevel)
    {
        return (severity, impactLevel) switch
        {
            (DynatraceSeverity.Availability, DynatraceImpactLevel.Application) => (4, 1),
            (DynatraceSeverity.Availability, _) => (3, 1),
            (DynatraceSeverity.Error, DynatraceImpactLevel.Service) => (3, 2),
            (DynatraceSeverity.Error, _) => (3, 2),
            (DynatraceSeverity.Performance, _) => (3, 2),
            (DynatraceSeverity.ResourceContention, _) => (2, 3),
            _ => (2, 3)
        };
    }

    private static string BuildTitle(DynatraceProblemPayload payload)
    {
        var rootCause = string.IsNullOrWhiteSpace(payload.RootCauseEntity)
            ? "unknown entity"
            : payload.RootCauseEntity;

        return $"Bug: {payload.Title} on {rootCause}";
    }

    private static string BuildDescription(DynatraceProblemPayload payload)
    {
        var startUtc = DateTimeOffset.FromUnixTimeMilliseconds(payload.StartTime).UtcDateTime;
        var sb = new StringBuilder();

        sb.AppendLine("## Dynatrace Davis AI Problem Report");
        sb.AppendLine();
        sb.AppendLine($"**Problem ID:** {payload.ProblemId}");
        sb.AppendLine($"**Status:** {payload.Status}");
        sb.AppendLine($"**Severity:** {payload.Severity}");
        sb.AppendLine($"**Impact Level:** {payload.ImpactLevel}");
        sb.AppendLine($"**Detected At (UTC):** {startUtc:yyyy-MM-dd HH:mm:ss} UTC");
        sb.AppendLine($"**Davis Analysis:** {payload.ProblemUrl}");
        sb.AppendLine();

        if (!string.IsNullOrWhiteSpace(payload.RootCauseEntity))
        {
            sb.AppendLine($"**Root Cause Entity:** {payload.RootCauseEntity}");
            sb.AppendLine();
        }

        if (payload.AffectedEntities.Count > 0)
        {
            sb.AppendLine("### Affected Entities");
            foreach (var entity in payload.AffectedEntities)
            {
                sb.AppendLine($"- **{entity.EntityName}** (`{entity.EntityId}`)");
            }
            sb.AppendLine();
        }

        if (payload.Tags.Count > 0)
        {
            sb.AppendLine("### Davis Tags");
            foreach (var tag in payload.Tags)
            {
                var tagLine = string.IsNullOrWhiteSpace(tag.Value)
                    ? $"- `{tag.Key}`"
                    : $"- `{tag.Key}`: {tag.Value}";
                sb.AppendLine(tagLine);
            }
            sb.AppendLine();
        }

        sb.AppendLine("---");
        sb.AppendLine("*This work item was automatically created by the ADOm8 Dynatrace Capability Pack.*");

        return sb.ToString().TrimEnd();
    }

    private static string BuildAcceptanceCriteria(DynatraceProblemPayload payload)
    {
        var rootCause = string.IsNullOrWhiteSpace(payload.RootCauseEntity)
            ? "affected service"
            : payload.RootCauseEntity;

        return $"The {rootCause} service returns to normal performance thresholds as detected by Dynatrace Davis. "
             + "PR includes a regression test.";
    }
}

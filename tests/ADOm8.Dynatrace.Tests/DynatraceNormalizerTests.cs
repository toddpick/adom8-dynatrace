using ADOm8.Dynatrace.Models;
using Xunit;

namespace ADOm8.Dynatrace.Tests;

public sealed class DynatraceNormalizerTests
{
    private readonly DynatraceNormalizer _normalizer = new();

    // ---------------------------------------------------------------------------
    // DetermineAutonomyAndPriority — all severity/impact combinations
    // ---------------------------------------------------------------------------

    [Fact]
    public void Availability_Application_Returns_Autonomy4_Priority1()
    {
        var (autonomy, priority) = DynatraceNormalizer.DetermineAutonomyAndPriority(
            DynatraceSeverity.Availability, DynatraceImpactLevel.Application);

        Assert.Equal(4, autonomy);
        Assert.Equal(1, priority);
    }

    [Theory]
    [InlineData(DynatraceImpactLevel.Service)]
    [InlineData(DynatraceImpactLevel.Infrastructure)]
    public void Availability_NonApplication_Returns_Autonomy3_Priority1(string impact)
    {
        var (autonomy, priority) = DynatraceNormalizer.DetermineAutonomyAndPriority(
            DynatraceSeverity.Availability, impact);

        Assert.Equal(3, autonomy);
        Assert.Equal(1, priority);
    }

    [Theory]
    [InlineData(DynatraceImpactLevel.Service)]
    [InlineData(DynatraceImpactLevel.Application)]
    [InlineData(DynatraceImpactLevel.Infrastructure)]
    public void Error_AnyImpact_Returns_Autonomy3_Priority2(string impact)
    {
        var (autonomy, priority) = DynatraceNormalizer.DetermineAutonomyAndPriority(
            DynatraceSeverity.Error, impact);

        Assert.Equal(3, autonomy);
        Assert.Equal(2, priority);
    }

    [Theory]
    [InlineData(DynatraceImpactLevel.Application)]
    [InlineData(DynatraceImpactLevel.Service)]
    [InlineData(DynatraceImpactLevel.Infrastructure)]
    public void Performance_AnyImpact_Returns_Autonomy3_Priority2(string impact)
    {
        var (autonomy, priority) = DynatraceNormalizer.DetermineAutonomyAndPriority(
            DynatraceSeverity.Performance, impact);

        Assert.Equal(3, autonomy);
        Assert.Equal(2, priority);
    }

    [Theory]
    [InlineData(DynatraceImpactLevel.Application)]
    [InlineData(DynatraceImpactLevel.Service)]
    [InlineData(DynatraceImpactLevel.Infrastructure)]
    public void ResourceContention_AnyImpact_Returns_Autonomy2_Priority3(string impact)
    {
        var (autonomy, priority) = DynatraceNormalizer.DetermineAutonomyAndPriority(
            DynatraceSeverity.ResourceContention, impact);

        Assert.Equal(2, autonomy);
        Assert.Equal(3, priority);
    }

    [Fact]
    public void UnknownSeverity_Returns_Autonomy2_Priority3()
    {
        var (autonomy, priority) = DynatraceNormalizer.DetermineAutonomyAndPriority(
            "UNKNOWN_SEVERITY", DynatraceImpactLevel.Application);

        Assert.Equal(2, autonomy);
        Assert.Equal(3, priority);
    }

    // ---------------------------------------------------------------------------
    // Normalize — field mapping
    // ---------------------------------------------------------------------------

    [Fact]
    public void Normalize_MapsSourceIdFromProblemId()
    {
        var payload = BuildPayload(problemId: "P-12345");

        var result = _normalizer.Normalize(payload);

        Assert.Equal("P-12345", result.SourceId);
    }

    [Fact]
    public void Normalize_SourceSystemIsAlwaysDynatrace()
    {
        var result = _normalizer.Normalize(BuildPayload());

        Assert.Equal("Dynatrace", result.SourceSystem);
    }

    [Fact]
    public void Normalize_TitleContainsDavisTitleAndRootCause()
    {
        var payload = BuildPayload(title: "Response time degraded", rootCause: "checkout-service");

        var result = _normalizer.Normalize(payload);

        Assert.Contains("Response time degraded", result.Title);
        Assert.Contains("checkout-service", result.Title);
    }

    [Fact]
    public void Normalize_TitleFallsBackWhenRootCauseEmpty()
    {
        var payload = BuildPayload(title: "Failure rate increased", rootCause: "");

        var result = _normalizer.Normalize(payload);

        Assert.Contains("Failure rate increased", result.Title);
        Assert.Contains("unknown entity", result.Title);
    }

    [Fact]
    public void Normalize_DescriptionContainsProblemUrl()
    {
        var payload = BuildPayload(problemUrl: "https://example.live.dynatrace.com/ui/problems/P-99");

        var result = _normalizer.Normalize(payload);

        Assert.Contains("https://example.live.dynatrace.com/ui/problems/P-99", result.Description);
    }

    [Fact]
    public void Normalize_DescriptionListsAffectedEntities()
    {
        var payload = BuildPayload() with
        {
            AffectedEntities =
            [
                new AffectedEntity { EntityId = "SERVICE-AAA", EntityName = "payment-service" },
                new AffectedEntity { EntityId = "SERVICE-BBB", EntityName = "inventory-service" }
            ]
        };

        var result = _normalizer.Normalize(payload);

        Assert.Contains("payment-service", result.Description);
        Assert.Contains("inventory-service", result.Description);
    }

    [Fact]
    public void Normalize_AcceptanceCriteriaContainsRootCause()
    {
        var payload = BuildPayload(rootCause: "auth-service");

        var result = _normalizer.Normalize(payload);

        Assert.Contains("auth-service", result.AcceptanceCriteria);
        Assert.Contains("regression test", result.AcceptanceCriteria);
    }

    [Fact]
    public void Normalize_ContextPayloadIsSerializedOriginalPayload()
    {
        var payload = BuildPayload(problemId: "P-42");

        var result = _normalizer.Normalize(payload);

        Assert.Contains("P-42", result.ContextPayload);
    }

    [Fact]
    public void Normalize_ThrowsOnNullPayload()
    {
        Assert.Throws<ArgumentNullException>(() => _normalizer.Normalize(null!));
    }

    // ---------------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------------

    private static DynatraceProblemPayload BuildPayload(
        string problemId = "P-001",
        string title = "High failure rate",
        string status = "OPEN",
        string severity = DynatraceSeverity.Error,
        string impactLevel = DynatraceImpactLevel.Service,
        string rootCause = "api-gateway",
        string problemUrl = "https://example.live.dynatrace.com/ui/problems/P-001")
    {
        return new DynatraceProblemPayload
        {
            ProblemId = problemId,
            Title = title,
            Status = status,
            Severity = severity,
            ImpactLevel = impactLevel,
            RootCauseEntity = rootCause,
            ProblemUrl = problemUrl,
            StartTime = 1700000000000L,
            AffectedEntities = [],
            Tags = []
        };
    }
}

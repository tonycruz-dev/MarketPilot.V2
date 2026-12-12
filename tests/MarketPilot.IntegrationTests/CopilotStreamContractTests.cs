using System.Text.Json;
using MarketPilot.Api.AI;

namespace MarketPilot.IntegrationTests;

public sealed class CopilotStreamContractTests
{
    [Fact]
    public void Stream_events_use_web_casing_expected_by_react()
    {
        var json = new CopilotStreamEvent("delta", Content: "A streamed answer", ConversationId: "conversation-1").ToJson();
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal("delta", root.GetProperty("type").GetString());
        Assert.Equal("A streamed answer", root.GetProperty("content").GetString());
        Assert.Equal("conversation-1", root.GetProperty("conversationId").GetString());
        Assert.False(root.TryGetProperty("Type", out _));
    }

    [Fact]
    public void Calendar_answer_suppresses_times_not_returned_by_date_only_sources()
    {
        var citation = new MarketPilot.Api.Research.ResearchCitation(
            "Office for National Statistics", "UK release", "https://www.ons.gov.uk/releasecalendar", null,
            new DateOnly(2026, 12, 15), "Europe/London");

        var answer = FinancialResearchAnswerSanitizer.Sanitize(
            "ONS calendar date: 07:00 Europe/London; a second release is at 09:30. [ONS calendar](https://example.invalid/fake)", [citation]);

        Assert.DoesNotContain("07:00", answer);
        Assert.DoesNotContain("09:30", answer);
        Assert.Contains("time not provided by the cited calendar", answer);
        Assert.DoesNotContain("https://", answer);
        Assert.Contains("ONS calendar", answer);
    }
}

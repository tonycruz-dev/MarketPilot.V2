using System.Text.RegularExpressions;
using MarketPilot.Api.Research;

namespace MarketPilot.Api.AI;

public static partial class FinancialResearchAnswerSanitizer
{
    [GeneratedRegex(@"(?<!\d)(?:[01]?\d|2[0-3]):[0-5]\d(?::[0-5]\d)?(?:\s*(?:UTC|GMT|Europe/[A-Za-z_]+))?(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnverifiedTimePattern();

    [GeneratedRegex(@"\[([^\]]+)\]\(https?://[^)]+\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ModelLinkPattern();

    public static string Sanitize(string answer, IEnumerable<ResearchCitation> citations)
    {
        var trustedCitations = citations.ToArray();
        answer = ModelLinkPattern().Replace(answer, "$1");
        if (!trustedCitations.Any(citation => citation.EventDate.HasValue)) return answer;
        return UnverifiedTimePattern().Replace(answer, "time not provided by the cited calendar");
    }
}

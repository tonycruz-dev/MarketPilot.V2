using System.Collections.Concurrent;

namespace MarketPilot.Api.Security;

public sealed record MarketPilotEmail(string Recipient, string Purpose, string ActionToken, DateTimeOffset CreatedAtUtc);

public interface IMarketPilotEmailSender
{
    ValueTask<bool> SendAsync(MarketPilotEmail email, CancellationToken cancellationToken = default);
}

public sealed class DevelopmentEmailOutbox : IMarketPilotEmailSender
{
    private readonly ConcurrentQueue<MarketPilotEmail> messages = new();
    public ValueTask<bool> SendAsync(MarketPilotEmail email, CancellationToken cancellationToken = default)
    {
        messages.Enqueue(email);
        while (messages.Count > 20) messages.TryDequeue(out _);
        return ValueTask.FromResult(true);
    }
    public IReadOnlyList<MarketPilotEmail> Recent() => messages.Reverse().ToArray();
}

public sealed class UnconfiguredEmailSender : IMarketPilotEmailSender
{
    public ValueTask<bool> SendAsync(MarketPilotEmail email, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);
}

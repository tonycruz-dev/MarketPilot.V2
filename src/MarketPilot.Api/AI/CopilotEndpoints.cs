using System.Security.Claims;
using System.Diagnostics;
using Microsoft.Extensions.Options;

namespace MarketPilot.Api.AI;

public static class CopilotEndpoints
{
    public static IEndpointRouteBuilder MapCopilotEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v2/ai").RequireAuthorization("Copilot").RequireRateLimiting("ai-per-user").WithTags("MarketPilot AI");
        group.MapGet("/status", async (HttpContext context, CopilotMarketService service, CancellationToken ct) => Results.Ok(await service.GetStatusAsync(ct, IsPortfolioOwner(context.User))))
            .WithName("GetMarketPilotAiStatus").WithSummary("Checks server-side Copilot configuration and discovers available models without an inference request.");
        group.MapGet("/models", async (HttpContext context, CopilotMarketService service, CancellationToken ct) =>
        {
            var status = await service.GetStatusAsync(ct, IsPortfolioOwner(context.User));
            return Results.Ok(new { status.Status, status.PreferredModel, status.PreferredModelAvailable, status.Models });
        }).WithName("GetMarketPilotAiModels");
        group.MapPost("/chat", async (HttpContext context, CopilotChatRequest request, CopilotMarketService service, CopilotUsageLedger usage, IOptionsMonitor<CopilotOptions> settings, ILogger<Program> logger, CancellationToken ct) =>
        {
            var startedAt = DateTimeOffset.UtcNow; var timer = Stopwatch.StartNew(); var inputTokens = (long?)null; var outputTokens = (long?)null; var toolCalls = 0; var outcome = "Failure"; var modelId = request.ModelId ?? settings.CurrentValue.PreferredModel;
            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = "text/event-stream; charset=utf-8";
            context.Response.Headers.CacheControl = "no-cache, no-transform";
            context.Response.Headers.Append("X-Accel-Buffering", "no");
            var userKey = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Authenticated user identity is missing.");
            if (!usage.TryAcquire(userKey, startedAt, settings.CurrentValue.MaxRequestsPerMinute)) { outcome = "UsageLimit"; await context.Response.WriteAsync($"data: {new CopilotStreamEvent("error", Message: "MarketPilot AI request limit reached. Try again later.").ToJson()}\n\n", CancellationToken.None); timer.Stop(); usage.Record(new CopilotUsageRecord(startedAt, modelId, timer.ElapsedMilliseconds, null, null, 0, outcome)); return; }
            try
            {
                await service.RunChatAsync(userKey, IsPortfolioOwner(context.User), request, async item =>
                {
                    if (item.ModelId is not null) modelId = item.ModelId;
                    if (item.Type == "usage") { inputTokens = item.InputTokens; outputTokens = item.OutputTokens; }
                    if (item.Type == "tool") Interlocked.Increment(ref toolCalls);
                    if (item.Type == "complete") outcome = "Success";
                    var json = item.ToJson();
                    await context.Response.WriteAsync($"data: {json}\n\n", ct);
                    await context.Response.Body.FlushAsync(ct);
                }, ct);
            }
            catch (OperationCanceledException) { outcome = ct.IsCancellationRequested ? "Cancelled" : "Timeout"; if (!ct.IsCancellationRequested) await context.Response.WriteAsync($"data: {new CopilotStreamEvent("error", Message: "The Copilot request timed out.").ToJson()}\n\n", CancellationToken.None); }
            catch (Exception ex)
            {
                outcome = "Failure";
                logger.LogWarning("Copilot chat failed ({ExceptionType}).", ex.GetType().Name);
                var message = SafeErrorMessage(ex);
                var json = new CopilotStreamEvent("error", Message: message).ToJson();
                await context.Response.WriteAsync($"data: {json}\n\n", CancellationToken.None);
                await context.Response.Body.FlushAsync(CancellationToken.None);
            }
            finally { timer.Stop(); usage.Record(new CopilotUsageRecord(startedAt, modelId, timer.ElapsedMilliseconds, inputTokens, outputTokens, toolCalls, outcome)); }
        }).WithName("StreamMarketPilotAiChat").WithSummary("Streams an AI response using only server-allowlisted tools permitted by the active disclosure policy; dashboard values are never attached automatically.");
        group.MapDelete("/conversations/{conversationId}", async (HttpContext context, string conversationId, CopilotMarketService service) =>
        {
            var userKey = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Authenticated user identity is missing.");
            await service.DeleteConversationAsync(userKey, conversationId);
            return Results.NoContent();
        }).WithName("DeleteMarketPilotAiConversation");
        return endpoints;
    }

    private static bool IsPortfolioOwner(ClaimsPrincipal user) =>
        user.IsInRole("Administrator") && !string.IsNullOrWhiteSpace(user.FindFirstValue(ClaimTypes.NameIdentifier));

    private static string SafeErrorMessage(Exception exception) => exception switch
    {
        ArgumentException => "The question or request options are invalid. Check them and try again.",
        InvalidOperationException when exception.Message == "MarketPilot AI is disabled." => exception.Message,
        InvalidOperationException when exception.Message == "MarketPilot Copilot authentication is not configured." => exception.Message,
        InvalidOperationException when exception.Message == "The requested Copilot model is unavailable. No fallback model was selected." => exception.Message,
        InvalidOperationException when exception.Message == "The preferred GPT-6 Luna model is unavailable. Choose another model explicitly; no fallback model was selected." => exception.Message,
        InvalidOperationException when exception.Message == "The active conversation limit has been reached. Close an older conversation first." => "Your active AI conversation limit has been reached. Start a new conversation.",
        _ => "MarketPilot AI could not complete the request. Check AI status and try again."
    };
}

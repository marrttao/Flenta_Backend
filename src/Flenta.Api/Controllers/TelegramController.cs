using Flenta.Api.Configuration;
using Flenta.Application.Abstractions.Telegram;
using Flenta.Application.Features.Telegram;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Flenta.Api.Controllers;

[ApiController]
[Authorize(Policy = KycPolicies.Onboarding)]
[Route("api/telegram")]
public sealed class TelegramController(
    TelegramLinkService telegram,
    TelegramUpdateHandler updateHandler,
    ITelegramWebhookAuthenticator webhookAuthenticator) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("status")]
    public async Task<TelegramLinkStatusResponse> GetStatus(CancellationToken ct)
    {
        if (User.Identity is not { IsAuthenticated: true })
            return new TelegramLinkStatusResponse(false, null, null);

        return await telegram.GetStatusAsync(ct);
    }

    [HttpPost("link")]
    public Task<TelegramLinkResponse> CreateLink(CancellationToken ct) =>
        telegram.CreateLinkAsync(ct);

    [HttpDelete("unlink")]
    public async Task<IActionResult> Unlink(CancellationToken ct)
    {
        await telegram.UnlinkAsync(ct);
        return NoContent();
    }

    [AllowAnonymous]
    [HttpPost("webhook")]
    public async Task<IActionResult> Webhook(
        [FromBody] TelegramUpdate update,
        CancellationToken ct)
    {
        var secret = Request.Headers[
            "X-Telegram-Bot-Api-Secret-Token"].ToString();

        if (!webhookAuthenticator.Verify(secret))
            return Unauthorized();

        await updateHandler.HandleAsync(update, ct);
        return Ok();
    }
}
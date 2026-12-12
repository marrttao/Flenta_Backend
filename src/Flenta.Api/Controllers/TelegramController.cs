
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
    [HttpPost("link")]
    public Task<TelegramLinkResponse> CreateLink(CancellationToken ct) =>
        telegram.CreateLinkAsync(ct);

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

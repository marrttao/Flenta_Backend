using Flenta.Application.Abstractions;
using Flenta.Application.Features.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Flenta.Api.Configuration;

internal sealed class SessionFilter(ISessionRegistry sessions) : IAsyncResultFilter
{
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        var session = (context.Result as ObjectResult)?.Value switch
        {
            AuthSession login => login,
            RegistrationResult registration => registration.Session,
            _ => null
        };
        var http = context.HttpContext;
        if (session != null)
            await sessions.TrackAsync(session.User.Id, session.AccessToken, Device(http.Request), http.RequestAborted);
        await next();
    }

    internal static string Device(HttpRequest request)
    {
        var agent = request.Headers.UserAgent.ToString();
        var client = agent.Contains("Electron/") ? "Flenta Desktop" : agent.Contains("Edg/") ? "Edge"
            : agent.Contains("Firefox/") ? "Firefox" : agent.Contains("Chrome/") ? "Chrome"
            : agent.Contains("Safari/") ? "Safari" : "Flenta";
        var platform = agent.Contains("Windows") ? "Windows" : agent.Contains("Android") ? "Android"
            : agent.Contains("iPhone") || agent.Contains("iPad") ? "iOS" : agent.Contains("Mac OS") ? "macOS"
            : agent.Contains("Linux") ? "Linux" : null;
        return platform == null ? client : $"{client} · {platform}";
    }
}

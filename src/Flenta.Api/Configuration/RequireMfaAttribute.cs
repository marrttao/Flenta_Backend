using Flenta.Application.Features.Auth;
using Flenta.Domain.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Flenta.Api.Configuration;

public sealed class RequireMfaAttribute : TypeFilterAttribute
{
    public RequireMfaAttribute() : base(typeof(RequireMfaFilterImpl)) { }
}

internal sealed class RequireMfaFilterImpl : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var profile = context.HttpContext.Items[typeof(UserProfile)] as UserProfile;
        if (profile is { MfaEnabled: true, MfaVerified: false })
        {
            throw new ApplicationFailureException(
                FailureKind.Forbidden,
                "auth.mfa_required",
                "MFA verification required. Verify your second factor to continue.");
        }
        await next();
    }
}
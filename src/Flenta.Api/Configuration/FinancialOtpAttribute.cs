using System.Security.Cryptography;
using System.Text.Json;
using Flenta.Api.Controllers;
using Flenta.Application.Abstractions;
using Flenta.Application.Features.Auth;
using Flenta.Domain.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Flenta.Api.Configuration;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class FinancialOtpAttribute() : TypeFilterAttribute(typeof(FinancialOtpFilter));

internal sealed class FinancialOtpFilter(OperationCodes codes, ICurrentUser user) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.ActionArguments.Values.Any(value => value is AdminTransactionActionRequest { Compensate: false }))
        {
            await next();
            return;
        }

        var headers = context.HttpContext.Request.Headers;
        if (!Guid.TryParse(headers["Idempotency-Key"], out var key) || key == Guid.Empty)
            throw new DomainValidationException("transaction.idempotency_key_required", "A non-empty Idempotency-Key UUID header is required.");

        // Bind to the actual model consumed by MVC, including route ids and the operation key.
        var arguments = context.ActionArguments.Where(a => a.Value is not CancellationToken).OrderBy(a => a.Key);
        var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            context.ActionDescriptor.DisplayName, key, arguments
        })));
        var owner = user.Profile.Id;
        if (!headers.ContainsKey("X-Otp-Id") && !headers.ContainsKey("X-Otp-Code"))
        {
            var challenge = codes.Issue(owner, binding);
            context.Result = new ObjectResult(new { code = "otp.required", title = "Confirm this sandbox operation.", challenge })
                { StatusCode = StatusCodes.Status428PreconditionRequired };
            return;
        }
        Guid.TryParse(headers["X-Otp-Id"], out var id);
        var result = codes.Consume(owner, binding, id, headers["X-Otp-Code"].ToString(), out var remaining);
        if (result != CodeResult.Accepted)
        {
            var code = result switch { CodeResult.Invalid => "otp.invalid", CodeResult.Locked => "otp.locked", _ => "otp.expired" };
            context.Result = new ObjectResult(new { code, title = "Operation confirmation failed.", remaining })
                { StatusCode = StatusCodes.Status403Forbidden };
            return;
        }
        await next();
    }
}

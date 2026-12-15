using System.ComponentModel.DataAnnotations;
using Flenta.Api.Configuration;
using Flenta.Application.Features.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Flenta.Api.Controllers;

[ApiController, Route("api/auth/phone"), EnableRateLimiting("auth"), RequestSizeLimit(4096)]
public sealed class PhoneController(PhoneAuthentication auth) : ControllerBase
{
    [AllowAnonymous, HttpPost("register")]
    public async Task<IActionResult> Register(PhoneRegistration request, CancellationToken ct)
    {
        await auth.RegisterAsync(request.Phone, request.Password, request.DisplayName, ct);
        return Accepted();
    }

    [AllowAnonymous, HttpPost("login")]
    public Task<AuthSession> Login(PhoneLogin request, CancellationToken ct) =>
        auth.AuthenticateAsync(request.Phone, request.Password, null, ct);

    [AllowAnonymous, HttpPost("recover")]
    public async Task<IActionResult> Recover(PhoneRequest request, CancellationToken ct)
    {
        await auth.RecoverAsync(request.Phone, ct);
        return Accepted();
    }

    [AllowAnonymous, HttpPost("verify")]
    public Task<AuthSession> Verify(PhoneCode request, CancellationToken ct) =>
        auth.AuthenticateAsync(request.Phone, null, request.Code, ct);

    [Authorize(Policy = KycPolicies.Onboarding), HttpPost("change")]
    public async Task<IActionResult> Change(PhoneRequest request, CancellationToken ct)
    {
        await auth.ChangeAsync(request.Phone, ct);
        return Accepted();
    }

    [Authorize(Policy = KycPolicies.Onboarding), HttpPost("change/verify")]
    public Task<ProfileResponse> ConfirmChange(PhoneCode request, CancellationToken ct) =>
        auth.ConfirmChangeAsync(request.Phone, request.Code, ct);
}

public sealed record PhoneRegistration([Required] string Phone, [Required] string Password, [Required] string DisplayName);
public sealed record PhoneLogin([Required] string Phone, [Required, StringLength(128)] string Password);
public sealed record PhoneRequest([Required] string Phone);
public sealed record PhoneCode([Required] string Phone, [Required, RegularExpression("^[0-9]{6,10}$")] string Code);

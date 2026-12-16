
using System.ComponentModel.DataAnnotations;
using Flenta.Application.Abstractions;
using Flenta.Application.Features.Auth;
using Flenta.Application.Features.Telegram;
using Flenta.Api.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Flenta.Api.Controllers;

[ApiController]
[Route("api/auth")]
[EnableRateLimiting("auth")]
[RequestSizeLimit(16 * 1024)]
public sealed class AuthController(
    AuthenticationService authentication,
    TelegramPasswordRecoveryService telegramRecovery,
    ICurrentUser currentUser,
    ISessionRegistry sessions) : ControllerBase
{
    [AllowAnonymous, HttpPost("register")]
    public Task<RegistrationResult> Register(
        RegisterRequest request,
        CancellationToken cancellationToken) =>
        authentication.RegisterAsync(
            request.Email,
            request.Password,
            request.DisplayName,
            request.CodeChallenge,
            cancellationToken,
            request.ContactPhone);

    [AllowAnonymous, HttpPost("login")]
    public Task<AuthSession> Login(
        LoginRequest request,
        CancellationToken cancellationToken) =>
        authentication.LoginAsync(
            request.Email,
            request.Password,
            cancellationToken);

    [AllowAnonymous, HttpPost("refresh")]
    public Task<AuthSession> Refresh(
        RefreshRequest request,
        CancellationToken cancellationToken) =>
        authentication.RefreshAsync(
            request.RefreshToken,
            cancellationToken);

    [AllowAnonymous, HttpPost("exchange")]
    public Task<AuthSession> Exchange(
        ExchangeRequest request,
        CancellationToken cancellationToken) =>
        authentication.ExchangeCodeAsync(
            request.Code,
            request.CodeVerifier,
            cancellationToken);

    [AllowAnonymous, HttpPost("recover")]
    public async Task<IActionResult> Recover(
        RecoveryRequest request,
        CancellationToken cancellationToken)
    {
        await authentication.RecoverAsync(
            request.Email,
            cancellationToken);

        return Accepted(new
        {
            message = "If the address is registered, a recovery email will be sent."
        });
    }

    [AllowAnonymous, HttpPost("verify-recovery")]
    public Task<AuthSession> VerifyRecovery(
        VerifyRecoveryRequest request,
        CancellationToken cancellationToken) =>
        authentication.VerifyRecoveryCodeAsync(
            request.Email,
            request.Code,
            cancellationToken);

    [AllowAnonymous, HttpPost("telegram-recovery/request")]
    public async Task<IActionResult> RequestTelegramRecovery(
        TelegramRecoveryRequest request,
        CancellationToken cancellationToken)
    {
        await telegramRecovery.RequestCodeAsync(
            request.PhoneNumber,
            cancellationToken);

        return Accepted(new
        {
            message = "If the phone number is linked, a recovery code will be sent."
        });
    }

    [AllowAnonymous, HttpPost("telegram-recovery/reset")]
    public async Task<IActionResult> ResetTelegramPassword(
        TelegramPasswordResetRequest request,
        CancellationToken cancellationToken)
    {
        var success = await telegramRecovery.ResetPasswordAsync(
            request.PhoneNumber,
            request.Code,
            request.NewPassword,
            cancellationToken);

        if (!success)
        {
            return BadRequest(new
            {
                message = "The recovery code is invalid or expired."
            });
        }

        return NoContent();
    }

    [Authorize(Policy = KycPolicies.Onboarding)]
    [HttpPut("password")]
    public async Task<IActionResult> ChangePassword(
        PasswordRequest request,
        CancellationToken cancellationToken)
    {
        await authentication.ChangePasswordAsync(
            currentUser.AccessToken,
            request.NewPassword,
            cancellationToken);

        return NoContent();
    }

    [Authorize(Policy = KycPolicies.Onboarding)]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(
        CancellationToken cancellationToken)
    {
        await sessions.SignOutAsync(
            currentUser.Profile.Id,
            currentUser.AccessToken,
            false,
            cancellationToken);

        await authentication.LogoutAsync(
            currentUser.AccessToken,
            cancellationToken);

        return NoContent();
    }
}

public sealed record RegisterRequest(
    [Required, StringLength(254)] string Email,
    [Required, StringLength(128, MinimumLength = 12)] string Password,
    [Required, StringLength(100)] string DisplayName,
    [Required, StringLength(43, MinimumLength = 43)] string CodeChallenge,
    [StringLength(32)] string? ContactPhone = null);

public sealed record LoginRequest(
    [Required, StringLength(254)] string Email,
    [Required, StringLength(128)] string Password);

public sealed record RefreshRequest(
    [Required, StringLength(4096)] string RefreshToken);

public sealed record ExchangeRequest(
    [Required, StringLength(4096)] string Code,
    [Required, StringLength(128, MinimumLength = 43)] string CodeVerifier);

public sealed record RecoveryRequest(
    [Required, StringLength(254)] string Email);

public sealed record VerifyRecoveryRequest(
    [Required, StringLength(254)] string Email,
    [Required, StringLength(6, MinimumLength = 6)] string Code);

public sealed record PasswordRequest(
    [Required, StringLength(128, MinimumLength = 12)] string NewPassword);

public sealed record TelegramRecoveryRequest(
    [Required, StringLength(32, MinimumLength = 8)] string PhoneNumber);

public sealed record TelegramPasswordResetRequest(
    [Required, StringLength(32, MinimumLength = 8)] string PhoneNumber,
    [Required, StringLength(6, MinimumLength = 6)] string Code,
    [Required, StringLength(128, MinimumLength = 12)] string NewPassword);

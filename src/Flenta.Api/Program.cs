using Flenta.Api.Configuration;
using Flenta.Application;
using Flenta.Domain.Entities;
using Flenta.Infrastructure;
using Flenta.Infrastructure.Configuration;
using Flenta.Infrastructure.Kyc;
using Microsoft.AspNetCore.Cors.Infrastructure;

// Local files never override variables that the process already has.
LocalEnvironment.Load(Directory.GetCurrentDirectory());

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplication()
    .AddInfrastructure()
    .AddApi(builder.Configuration);

var allowAnyDevelopmentOrigin = builder.Environment.IsDevelopment()
    && builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() is not { Length: > 0 };
if (allowAnyDevelopmentOrigin)
{
    builder.Services.PostConfigure<CorsOptions>(options => options.AddDefaultPolicy(policy =>
        policy.SetIsOriginAllowed(_ => true).AllowAnyHeader().AllowAnyMethod()));
}

builder.Services.AddOptions<DiditOptions>()
    .Validate(options => !options.Enabled || !options.Sandbox || !builder.Environment.IsProduction(),
        "Didit sandbox cannot be enabled in Production.");

var app = builder.Build();
if (allowAnyDevelopmentOrigin) app.Logger.LogWarning("No CORS origins configured. Development mode allows all origins.");

app.UseExceptionHandler();
app.UseStatusCodePages();
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled"))
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Flenta API"));
// Routing starts after the documentation page so the API fallback does not claim its files.
app.UseRouting();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api")) context.Response.Headers.CacheControl = "no-store";
    await next(context);
});
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
// One gate for every route: an enrolled second factor must be verified before anything but finishing it or leaving.
app.Use(async (context, next) =>
{
    if (context.Items[typeof(UserProfile)] is UserProfile { MfaEnabled: true, MfaVerified: false }
        && !context.Request.Path.StartsWithSegments("/api/auth/mfa") && !context.Request.Path.StartsWithSegments("/api/auth/logout")
        && !(HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/api/profile"))
    {
        await Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Confirm your authenticator code to continue.",
            extensions: new Dictionary<string, object?> { ["code"] = "auth.mfa_required" }).ExecuteAsync(context);
        return;
    }
    await next(context);
});
app.UseAuthorization();

if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled"))
    app.MapOpenApi().AllowAnonymous();

app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapFallback("{**path}", () => Results.NotFound()).AllowAnonymous();

app.Run();

// Exposes the composition root to the integration-test host.
public partial class Program;

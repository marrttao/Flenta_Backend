using DotNetEnv;
using Flenta.Api.Configuration;
using Flenta.Application;
using Flenta.Infrastructure;
using Flenta.Infrastructure.Kyc;
using Microsoft.AspNetCore.Cors.Infrastructure;

// ── 1. Load .env.local BEFORE CreateBuilder ────────────────────────────────────
var envLocalPath = FindEnvLocalFile();
var envLocalLoaded = false;

if (envLocalPath is not null)
{
    Env.Load(envLocalPath);
    envLocalLoaded = true;
}
else if (Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Development")
{
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine("[WARN] .env.local not found in CWD, solution root, or BaseDirectory.");
    Console.WriteLine("[WARN] Falling back to environment variables / user-secrets.");
    Console.ResetColor();
}

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplication()
    .AddInfrastructure()
    .AddApi(builder.Configuration);

// ── 2. Development fallback if CORS origins are missing ────────────────────────
var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

if (corsOrigins.Length == 0 && builder.Environment.IsDevelopment())
{
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine("[WARN] No CORS origins configured. Development mode: allowing all origins.");
    Console.ResetColor();

    builder.Services.PostConfigure<CorsOptions>(options =>
    {
        options.AddPolicy("__DevPermissiveCors", policy =>
        {
            policy.SetIsOriginAllowed(_ => true)
                  .AllowAnyHeader()
                  .AllowAnyMethod();
        });
        options.DefaultPolicyName = "__DevPermissiveCors";
    });
}

builder.Services.AddOptions<DiditOptions>()
    .Validate(options => !options.Enabled || !options.Sandbox || !builder.Environment.IsProduction(),
        "Didit sandbox cannot be enabled in Production.");

LogConfigurationState(builder.Configuration, builder.Environment, envLocalPath ?? "(not found)", envLocalLoaded);

var app = builder.Build();

// ── 3. Pipeline ────────────────────────────────────────────────────────────────
app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/auth") || context.Request.Path.StartsWithSegments("/api/profile")
        || context.Request.Path.StartsWithSegments("/api/accounts") || context.Request.Path.StartsWithSegments("/api/cards")
        || context.Request.Path.StartsWithSegments("/api/transactions") || context.Request.Path.StartsWithSegments("/api/goals")
        || context.Request.Path.StartsWithSegments("/api/finance") || context.Request.Path.StartsWithSegments("/api/kyc")
        || context.Request.Path.StartsWithSegments("/api/admin") || context.Request.Path.StartsWithSegments("/api/settings"))
        context.Response.Headers.CacheControl = "no-store";
    await next(context);
});
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapFallback("{**path}", () => Results.NotFound()).AllowAnonymous();

app.Run();

// ── Helpers ────────────────────────────────────────────────────────────────────
static string? FindEnvLocalFile()
{
    var candidate = Path.Combine(Directory.GetCurrentDirectory(), ".env.local");
    if (File.Exists(candidate)) return candidate;

    var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (dir is not null)
    {
        candidate = Path.Combine(dir.FullName, ".env.local");
        if (File.Exists(candidate)) return candidate;
        if (dir.GetFiles("*.sln").Length > 0) break;
        dir = dir.Parent;
    }

    candidate = Path.Combine(AppContext.BaseDirectory, ".env.local");
    return File.Exists(candidate) ? candidate : null;
}

static void LogConfigurationState(IConfiguration config, IWebHostEnvironment env, string envPath, bool envLoaded)
{
    static string Mask(string? value) =>
        string.IsNullOrEmpty(value) ? "(empty)"
        : value.Length <= 8 ? "***"
        : value[..4] + "…" + value[^4..];

    var supabaseUrl = config["Supabase:Url"];
    var supabaseKey = config["Supabase:PublishableKey"];
    var supabaseEnabled = config["Supabase:Enabled"];
    var bankingConn = config["Banking:ConnectionString"];
    var diditWorkflow = config["Didit:WorkflowId"];
    var corsOrigins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine("─────────────────────────────────────────────────────");
    Console.WriteLine($"Environment      : {env.EnvironmentName}");
    Console.WriteLine($".env.local       : {(envLoaded ? envPath : "NOT loaded")}");
    Console.WriteLine($"Supabase:Enabled : {supabaseEnabled ?? "(not set)"}");
    Console.WriteLine($"Supabase:Url     : {supabaseUrl ?? "(not set)"}");
    Console.WriteLine($"Supabase:Key     : {Mask(supabaseKey)}");
    Console.WriteLine($"Didit:WorkflowId : {diditWorkflow ?? "(not set)"}");
    Console.WriteLine($"Banking:Conn     : {(string.IsNullOrEmpty(bankingConn) ? "(not set)" : "set")}");
    Console.WriteLine($"CORS origins     : {(corsOrigins.Length == 0 ? "(none)" : string.Join(", ", corsOrigins))}");
    Console.WriteLine("─────────────────────────────────────────────────────");
    Console.ResetColor();

    if (envLoaded && string.IsNullOrEmpty(supabaseUrl) && supabaseEnabled == "true")
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine("[ERROR] .env.local was loaded, but Supabase:Url is empty.");
        Console.WriteLine("[ERROR] Check that keys use '__' (double underscore):");
        Console.WriteLine("        Supabase__Url=https://xxx.supabase.co");
        Console.WriteLine("[ERROR] NOT 'Supabase:Url' — env vars don't support ':'.");
        Console.ResetColor();
    }

    if (envLoaded && corsOrigins.Length == 0)
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("[WARN] .env.local loaded, but no Cors__AllowedOrigins__N entries were found.");
        Console.WriteLine("[WARN] In Development the permissive fallback is applied; in Production all");
        Console.WriteLine("[WARN] cross-origin requests will be blocked by the browser.");
        Console.ResetColor();
    }
}

public partial class Program;
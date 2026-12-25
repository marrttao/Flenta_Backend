using Flenta.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Flenta.Infrastructure.Authentication;
using Flenta.Infrastructure.Configuration;
using Flenta.Infrastructure.Persistence;
using Flenta.Application.Abstractions.Banking;
using Flenta.Application.Features.Transactions;
using Flenta.Domain.ValueObjects;
using Flenta.Infrastructure.Persistence.Banking;
using Flenta.Infrastructure.Security;
using Flenta.Infrastructure.Exchange;
using Flenta.Infrastructure.Kyc;
using Flenta.Application.Abstractions.Kyc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Flenta.Infrastructure.Telegram;
using Flenta.Application.Abstractions.Telegram;

namespace Flenta.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.TryAddSingleton<IClock, SystemClock>();
        services.AddOptions<SupabaseOptions>()
            .BindConfiguration("Supabase")
            .Validate(options => !options.Enabled || SupabaseOptions.IsSafeUrl(options.Url)
                && SupabaseOptions.IsSafeUrl(options.FrontendUrl)
                && SupabaseOptions.IsPublicKey(options.PublishableKey),
                "Configure safe Supabase and frontend URLs and a public publishable/anon key.")
            .ValidateOnStart();
        services.AddHttpClient<SupabaseAuthClient>(client => { client.Timeout = TimeSpan.FromSeconds(15); client.MaxResponseContentBufferSize = 1024 * 1024; })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();
        services.AddScoped<ISessionRegistry, PostgresSessionRegistry>();
        services.AddScoped<IPhoneProvider, SupabasePhoneProvider>();
        services.AddScoped<IIdentityProvider, SupabaseIdentityProvider>();
        services.AddScoped<ISecondFactorProvider, SupabaseSecondFactorProvider>();
        services.AddScoped<IUserProfileRepository, SupabaseUserProfileRepository>();
        services.AddOptions<AdminOptions>().BindConfiguration("Admin")
            .Validate(options => string.IsNullOrEmpty(options.SupabaseSecretKey) || AdminOptions.IsServerKey(options.SupabaseSecretKey),
                "Admin requires a server-only Supabase secret/service_role key.").ValidateOnStart();
        services.AddHttpClient<SupabaseAdminDirectory>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
            client.MaxResponseContentBufferSize = 8 * 1024 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false }).RemoveAllLoggers();

        services.AddScoped<ISupabasePasswordReset>(
             provider => provider.GetRequiredService<SupabaseAdminDirectory>());
            
        services.AddScoped<Flenta.Application.Abstractions.Admin.IAdminRepository, PostgresAdminRepository>();
        services.AddOptions<DiditOptions>().BindConfiguration("Didit")
            .Validate(options => !options.Enabled || options.Configured, "Enabled Didit requires an API key, webhook secret and Workflow ID.")
            .ValidateOnStart();
        services.AddHttpClient<IKycProvider, DiditClient>(client => client.Timeout = TimeSpan.FromSeconds(15))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();
        services.AddSingleton<IKycWebhookAuthenticator, DiditWebhookAuthenticator>();
        services.AddScoped<PostgresKycRepository>();
        services.AddScoped<IKycRepository>(provider => provider.GetRequiredService<PostgresKycRepository>());
        services.AddScoped<IKycUnitOfWork>(provider => provider.GetRequiredService<PostgresKycRepository>());
        services.AddOptions<BankingOptions>().BindConfiguration("Banking")
            .Validate(options => options.IbanFeeRate is >= 0 and <= 1
                && options.MinimumIbanFeeMinorUnits is >= 0 and <= Money.MaximumMinorUnits,
                "Banking fee configuration is invalid.")
            .Validate(options => !options.Enabled || !string.IsNullOrWhiteSpace(options.ConnectionString)
                && BankingOptions.ValidKey(options.CardEncryptionKey),
            "Enabled banking requires a PostgreSQL connection and a base64-encoded 32-byte card encryption key.")
            .ValidateOnStart();

        services.AddDbContext<BankingDbContext>((provider, builder) =>
            {
             var connection = provider.GetRequiredService<IOptions<BankingOptions>>().Value.ConnectionString;
             builder.UseNpgsql(string.IsNullOrWhiteSpace(connection) ? null : connection);
            });

        services.AddScoped<PostgresTelegramLinkRepository>();

        services.AddScoped<ITelegramLinkRepository>(
             sp => sp.GetRequiredService<PostgresTelegramLinkRepository>());

            services.AddScoped<ITelegramPasswordRecoveryRepository>(
                sp => sp.GetRequiredService<PostgresTelegramLinkRepository>());

        services.AddOptions<Flenta.Application.Features.Telegram.TelegramPasswordRecoveryOptions>()
             .BindConfiguration("TelegramPasswordRecovery");

        services.AddOptions<TelegramOptions>()
            .BindConfiguration("Telegram")
            .Validate(options => !options.Enabled || options.Configured,
            "Enabled Telegram integration requires a valid bot token and webhook secret.")
            .ValidateOnStart();
        services.AddHttpClient<TelegramBotClient>(client =>
        {
            client.BaseAddress = new Uri("https://api.telegram.org/");
             client.Timeout = TimeSpan.FromSeconds(15);
            client.MaxResponseContentBufferSize = 1024 * 1024;
        })
        .ConfigurePrimaryHttpMessageHandler(() =>
            new HttpClientHandler { AllowAutoRedirect = false })
        .RemoveAllLoggers();

        services.AddScoped<ITelegramBotClient>(provider =>
            provider.GetRequiredService<TelegramBotClient>());

        services.AddSingleton<ITelegramWebhookAuthenticator, TelegramWebhookAuthenticator>();
        services.AddScoped<PostgresBankingStore>();
        services.AddScoped<PostgresDesktopRepository>();
        services.AddScoped<PostgresDesktopBankingRepository>();
        services.AddScoped<ICardRoutingRepository>(p => p.GetRequiredService<PostgresDesktopBankingRepository>());
        services.AddScoped<IStatementRepository>(p => p.GetRequiredService<PostgresDesktopBankingRepository>());
        services.AddScoped<Flenta.Application.Abstractions.Admin.IAdminWorkflowRepository, PostgresAdminWorkflowRepository>();
        services.AddScoped<Flenta.Application.Abstractions.Desktop.ISettingsRepository>(p => p.GetRequiredService<PostgresDesktopRepository>());
        services.AddScoped<Flenta.Application.Abstractions.Desktop.IRecipientRepository>(p => p.GetRequiredService<PostgresDesktopRepository>());
        services.AddScoped<Flenta.Application.Abstractions.Desktop.ISupportRepository>(p => p.GetRequiredService<PostgresDesktopRepository>());
        services.AddScoped<Flenta.Application.Abstractions.Desktop.INotificationRepository>(p => p.GetRequiredService<PostgresDesktopRepository>());
        services.AddScoped<Flenta.Application.Features.Analytics.AnalyticsService>();
        services.AddSingleton<IPinHasher, Pbkdf2PinHasher>();
        services.AddScoped<IFinanceRepository>(provider => provider.GetRequiredService<PostgresBankingStore>());
        services.AddHttpClient<IExchangeRateProvider, NbuExchangeRateProvider>(client => client.Timeout = TimeSpan.FromSeconds(10));
        services.AddScoped<IBankingRepository>(provider => provider.GetRequiredService<PostgresBankingStore>());
        services.AddScoped<IBankingUnitOfWork>(provider => provider.GetRequiredService<PostgresBankingStore>());
        services.AddSingleton<ICardVault, SandboxCardVault>();
        services.AddSingleton<IIdentityVault, IdentityVault>();
        services.AddSingleton<IFeePolicy>(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<BankingOptions>>().Value;
            return new SandboxFeePolicy(settings.IbanFeeRate, Money.FromMinorUnits(settings.MinimumIbanFeeMinorUnits));
        });
        services.AddHttpClient<SupabaseAdminDirectory>();        
        services.AddSingleton<ISupabasePasswordReset>(sp => sp.GetRequiredService<SupabaseAdminDirectory>());
        return services;
    }
}

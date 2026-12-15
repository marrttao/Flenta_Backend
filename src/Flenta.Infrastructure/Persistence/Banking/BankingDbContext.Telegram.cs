
using Microsoft.EntityFrameworkCore;

namespace Flenta.Infrastructure.Persistence.Banking;

public sealed partial class BankingDbContext
{
    private static void ConfigureTelegram(ModelBuilder model)
    {
        var link = model.Entity<TelegramLink>();

        link.ToTable("telegram_links", "banking");
        link.HasKey(x => x.UserId);

        link.Property(x => x.UserId)
            .ValueGeneratedNever();

        link.Property(x => x.TelegramUserId)
            .IsRequired();

        link.Property(x => x.ChatId)
            .IsRequired();

        link.Property(x => x.PhoneNumber)
            .HasMaxLength(16)
            .IsRequired(false);

        link.Property(x => x.Username)
            .HasMaxLength(64);

        link.Property(x => x.LinkedAt)
            .IsRequired();

        link.HasIndex(x => x.TelegramUserId)
            .IsUnique();

        link.HasIndex(x => x.PhoneNumber)
            .IsUnique()
            .HasFilter("\"PhoneNumber\" IS NOT NULL");

        var token = model.Entity<TelegramLinkToken>();

        token.ToTable("telegram_link_tokens", "banking");
        token.HasKey(x => x.Id);

        token.Property(x => x.Id)
            .ValueGeneratedNever();

        token.Property(x => x.UserId)
            .IsRequired();

        token.Property(x => x.TokenHash)
            .HasMaxLength(64)
            .IsRequired();

        token.Property(x => x.CreatedAt)
            .IsRequired();

        token.Property(x => x.ExpiresAt)
            .IsRequired();

        token.Property(x => x.PendingTelegramUserId);

        token.Property(x => x.PendingChatId);

        token.HasIndex(x => x.TokenHash)
            .IsUnique();

        token.HasIndex(x => new { x.UserId, x.CreatedAt });

        var processedUpdate = model.Entity<TelegramProcessedUpdate>();

        processedUpdate.ToTable("telegram_processed_updates", "banking");
        processedUpdate.HasKey(x => x.UpdateId);

        processedUpdate.Property(x => x.UpdateId)
            .ValueGeneratedNever();

        processedUpdate.Property(x => x.LeaseExpiresAt)
            .IsRequired();

        processedUpdate.Property(x => x.ProcessedAt);

        processedUpdate.HasIndex(x => x.LeaseExpiresAt);

        var recovery = model.Entity<TelegramPasswordRecovery>();

        recovery.ToTable("telegram_password_recoveries", "banking");
        recovery.HasKey(x => x.UserId);

        recovery.Property(x => x.UserId)
            .ValueGeneratedNever();

        recovery.Property(x => x.CodeHash)
            .HasMaxLength(64)
            .IsRequired();

        recovery.Property(x => x.CreatedAt)
            .IsRequired();

        recovery.Property(x => x.ExpiresAt)
            .IsRequired();

        recovery.Property(x => x.FailedAttempts)
            .IsRequired();

        recovery.Property(x => x.ConsumedAt);

        recovery.Property(x => x.LastRequestedAt)
            .IsRequired();

        recovery.Property(x => x.WindowStartedAt)
            .IsRequired();

        recovery.Property(x => x.RequestsInWindow)
            .IsRequired();

        recovery.HasIndex(x => x.ExpiresAt);
    }
}

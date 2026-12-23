
using Flenta.Application.Abstractions;
using Flenta.Application.Abstractions.Telegram;
using Flenta.Application.Features.Telegram;

namespace Flenta.Tests.Telegram;

public sealed class TelegramUpdateHandlerTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task HandleAsync_DuplicateUpdate_ProcessesOnlyOnce()
    {
        var repository = new TelegramMemoryStore();
        var bot = new TelegramTestBot();
        var handler = CreateHandler(repository, bot);

        var update = CreateUpdate(1001, "/start invalid");

        await handler.HandleAsync(update, CancellationToken.None);
        await handler.HandleAsync(update, CancellationToken.None);

        Assert.Single(bot.TextMessages);
        Assert.Contains("invalid", bot.TextMessages[0].Text);
        Assert.Contains(1001, repository.ProcessedUpdates);
    }

    [Fact]
    public async Task HandleAsync_UpdateWithoutMessage_MarksUpdateProcessed()
    {
        var repository = new TelegramMemoryStore();
        var bot = new TelegramTestBot();
        var handler = CreateHandler(repository, bot);

        var update = new TelegramUpdate
        {
            UpdateId = 1002,
            Message = null
        };

        await handler.HandleAsync(update, CancellationToken.None);

        Assert.Contains(1002, repository.ProcessedUpdates);
        Assert.Empty(bot.TextMessages);
        Assert.Empty(bot.ContactRequests);
    }

    [Fact]
    public async Task HandleAsync_InvalidStartToken_RejectsRequest()
    {
        var repository = new TelegramMemoryStore();
        var bot = new TelegramTestBot();
        var handler = CreateHandler(repository, bot);

        var update = CreateUpdate(1003, "/start invalid");

        await handler.HandleAsync(update, CancellationToken.None);

        var message = Assert.Single(bot.TextMessages);

        Assert.Equal(123456789, message.ChatId);
        Assert.Contains("invalid", message.Text);
        Assert.Empty(repository.ReserveCalls);
    }

    [Fact]
    public async Task HandleAsync_ForeignContact_DoesNotLinkAccount()
    {
        var repository = new TelegramMemoryStore();
        var bot = new TelegramTestBot();
        var handler = CreateHandler(repository, bot);

        var update = new TelegramUpdate
        {
            UpdateId = 1004,
            Message = new TelegramMessage
            {
                MessageId = 1,
                From = new TelegramUser
                {
                    Id = 123456789,
                    Username = "test_user"
                },
                Chat = new TelegramChat
                {
                    Id = 123456789,
                    Type = "private"
                },
                Contact = new TelegramContact
                {
                    UserId = 987654321,
                    PhoneNumber = "+49123456789"
                }
            }
        };

        await handler.HandleAsync(update, CancellationToken.None);

        var message = Assert.Single(bot.TextMessages);

        Assert.Contains("own contact", message.Text);
        Assert.Equal(0, repository.CompleteReservedCalls);
        Assert.Contains(1004, repository.ProcessedUpdates);
    }

    [Fact]
    public async Task HandleAsync_ValidStartAndOwnContact_LinksAccount()
    {
        var repository = new TelegramMemoryStore
        {
            ReservationResult = TelegramLinkTokenReservationResult.Reserved,
            CompletionResult = TelegramLinkCompletionResult.Linked
        };

        var bot = new TelegramTestBot();
        var handler = CreateHandler(repository, bot);

        var startUpdate = CreateUpdate(
            1005,
            "/start abcdefghijklmnopqrstuvwxyz12345678901234567");

        await handler.HandleAsync(startUpdate, CancellationToken.None);

        var contactUpdate = new TelegramUpdate
        {
            UpdateId = 1006,
            Message = new TelegramMessage
            {
                From = new TelegramUser
                {
                    Id = 123456789,
                    Username = "test_user"
                },
                Chat = new TelegramChat
                {
                    Id = 123456789,
                    Type = "private"
                },
                Contact = new TelegramContact
                {
                    UserId = 123456789,
                    PhoneNumber = "+49123456789"
                }
            }
        };

        await handler.HandleAsync(contactUpdate, CancellationToken.None);

        Assert.Single(bot.ContactRequests);
        Assert.Contains(
            bot.TextMessages,
            message => message.Text.Contains("successfully linked"));

        Assert.Equal(1, repository.CompleteReservedCalls);
        Assert.Equal("+49123456789", repository.LastPhoneNumber);
        Assert.Contains(1005, repository.ProcessedUpdates);
        Assert.Contains(1006, repository.ProcessedUpdates);
    }

    [Fact]
    public async Task HandleAsync_ContactWithoutInternationalPrefix_NormalizesPhoneNumber()
    {
        var repository = new TelegramMemoryStore
        {
            ReservationResult = TelegramLinkTokenReservationResult.Reserved,
            CompletionResult = TelegramLinkCompletionResult.Linked
        };

        var bot = new TelegramTestBot();
        var handler = CreateHandler(repository, bot);

        var update = new TelegramUpdate
        {
            UpdateId = 1008,
            Message = new TelegramMessage
            {
                From = new TelegramUser
                {
                    Id = 123456789,
                    Username = "test_user"
                },
                Chat = new TelegramChat
                {
                    Id = 123456789,
                    Type = "private"
                },
                Contact = new TelegramContact
                {
                    UserId = 123456789,
                    PhoneNumber = "49123456789"
                }
            }
        };

        await handler.HandleAsync(update, CancellationToken.None);

        Assert.Equal("+49123456789", repository.LastPhoneNumber);
        Assert.Equal(1, repository.CompleteReservedCalls);
    }

    [Fact]
    public async Task HandleAsync_InvalidPhoneNumber_DoesNotLinkAccount()
    {
        var repository = new TelegramMemoryStore
        {
            ReservationResult = TelegramLinkTokenReservationResult.Reserved
        };

        var bot = new TelegramTestBot();
        var handler = CreateHandler(repository, bot);

        var update = new TelegramUpdate
        {
            UpdateId = 1009,
            Message = new TelegramMessage
            {
                From = new TelegramUser
                {
                    Id = 123456789,
                    Username = "test_user"
                },
                Chat = new TelegramChat
                {
                    Id = 123456789,
                    Type = "private"
                },
                Contact = new TelegramContact
                {
                    UserId = 123456789,
                    PhoneNumber = "invalid"
                }
            }
        };

        await handler.HandleAsync(update, CancellationToken.None);

        Assert.Equal(0, repository.CompleteReservedCalls);
        Assert.Null(repository.LastPhoneNumber);
        Assert.Contains(
            bot.TextMessages,
            message => message.Text.Contains("phone number is invalid"));
    }

    [Fact]
    public async Task HandleAsync_ExpiredLease_AllowsRetry()
    {
        var repository = new TelegramMemoryStore();
        var bot = new TelegramTestBot
        {
            ThrowOnTextMessage = true
        };

        var clock = new TelegramTestClock(Now);
        var handler = CreateHandler(repository, bot, clock);

        var update = CreateUpdate(1007, "/start invalid");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(update, CancellationToken.None));

        Assert.DoesNotContain(1007, repository.ProcessedUpdates);

        clock.Advance(TimeSpan.FromMinutes(3));
        bot.ThrowOnTextMessage = false;

        await handler.HandleAsync(update, CancellationToken.None);

        Assert.Single(bot.TextMessages);
        Assert.Contains(1007, repository.ProcessedUpdates);
    }

    private static TelegramUpdateHandler CreateHandler(
        TelegramMemoryStore repository,
        TelegramTestBot bot,
        TelegramTestClock? clock = null)
    {
        return new TelegramUpdateHandler(
            repository,
            bot,
            clock ?? new TelegramTestClock(Now));
    }

    private static TelegramUpdate CreateUpdate(long updateId, string text)
    {
        return new TelegramUpdate
        {
            UpdateId = updateId,
            Message = new TelegramMessage
            {
                MessageId = 1,
                From = new TelegramUser
                {
                    Id = 123456789,
                    Username = "test_user"
                },
                Chat = new TelegramChat
                {
                    Id = 123456789,
                    Type = "private"
                },
                Text = text
            }
        };
    }
}

internal sealed class TelegramTestClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; private set; } = now;

    public void Advance(TimeSpan duration)
    {
        UtcNow = UtcNow.Add(duration);
    }
}

internal sealed class TelegramTestBot : ITelegramBotClient
{
    public List<(long ChatId, string Text)> TextMessages { get; } = [];

    public List<(long ChatId, string Text)> ContactRequests { get; } = [];

    public bool ThrowOnTextMessage { get; set; }

    public Task SendTextMessageAsync(
        long chatId,
        string text,
        CancellationToken cancellationToken = default)
    {
        if (ThrowOnTextMessage)
        {
            throw new InvalidOperationException("Simulated Telegram API failure.");
        }

        TextMessages.Add((chatId, text));
        return Task.CompletedTask;
    }

    public Task SendContactRequestAsync(
        long chatId,
        string text,
        CancellationToken cancellationToken = default)
    {
        ContactRequests.Add((chatId, text));
        return Task.CompletedTask;
    }
}

internal sealed class TelegramMemoryStore : ITelegramLinkRepository
{
    private readonly Dictionary<long, DateTimeOffset> acquiredUpdates = [];

    public HashSet<long> ProcessedUpdates { get; } = [];

    public List<string> ReserveCalls { get; } = [];

    public int CompleteReservedCalls { get; private set; }

    public string? LastPhoneNumber { get; private set; }

    public TelegramLinkTokenReservationResult ReservationResult { get; set; }
        = TelegramLinkTokenReservationResult.InvalidOrExpired;

    public TelegramLinkCompletionResult CompletionResult { get; set; }
        = TelegramLinkCompletionResult.InvalidOrExpired;

    public Task<bool> UnlinkAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(false);
    }

    public Task<TelegramLinkInfo?> GetLinkAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<TelegramLinkInfo?>(null);
    }

    public Task<bool> TryAcquireUpdateAsync(
        long updateId,
        DateTimeOffset now,
        DateTimeOffset leaseExpiresAt,
        CancellationToken cancellationToken)
    {
        if (ProcessedUpdates.Contains(updateId))
            return Task.FromResult(false);

        if (acquiredUpdates.TryGetValue(updateId, out var currentLease) &&
            currentLease > now)
        {
            return Task.FromResult(false);
        }

        acquiredUpdates[updateId] = leaseExpiresAt;

        return Task.FromResult(true);
    }

    public Task MarkUpdateProcessedAsync(
        long updateId,
        DateTimeOffset processedAt,
        CancellationToken cancellationToken)
    {
        acquiredUpdates.Remove(updateId);
        ProcessedUpdates.Add(updateId);

        return Task.CompletedTask;
    }

    public Task<TelegramLinkTokenCreationResult> CreateLinkTokenAsync(
        Guid userId,
        string tokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(TelegramLinkTokenCreationResult.Created);
    }

    public Task<TelegramLinkTokenReservationResult> ReserveLinkTokenAsync(
        string tokenHash,
        long telegramUserId,
        long chatId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ReserveCalls.Add(tokenHash);
        return Task.FromResult(ReservationResult);
    }

    public Task<TelegramLinkCompletionResult> CompleteLinkAsync(
        string tokenHash,
        long telegramUserId,
        long chatId,
        string phoneNumber,
        string? username,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        LastPhoneNumber = phoneNumber;

        return Task.FromResult(
            TelegramLinkCompletionResult.InvalidOrExpired);
    }

    public Task<TelegramLinkCompletionResult> CompleteReservedLinkAsync(
        long telegramUserId,
        long chatId,
        string phoneNumber,
        string? username,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        CompleteReservedCalls++;
        LastPhoneNumber = phoneNumber;

        return Task.FromResult(CompletionResult);
    }

    public Task DeleteLinkTokensAsync(Guid userId, CancellationToken ct)
        => Task.CompletedTask;

    public Task<Guid?> FindUserIdByPhoneAsync(string phoneNumber, CancellationToken cancellationToken)
        => Task.FromResult<Guid?>(null);
}

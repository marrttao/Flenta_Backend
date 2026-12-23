using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Flenta.Application.Abstractions.Telegram;
using Flenta.Application.Features.Auth;
using Flenta.Infrastructure.Persistence.Banking;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Flenta.Infrastructure.Telegram;

internal sealed class PostgresTelegramLinkRepository(
    BankingDbContext db) :
    ITelegramLinkRepository,
    ITelegramPasswordRecoveryRepository
{
    private static void Log(string tag, string msg) =>
        Console.WriteLine($"[{DateTimeOffset.UtcNow:O}] [{tag}] {msg}");

    private static void LogEx(string tag, string msg, Exception ex)
    {
        Log(tag, $"{msg} | {ex.GetType().Name}: {ex.Message}");
        Log(tag, $"StackTrace: {ex.StackTrace}");
        if (ex.InnerException is not null)
            Log(tag, $"Inner: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
    }

    public Task<TelegramLinkInfo?> GetLinkAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("User ID cannot be empty.", nameof(userId));

        Log("GetLinkAsync", $"START userId={userId}");

        return StorageAsync(() =>
            db.TelegramLinks
                .AsNoTracking()
                .Where(x => x.UserId == userId)
                .Select(x => new TelegramLinkInfo(
                    x.Username,
                    x.LinkedAt))
                .SingleOrDefaultAsync(cancellationToken));
    }

    public Task<TelegramRecoveryTarget?> FindRecoveryTargetByPhoneAsync(
        string phoneNumber,
        CancellationToken cancellationToken)
    {
        ValidatePhoneNumber(phoneNumber);

        Log("FindRecoveryTargetByPhoneAsync", $"START phone={phoneNumber}");

        return StorageAsync(() =>
            db.TelegramLinks
                .AsNoTracking()
                .Where(x => x.PhoneNumber == phoneNumber)
                .Select(x => new TelegramRecoveryTarget(
                    x.UserId,
                    x.ChatId))
                .SingleOrDefaultAsync(cancellationToken));
    }

    public Task<TelegramRecoveryCreationResult> CreateOrReplaceRecoveryAsync(
        Guid userId,
        string codeHash,
        DateTimeOffset now,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("User ID cannot be empty.", nameof(userId));

        if (string.IsNullOrWhiteSpace(codeHash) || codeHash.Length != 64)
            throw new ArgumentException("Code hash must contain 64 characters.", nameof(codeHash));

        if (expiresAt <= now)
            throw new ArgumentException("Expiration must be after creation.");

        Log("CreateOrReplaceRecoveryAsync", $"START userId={userId} codeHashPrefix={codeHash[..8]}");

        return StorageAsync(async () =>
        {
            await using var transaction =
                await db.Database.BeginTransactionAsync(cancellationToken);

            await AcquireLockAsync($"user:{userId:N}", cancellationToken);

            var linked = await db.TelegramLinks
                .AnyAsync(x => x.UserId == userId, cancellationToken);

            Log("CreateOrReplaceRecoveryAsync", $"linked={linked} userId={userId}");

            if (!linked)
            {
                await transaction.CommitAsync(cancellationToken);
                Log("CreateOrReplaceRecoveryAsync", $"NotLinked userId={userId}");
                return TelegramRecoveryCreationResult.NotLinked;
            }

            var recovery = await db.TelegramPasswordRecoveries
                .FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);

            if (recovery is not null)
            {
                if (now - recovery.LastRequestedAt < TimeSpan.FromSeconds(60))
                {
                    await transaction.CommitAsync(cancellationToken);
                    Log("CreateOrReplaceRecoveryAsync", $"Cooldown userId={userId}");
                    return TelegramRecoveryCreationResult.Cooldown;
                }

                if (now - recovery.WindowStartedAt < TimeSpan.FromHours(1) &&
                    recovery.RequestsInWindow >= 3)
                {
                    await transaction.CommitAsync(cancellationToken);
                    Log("CreateOrReplaceRecoveryAsync", $"LimitReached userId={userId}");
                    return TelegramRecoveryCreationResult.LimitReached;
                }

                recovery.Issue(codeHash, now, expiresAt);
            }
            else
            {
                db.TelegramPasswordRecoveries.Add(
                    new TelegramPasswordRecovery(
                        userId,
                        codeHash,
                        now,
                        expiresAt));
            }

            Log("CreateOrReplaceRecoveryAsync", $"calling SaveChangesAsync userId={userId}");
            try
            {
                var affected = await db.SaveChangesAsync(cancellationToken);
                Log("CreateOrReplaceRecoveryAsync", $"SaveChangesAsync OK affected={affected}");
            }
            catch (Exception ex)
            {
                LogEx("CreateOrReplaceRecoveryAsync", $"SaveChangesAsync FAILED userId={userId}", ex);
                throw;
            }

            await transaction.CommitAsync(cancellationToken);
            Log("CreateOrReplaceRecoveryAsync", $"DONE userId={userId}");

            return TelegramRecoveryCreationResult.Created;
        });
    }

    public Task<bool> TryConsumeRecoveryAsync(
        Guid userId,
        string codeHash,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("User ID cannot be empty.", nameof(userId));

        if (string.IsNullOrWhiteSpace(codeHash) || codeHash.Length != 64)
            throw new ArgumentException("Code hash must contain 64 characters.", nameof(codeHash));

        Log("TryConsumeRecoveryAsync", $"START userId={userId}");

        return StorageAsync(async () =>
        {
            await using var transaction =
                await db.Database.BeginTransactionAsync(cancellationToken);

            await AcquireLockAsync($"user:{userId:N}", cancellationToken);

            var recovery = await db.TelegramPasswordRecoveries
                .FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);

            if (recovery is null || !recovery.IsUsable(now))
            {
                await transaction.CommitAsync(cancellationToken);
                Log("TryConsumeRecoveryAsync", $"not usable userId={userId}");
                return false;
            }

            var expected = Encoding.ASCII.GetBytes(recovery.CodeHash);
            var supplied = Encoding.ASCII.GetBytes(codeHash);

            var matches = CryptographicOperations.FixedTimeEquals(
                expected,
                supplied);

            CryptographicOperations.ZeroMemory(expected);
            CryptographicOperations.ZeroMemory(supplied);

            if (!matches)
            {
                recovery.RegisterFailedAttempt();

                Log("TryConsumeRecoveryAsync", $"mismatch -> RegisterFailedAttempt userId={userId}");
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return false;
            }

            recovery.Consume(now);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            Log("TryConsumeRecoveryAsync", $"DONE consumed userId={userId}");
            return true;
        });
    }

    public Task<bool> UnlinkAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("User ID cannot be empty.", nameof(userId));

        Log("UnlinkAsync", $"START userId={userId}");

        return StorageAsync(async () =>
        {
            await using var transaction =
                await db.Database.BeginTransactionAsync(cancellationToken);

            await AcquireLockAsync($"user:{userId:N}", cancellationToken);

            var recovery = await db.TelegramPasswordRecoveries
                .FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);

            var link = await db.TelegramLinks
                .FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);

            var tokens = await db.TelegramLinkTokens
                .Where(x => x.UserId == userId)
                .ToListAsync(cancellationToken);

            Log("UnlinkAsync", $"found link={(link is not null)} tokens={tokens.Count} recovery={(recovery is not null)} userId={userId}");

            if (link is not null)
                db.TelegramLinks.Remove(link);

            if (tokens.Count > 0)
                db.TelegramLinkTokens.RemoveRange(tokens);

            try
            {
                var affected = await db.SaveChangesAsync(cancellationToken);
                Log("UnlinkAsync", $"SaveChangesAsync OK affected={affected}");
            }
            catch (Exception ex)
            {
                LogEx("UnlinkAsync", $"SaveChangesAsync FAILED userId={userId}", ex);
                throw;
            }

            await transaction.CommitAsync(cancellationToken);
            Log("UnlinkAsync", $"DONE userId={userId}");
            return link is not null;
        });
    }

    public Task<bool> VerifyRecoveryAsync(
        Guid userId,
        string codeHash,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("User ID cannot be empty.", nameof(userId));

        if (string.IsNullOrWhiteSpace(codeHash) || codeHash.Length != 64)
            throw new ArgumentException("Code hash must contain 64 characters.", nameof(codeHash));

        Log("VerifyRecoveryAsync", $"START userId={userId}");

        return StorageAsync(async () =>
        {
            await using var transaction =
                await db.Database.BeginTransactionAsync(cancellationToken);

            await AcquireLockAsync($"user:{userId:N}", cancellationToken);

            var recovery = await db.TelegramPasswordRecoveries
                .FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);

            if (recovery is null || !recovery.IsUsable(now))
            {
                await transaction.CommitAsync(cancellationToken);
                Log("VerifyRecoveryAsync", $"not usable userId={userId}");
                return false;
            }

            var expected = Encoding.ASCII.GetBytes(recovery.CodeHash);
            var supplied = Encoding.ASCII.GetBytes(codeHash);

            var matches = CryptographicOperations.FixedTimeEquals(expected, supplied);

            CryptographicOperations.ZeroMemory(expected);
            CryptographicOperations.ZeroMemory(supplied);

            if (!matches)
            {
                recovery.RegisterFailedAttempt();
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                Log("VerifyRecoveryAsync", $"mismatch -> RegisterFailedAttempt userId={userId}");
                return false;
            }

            await transaction.CommitAsync(cancellationToken);
            Log("VerifyRecoveryAsync", $"DONE ok (not consumed) userId={userId}");
            return true;
        });
    }

    public async Task<TelegramLinkTokenCreationResult> CreateLinkTokenAsync(
        Guid userId,
        string tokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        var conn = db.Database.GetDbConnection();
        Log("CreateLinkTokenAsync",
            $"START userId={userId} hashPrefix={tokenHash[..8]} host={conn.DataSource} db={conn.Database}");

        try
        {
            var alreadyLinked = await db.TelegramLinks
                .AsNoTracking()
                .AnyAsync(x => x.UserId == userId, cancellationToken);

            Log("CreateLinkTokenAsync", $"alreadyLinked={alreadyLinked} userId={userId}");

            if (alreadyLinked)
            {
                Log("CreateLinkTokenAsync", $"returning UserAlreadyLinked userId={userId}");
                return TelegramLinkTokenCreationResult.UserAlreadyLinked;
            }

            var entity = new TelegramLinkToken(
                Guid.NewGuid(),
                userId,
                tokenHash,
                createdAt,
                expiresAt);

            await db.TelegramLinkTokens.AddAsync(entity, cancellationToken);
            Log("CreateLinkTokenAsync", $"entity added id={entity.Id} calling SaveChangesAsync");

            int affected;
            try
            {
                affected = await db.SaveChangesAsync(cancellationToken);
                Log("CreateLinkTokenAsync", $"SaveChangesAsync OK affected={affected} id={entity.Id}");
            }
            catch (Exception ex)
            {
                LogEx("CreateLinkTokenAsync", $"SaveChangesAsync FAILED id={entity.Id}", ex);
                throw;
            }

            if (affected == 0)
                Log("CreateLinkTokenAsync", $"WARNING affected=0 — запис НЕ виконано! id={entity.Id}");

            Log("CreateLinkTokenAsync", $"DONE id={entity.Id}");
            return TelegramLinkTokenCreationResult.Created;
        }
        catch (Exception ex)
        {
            LogEx("CreateLinkTokenAsync", $"FAILED userId={userId}", ex);
            throw;
        }
    }

    public Task<TelegramLinkTokenReservationResult> ReserveLinkTokenAsync(
        string tokenHash,
        long telegramUserId,
        long chatId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (telegramUserId <= 0 || chatId <= 0)
            throw new ArgumentOutOfRangeException(nameof(telegramUserId));

        Log("ReserveLinkTokenAsync",
            $"START hashPrefix={tokenHash[..8]} tgUserId={telegramUserId} chatId={chatId}");

        return StorageAsync(async () =>
        {
            await using var transaction =
                await db.Database.BeginTransactionAsync(cancellationToken);

            await AcquireLockAsync($"token:{tokenHash}", cancellationToken);
            await AcquireLockAsync($"telegram:{telegramUserId}", cancellationToken);

            var token = await db.TelegramLinkTokens
                .FirstOrDefaultAsync(x => x.TokenHash == tokenHash, cancellationToken);

            if (token is null ||
                token.ConsumedAt.HasValue ||
                token.ExpiresAt <= now)
            {
                await transaction.CommitAsync(cancellationToken);
                Log("ReserveLinkTokenAsync", $"InvalidOrExpired hashPrefix={tokenHash[..8]}");
                return TelegramLinkTokenReservationResult.InvalidOrExpired;
            }

            if (token.PendingTelegramUserId.HasValue ||
                token.PendingChatId.HasValue)
            {
                var sameReservation =
                    token.PendingTelegramUserId == telegramUserId &&
                    token.PendingChatId == chatId;

                await transaction.CommitAsync(cancellationToken);
                Log("ReserveLinkTokenAsync",
                    $"already pending same={sameReservation} tgUserId={telegramUserId}");

                return sameReservation
                    ? TelegramLinkTokenReservationResult.Reserved
                    : TelegramLinkTokenReservationResult.AlreadyReserved;
            }

            var anotherReservationExists = await db.TelegramLinkTokens
                .AnyAsync(x =>
                    x.Id != token.Id &&
                    x.PendingTelegramUserId == telegramUserId &&
                    x.ConsumedAt == null &&
                    x.ExpiresAt > now,
                    cancellationToken);

            if (anotherReservationExists)
            {
                await transaction.CommitAsync(cancellationToken);
                Log("ReserveLinkTokenAsync", $"AlreadyReserved (another) tgUserId={telegramUserId}");
                return TelegramLinkTokenReservationResult.AlreadyReserved;
            }

            token.Reserve(telegramUserId, chatId);

            try
            {
                var affected = await db.SaveChangesAsync(cancellationToken);
                Log("ReserveLinkTokenAsync", $"SaveChangesAsync OK affected={affected}");
            }
            catch (Exception ex)
            {
                LogEx("ReserveLinkTokenAsync", $"SaveChangesAsync FAILED tgUserId={telegramUserId}", ex);
                throw;
            }

            await transaction.CommitAsync(cancellationToken);
            Log("ReserveLinkTokenAsync", $"DONE Reserved tgUserId={telegramUserId}");
            return TelegramLinkTokenReservationResult.Reserved;
        });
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
        ValidatePhoneNumber(phoneNumber);

        if (telegramUserId <= 0 || chatId <= 0)
            throw new ArgumentOutOfRangeException(nameof(telegramUserId));

        Log("CompleteLinkAsync",
            $"START hashPrefix={tokenHash[..8]} tgUserId={telegramUserId} phone={phoneNumber}");

        return StorageAsync(async () =>
        {
            await using var transaction =
                await db.Database.BeginTransactionAsync(cancellationToken);

            await AcquireLockAsync($"token:{tokenHash}", cancellationToken);

            var token = await db.TelegramLinkTokens
                .FirstOrDefaultAsync(x => x.TokenHash == tokenHash, cancellationToken);

            if (token is null || token.ConsumedAt.HasValue || token.ExpiresAt <= now)
            {
                await transaction.CommitAsync(cancellationToken);
                Log("CompleteLinkAsync", $"InvalidOrExpired hashPrefix={tokenHash[..8]}");
                return TelegramLinkCompletionResult.InvalidOrExpired;
            }

            if (token.PendingTelegramUserId != telegramUserId ||
                token.PendingChatId != chatId)
            {
                await transaction.CommitAsync(cancellationToken);
                Log("CompleteLinkAsync", $"ReservationMismatch hashPrefix={tokenHash[..8]}");
                return TelegramLinkCompletionResult.ReservationMismatch;
            }

            await AcquireLockAsync($"user:{token.UserId:N}", cancellationToken);
            await AcquireLockAsync($"telegram:{telegramUserId}", cancellationToken);
            await AcquireLockAsync($"phone:{phoneNumber}", cancellationToken);

            var userAlreadyLinked = await db.TelegramLinks
                .AnyAsync(x => x.UserId == token.UserId, cancellationToken);
            if (userAlreadyLinked)
            {
                await transaction.CommitAsync(cancellationToken);
                Log("CompleteLinkAsync", $"UserAlreadyLinked userId={token.UserId}");
                return TelegramLinkCompletionResult.UserAlreadyLinked;
            }

            var telegramAlreadyLinked = await db.TelegramLinks
                .AnyAsync(x => x.TelegramUserId == telegramUserId, cancellationToken);
            if (telegramAlreadyLinked)
            {
                await transaction.CommitAsync(cancellationToken);
                Log("CompleteLinkAsync", $"TelegramAccountAlreadyLinked tgUserId={telegramUserId}");
                return TelegramLinkCompletionResult.TelegramAccountAlreadyLinked;
            }

            var phoneAlreadyLinked = await db.TelegramLinks
                .AnyAsync(x => x.PhoneNumber == phoneNumber, cancellationToken);
            if (phoneAlreadyLinked)
            {
                await transaction.CommitAsync(cancellationToken);
                Log("CompleteLinkAsync", $"PhoneNumberAlreadyLinked phone={phoneNumber}");
                return TelegramLinkCompletionResult.PhoneNumberAlreadyLinked;
            }

            db.TelegramLinks.Add(new TelegramLink(
                token.UserId,
                telegramUserId,
                chatId,
                phoneNumber,
                NormalizeUsername(username),
                now));

            token.Consume(now);

            try
            {
                var affected = await db.SaveChangesAsync(cancellationToken);
                Log("CompleteLinkAsync", $"SaveChangesAsync OK affected={affected}");
            }
            catch (Exception ex)
            {
                LogEx("CompleteLinkAsync", $"SaveChangesAsync FAILED userId={token.UserId}", ex);
                throw;
            }

            await transaction.CommitAsync(cancellationToken);
            Log("CompleteLinkAsync", $"DONE Linked userId={token.UserId}");
            return TelegramLinkCompletionResult.Linked;
        });
    }

    public Task<TelegramLinkCompletionResult> CompleteReservedLinkAsync(
        long telegramUserId,
        long chatId,
        string phoneNumber,
        string? username,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ValidatePhoneNumber(phoneNumber);

        if (telegramUserId <= 0 || chatId <= 0)
            throw new ArgumentOutOfRangeException(nameof(telegramUserId));

        Log("CompleteReservedLinkAsync",
            $"START tgUserId={telegramUserId} chatId={chatId} phone={phoneNumber}");

        return StorageAsync(async () =>
        {
            await using var transaction =
                await db.Database.BeginTransactionAsync(cancellationToken);

            var candidates = await db.TelegramLinkTokens
                .Where(x =>
                    x.PendingTelegramUserId == telegramUserId &&
                    x.PendingChatId == chatId &&
                    x.ConsumedAt == null &&
                    x.ExpiresAt > now)
                .ToListAsync(cancellationToken);

            if (candidates.Count != 1)
            {
                await transaction.CommitAsync(cancellationToken);
                Log("CompleteReservedLinkAsync",
                    $"InvalidOrExpired candidates={candidates.Count} tgUserId={telegramUserId}");
                return TelegramLinkCompletionResult.InvalidOrExpired;
            }

            var tokenId = candidates[0].Id;
            var tokenHash = candidates[0].TokenHash;

            await AcquireLockAsync($"token:{tokenHash}", cancellationToken);

            var token = await db.TelegramLinkTokens
                .FirstOrDefaultAsync(x => x.Id == tokenId, cancellationToken);

            if (token is null ||
                token.ConsumedAt.HasValue ||
                token.ExpiresAt <= now ||
                token.PendingTelegramUserId != telegramUserId ||
                token.PendingChatId != chatId)
            {
                await transaction.CommitAsync(cancellationToken);
                Log("CompleteReservedLinkAsync", $"InvalidOrExpired (recheck) id={tokenId}");
                return TelegramLinkCompletionResult.InvalidOrExpired;
            }

            await AcquireLockAsync($"user:{token.UserId:N}", cancellationToken);
            await AcquireLockAsync($"telegram:{telegramUserId}", cancellationToken);
            await AcquireLockAsync($"phone:{phoneNumber}", cancellationToken);

            var activeReservations = await db.TelegramLinkTokens
                .Where(x =>
                    x.PendingTelegramUserId == telegramUserId &&
                    x.PendingChatId == chatId &&
                    x.ConsumedAt == null &&
                    x.ExpiresAt > now)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);

            if (activeReservations.Count != 1 ||
                activeReservations[0] != token.Id)
            {
                await transaction.CommitAsync(cancellationToken);
                Log("CompleteReservedLinkAsync",
                    $"InvalidOrExpired (active={activeReservations.Count}) id={token.Id}");
                return TelegramLinkCompletionResult.InvalidOrExpired;
            }

            var userAlreadyLinked = await db.TelegramLinks
                .AnyAsync(x => x.UserId == token.UserId, cancellationToken);
            if (userAlreadyLinked)
            {
                await transaction.CommitAsync(cancellationToken);
                Log("CompleteReservedLinkAsync", $"UserAlreadyLinked userId={token.UserId}");
                return TelegramLinkCompletionResult.UserAlreadyLinked;
            }

            var telegramAlreadyLinked = await db.TelegramLinks
                .AnyAsync(x => x.TelegramUserId == telegramUserId, cancellationToken);
            if (telegramAlreadyLinked)
            {
                await transaction.CommitAsync(cancellationToken);
                Log("CompleteReservedLinkAsync", $"TelegramAccountAlreadyLinked tgUserId={telegramUserId}");
                return TelegramLinkCompletionResult.TelegramAccountAlreadyLinked;
            }

            var phoneAlreadyLinked = await db.TelegramLinks
                .AnyAsync(x => x.PhoneNumber == phoneNumber, cancellationToken);
            if (phoneAlreadyLinked)
            {
                await transaction.CommitAsync(cancellationToken);
                Log("CompleteReservedLinkAsync", $"PhoneNumberAlreadyLinked phone={phoneNumber}");
                return TelegramLinkCompletionResult.PhoneNumberAlreadyLinked;
            }

            db.TelegramLinks.Add(new TelegramLink(
                token.UserId,
                telegramUserId,
                chatId,
                phoneNumber,
                NormalizeUsername(username),
                now));

            token.Consume(now);

            try
            {
                var affected = await db.SaveChangesAsync(cancellationToken);
                Log("CompleteReservedLinkAsync", $"SaveChangesAsync OK affected={affected}");
            }
            catch (Exception ex)
            {
                LogEx("CompleteReservedLinkAsync", $"SaveChangesAsync FAILED userId={token.UserId}", ex);
                throw;
            }

            await transaction.CommitAsync(cancellationToken);
            Log("CompleteReservedLinkAsync", $"DONE Linked userId={token.UserId}");
            return TelegramLinkCompletionResult.Linked;
        });
    }

    public Task<bool> TryAcquireUpdateAsync(
        long updateId,
        DateTimeOffset now,
        DateTimeOffset leaseExpiresAt,
        CancellationToken cancellationToken)
    {
        if (updateId < 0)
            throw new ArgumentOutOfRangeException(nameof(updateId));

        if (leaseExpiresAt <= now)
            throw new ArgumentException("Lease expiration must be after now.");

        Log("TryAcquireUpdateAsync", $"START updateId={updateId}");

        return StorageAsync(async () =>
        {
            await using var transaction =
                await db.Database.BeginTransactionAsync(cancellationToken);

            await AcquireLockAsync($"update:{updateId}", cancellationToken);

            var existing = await db.TelegramProcessedUpdates
                .FirstOrDefaultAsync(x => x.UpdateId == updateId, cancellationToken);

            if (existing is not null)
            {
                if (existing.ProcessedAt.HasValue ||
                    existing.LeaseExpiresAt > now)
                {
                    await transaction.CommitAsync(cancellationToken);
                    Log("TryAcquireUpdateAsync", $"skip processed={existing.ProcessedAt.HasValue} updateId={updateId}");
                    return false;
                }

                existing.RenewLease(leaseExpiresAt);
                Log("TryAcquireUpdateAsync", $"renew lease updateId={updateId}");
            }
            else
            {
                db.TelegramProcessedUpdates.Add(
                    new TelegramProcessedUpdate(updateId, leaseExpiresAt));
                Log("TryAcquireUpdateAsync", $"add new updateId={updateId}");
            }

            try
            {
                var affected = await db.SaveChangesAsync(cancellationToken);
                Log("TryAcquireUpdateAsync", $"SaveChangesAsync OK affected={affected}");
            }
            catch (Exception ex)
            {
                LogEx("TryAcquireUpdateAsync", $"SaveChangesAsync FAILED updateId={updateId}", ex);
                throw;
            }

            await transaction.CommitAsync(cancellationToken);
            Log("TryAcquireUpdateAsync", $"DONE acquired updateId={updateId}");
            return true;
        });
    }

    public Task MarkUpdateProcessedAsync(
        long updateId,
        DateTimeOffset processedAt,
        CancellationToken cancellationToken)
    {
        Log("MarkUpdateProcessedAsync", $"START updateId={updateId}");

        return StorageAsync(async () =>
        {
            await using var transaction =
                await db.Database.BeginTransactionAsync(cancellationToken);

            await AcquireLockAsync($"update:{updateId}", cancellationToken);

            var update = await db.TelegramProcessedUpdates
                .FirstOrDefaultAsync(x => x.UpdateId == updateId, cancellationToken);

            if (update is null)
            {
                Log("MarkUpdateProcessedAsync", $"update NOT FOUND updateId={updateId}");
                throw new InvalidOperationException(
                    "Telegram update reservation was not found.");
            }

            update.MarkProcessed(processedAt);

            var affected = await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            Log("MarkUpdateProcessedAsync", $"DONE updateId={updateId} affected={affected}");
            return true;
        });
    }

    private static void ValidatePhoneNumber(string phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber) ||
            phoneNumber.Length is < 9 or > 16 ||
            phoneNumber[0] != '+' ||
            phoneNumber.Skip(1).Any(c => !char.IsAsciiDigit(c)))
        {
            throw new ArgumentException(
                "Phone number must be in E.164 format.",
                nameof(phoneNumber));
        }
    }

    private static string? NormalizeUsername(string? username)
    {
        if (string.IsNullOrWhiteSpace(username))
            return null;

        var normalized = username.Trim();

        return normalized.Length <= 64
            ? normalized
            : normalized[..64];
    }

    private async Task AcquireLockAsync(
        string key,
        CancellationToken cancellationToken)
    {
        var hash = SHA256.HashData(
            Encoding.UTF8.GetBytes($"flenta:telegram:{key}"));

        try
        {
            var lockId = BinaryPrimitives.ReadInt64BigEndian(hash);

            Log("AcquireLockAsync", $"pg_advisory_xact_lock key={key} lockId={lockId}");

            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({lockId})",
                cancellationToken);

            Log("AcquireLockAsync", $"lock acquired key={key}");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(hash);
        }
    }

    private async Task<T> StorageAsync<T>(Func<Task<T>> action)
    {
        if (string.IsNullOrWhiteSpace(db.Database.GetConnectionString()))
        {
            Log("StorageAsync", "connectionString is empty -> storage_not_configured");
            throw new ApplicationFailureException(
                FailureKind.Unavailable,
                "telegram.storage_not_configured",
                "Telegram storage is not configured.");
        }

        try
        {
            return await action();
        }
        catch (ApplicationFailureException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is NpgsqlException or
            DbUpdateException or
            TimeoutException)
        {
            LogEx("StorageAsync", "wrapping DB exception -> storage_unavailable", exception);
            throw new ApplicationFailureException(
                FailureKind.Unavailable,
                "telegram.storage_unavailable",
                "Telegram storage is temporarily unavailable.");
        }
    }

    public async Task DeleteLinkTokensAsync(Guid userId, CancellationToken cancellationToken)
    {
        var conn = db.Database.GetDbConnection();
        Log("DeleteLinkTokensAsync",
            $"START userId={userId} host={conn.DataSource} db={conn.Database}");

        try
        {
            var affected = await db.TelegramLinkTokens
                .Where(x => x.UserId == userId)
                .ExecuteDeleteAsync(cancellationToken);

            Log("DeleteLinkTokensAsync", $"OK deleted={affected} userId={userId}");
        }
        catch (Exception ex)
        {
            LogEx("DeleteLinkTokensAsync", $"FAILED userId={userId}", ex);
            throw;
        }
    }

    public Task<Guid?> FindUserIdByPhoneAsync(
        string phoneNumber,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber))
            throw new ArgumentException("Phone number cannot be empty.", nameof(phoneNumber));

        Log("FindUserIdByPhoneAsync", $"START phone={phoneNumber}");

        return StorageAsync(() =>
            db.TelegramLinks
                .AsNoTracking()
                .Where(x => x.PhoneNumber == phoneNumber)
                .Select(x => (Guid?)x.UserId)
                .SingleOrDefaultAsync(cancellationToken));
    }
}
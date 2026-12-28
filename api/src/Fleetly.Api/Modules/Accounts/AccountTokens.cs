using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Fleetly.Api.Modules.Messages;
using Fleetly.Domain;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Accounts;

/// <summary>
/// The code that proves an address, and the link that replaces a forgotten password. A new one closes the previous one;
/// at most one a minute and five an hour, so that nobody can flood a mailbox through this site.
/// </summary>
internal sealed class AccountTokens(FleetlyDb db, TenantSession session, Outbox outbox, TimeProvider clock)
{
    private const int MaxFailures = 5;
    private const int MaxPerHour = 5;
    private static readonly TimeSpan CodeLife = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan LinkLife = TimeSpan.FromHours(1);

    /// <summary>Six digits, easy to copy from a telephone. False: one was sent a moment ago.</summary>
    public Task<bool> SendCodeAsync(AppUser user, CancellationToken ct)
    {
        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("000000", CultureInfo.InvariantCulture);
        return SendAsync(user, AccountTokenPurpose.ConfirmEmail, code, CodeLife, OutgoingKind.ConfirmEmail, ("code", code), ct);
    }

    public Task<bool> SendResetLinkAsync(AppUser user, CancellationToken ct)
    {
        var secret = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        return SendAsync(user, AccountTokenPurpose.ResetPassword, secret, LinkLife, OutgoingKind.ResetPassword, ("token", $"{user.Id:N}.{secret}"), ct);
    }

    private async Task<bool> SendAsync(
        AppUser user, AccountTokenPurpose purpose, string secret, TimeSpan life, OutgoingKind kind, (string, string) data, CancellationToken ct)
    {
        var (now, name, hash) = (clock.GetUtcNow().UtcDateTime, purpose.ToString(), Hash(user.Id, secret));
        var (expires, minuteAgo, hourAgo) = (now + life, now.AddMinutes(-1), now.AddHours(-1));
        await session.OpenAccountAsync(user.Id, ct);
        var written = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO fleetly.account_token AS t (user_id, purpose, token_hash, first_sent_at, sent_at, expires_at)
            VALUES ({user.Id}, {name}, {hash}, {now}, {now}, {expires})
            ON CONFLICT (user_id, purpose) DO UPDATE SET token_hash = excluded.token_hash, failures = 0, sent_at = excluded.sent_at, expires_at = excluded.expires_at,
              sent_count = CASE WHEN t.first_sent_at <= {hourAgo} THEN 1 ELSE t.sent_count + 1 END,
              first_sent_at = CASE WHEN t.first_sent_at <= {hourAgo} THEN excluded.first_sent_at ELSE t.first_sent_at END
            WHERE t.sent_at <= {minuteAgo} AND (t.sent_count < {MaxPerHour} OR t.first_sent_at <= {hourAgo})
            """, ct);
        if (written == 1)
        {
            outbox.ToAccount(kind, user, life, data);
            await db.SaveChangesAsync(ct);
        }

        await session.CommitAsync(ct);
        return written == 1;
    }

    /// <summary>
    /// Works once. Each try is counted before the comparison, so that trying many codes at the same time does not give
    /// more than five chances.
    /// </summary>
    public async Task<bool> UseAsync(Guid userId, AccountTokenPurpose purpose, string secret, CancellationToken ct)
    {
        var (now, name, hash) = (clock.GetUtcNow().UtcDateTime, purpose.ToString(), Hash(userId, secret));
        await session.OpenAccountAsync(userId, ct);
        var known = (await db.Database.SqlQuery<string>($"""
            UPDATE fleetly.account_token SET failures = failures + 1
            WHERE user_id = {userId} AND purpose = {name} AND expires_at > {now} AND failures < {MaxFailures}
            RETURNING token_hash AS "Value"
            """).ToListAsync(ct)).SingleOrDefault();
        var good = known is not null
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(known), Encoding.ASCII.GetBytes(hash))
            && await db.AccountTokens.Where(row => row.UserId == userId && row.Purpose == purpose && row.TokenHash == hash).ExecuteDeleteAsync(ct) == 1;
        await session.CommitAsync(ct);
        return good;
    }

    /// <summary>The account is part of the fingerprint: the same six digits give another one for somebody else.</summary>
    private static string Hash(Guid userId, string secret) => AccountEndpoints.Hash($"{userId:N}:{secret}");
}

using System.Text.Json;
using System.Text.RegularExpressions;
using AeroFly.Web.Application.Common;
using AeroFly.Web.Domain.Entities;
using AeroFly.Web.Infrastructure.Data;

namespace AeroFly.Web.Infrastructure.Security;

public sealed partial class AuditService : IAuditService
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<AuditService> _logger;

    private static readonly HashSet<string> SensitiveKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "passwordHash", "token", "otp", "secret", "clientSecret",
        "passport", "passportNumber", "cardNumber", "cvv", "phone", "phoneNumber"
    };

    public AuditService(ApplicationDbContext db, ILogger<AuditService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task LogAsync(
        int? actorUserId,
        string? actorEmail,
        string action,
        string entityName,
        string? entityId,
        object? details,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var maskedEmail = string.IsNullOrWhiteSpace(actorEmail) ? null : PiiMasker.MaskEmail(actorEmail);
            string? safeDetailsJson = null;

            if (details != null)
            {
                var rawJson = JsonSerializer.Serialize(details);
                safeDetailsJson = RedactSensitiveJsonValues(rawJson);
            }

            _db.AuditLogs.Add(new AuditLog
            {
                ActorUserId = actorUserId,
                MaskedActorEmail = maskedEmail,
                Action = action.Length > 60 ? action[..60] : action,
                EntityName = entityName.Length > 60 ? entityName[..60] : entityName,
                EntityId = entityId?.Length > 64 ? entityId[..64] : entityId,
                DetailsJson = safeDetailsJson,
                IpAddress = ipAddress?.Length > 45 ? ipAddress[..45] : ipAddress,
                UserAgent = userAgent?.Length > 256 ? userAgent[..256] : userAgent,
                TimestampUtc = DateTime.UtcNow
            });

            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            // Never crash primary request flow due to audit write failure, but log it securely
            _logger.LogError(ex, "Failed to persist audit log for action {Action} on {EntityName}", action, entityName);
        }
    }

    private static string RedactSensitiveJsonValues(string json)
    {
        foreach (var key in SensitiveKeys)
        {
            json = Regex.Replace(
                json,
                $"\"{Regex.Escape(key)}\"\\s*:\\s*\"[^\"]*\"",
                $"\"{key}\":\"[REDACTED]\"",
                RegexOptions.IgnoreCase);
        }

        // Also mask any stray email patterns inside serialized details
        json = EmailInlineRegex().Replace(json, match => PiiMasker.MaskEmail(match.Value));
        return json;
    }

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.Compiled)]
    private static partial Regex EmailInlineRegex();
}

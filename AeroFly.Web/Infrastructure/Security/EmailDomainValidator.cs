using System.Net;
using System.Net.Sockets;
using AeroFly.Web.Application.Common;
using Microsoft.Extensions.Caching.Distributed;

namespace AeroFly.Web.Infrastructure.Security;

public sealed class EmailDomainValidator : IEmailDomainValidator
{
    private readonly IDistributedCache _cache;
    private readonly ILogger<EmailDomainValidator> _logger;

    private static readonly HashSet<string> DisposableDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "mailinator.com", "tempmail.com", "10minutemail.com", "guerrillamail.com", "yopmail.com", "trashmail.com"
    };

    public EmailDomainValidator(IDistributedCache cache, ILogger<EmailDomainValidator> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    public async Task<bool> HasValidMxRecordAsync(string email, CancellationToken cancellationToken = default)
    {
        var atIdx = email.LastIndexOf('@');
        if (atIdx < 1 || atIdx == email.Length - 1) return false;

        var domain = email[(atIdx + 1)..].Trim().ToLowerInvariant();
        if (DisposableDomains.Contains(domain)) return false;

        var cacheKey = $"mx:{domain}";
        var cached = await _cache.GetStringAsync(cacheKey, cancellationToken);
        if (cached != null) return cached == "1";

        var isValid = await QueryDnsMxOrHostAsync(domain, cancellationToken);

        await _cache.SetStringAsync(
            cacheKey,
            isValid ? "1" : "0",
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(6) },
            cancellationToken);

        return isValid;
    }

    private async Task<bool> QueryDnsMxOrHostAsync(string domain, CancellationToken ct)
    {
        // Lightweight RFC 1035 UDP DNS MX query against resolver; falls back to DNS A/AAAA host resolution if UDP DNS blocked
        try
        {
            using var udp = new UdpClient();
            udp.Client.ReceiveTimeout = 2000;
            var queryPacket = BuildDnsMxQuery(domain);
            await udp.SendAsync(queryPacket, queryPacket.Length, "8.8.8.8", 53);

            var receiveTask = udp.ReceiveAsync(ct).AsTask();
            var completed = await Task.WhenAny(receiveTask, Task.Delay(2000, ct));
            if (completed == receiveTask)
            {
                var response = (await receiveTask).Buffer;
                if (response.Length >= 12)
                {
                    int rcode = response[3] & 0x0F;
                    int answerCount = (response[6] << 8) | response[7];
                    if (rcode == 0 && answerCount > 0)
                        return true;
                    if (rcode == 3) // NXDOMAIN
                        return false;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Direct MX UDP check fell back to host lookup for domain {Domain}", domain);
        }

        try
        {
            var entry = await Dns.GetHostEntryAsync(domain, ct);
            return entry.AddressList.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    private static byte[] BuildDnsMxQuery(string domain)
    {
        using var ms = new MemoryStream();
        // Header: ID, Flags (RD=1), QDCOUNT=1, ANCOUNT=0, NSCOUNT=0, ARCOUNT=0
        ms.Write(new byte[] { 0xAF, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 });
        foreach (var label in domain.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            var labelBytes = System.Text.Encoding.ASCII.GetBytes(label);
            ms.WriteByte((byte)labelBytes.Length);
            ms.Write(labelBytes);
        }
        ms.WriteByte(0x00); // root
        ms.Write(new byte[] { 0x00, 0x0F }); // QTYPE = MX (15)
        ms.Write(new byte[] { 0x00, 0x01 }); // QCLASS = IN (1)
        return ms.ToArray();
    }
}

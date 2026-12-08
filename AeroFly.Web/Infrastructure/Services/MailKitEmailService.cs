using System.Net;
using System.Text;
using AeroFly.Web.Application.Common;
using AeroFly.Web.Infrastructure.Security;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace AeroFly.Web.Infrastructure.Services;

public sealed class MailKitEmailService : IEmailService
{
    private readonly IConfiguration _config;
    private readonly ILogger<MailKitEmailService> _logger;

    public MailKitEmailService(IConfiguration config, ILogger<MailKitEmailService> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async Task SendConfirmationEmailAsync(string toEmail, string userName, string confirmLink)
    {
        var safeName = WebUtility.HtmlEncode(userName);
        var safeLink = WebUtility.HtmlEncode(confirmLink);

        var body = WrapEmailLayout(
            "Confirm Your Email",
            "#0d6efd",
            $"""
            <h2 style="color:#4da6ff; margin-top:0;">Hello, {safeName}</h2>
            <p style="color:#ccc; line-height:1.7;">Thank you for registering with AeroFly. Please confirm your email address to activate your account:</p>
            <div style="text-align:center; margin:32px 0;">
                <a href="{safeLink}" style="background:#0d6efd; color:#fff; padding:14px 36px; border-radius:8px; text-decoration:none; font-weight:bold;">Confirm Email</a>
            </div>
            <p style="color:#888; font-size:13px;">This verification link expires in 24 hours (UTC).</p>
            """);

        await SendAsync(toEmail, "Confirm Your Email - AeroFly", body);
    }

    public async Task SendOtpEmailAsync(string toEmail, string userName, string otpCode)
    {
        var safeName = WebUtility.HtmlEncode(userName);
        var safeOtp = WebUtility.HtmlEncode(otpCode);

        var body = WrapEmailLayout(
            "Verification Code",
            "#0d6efd",
            $"""
            <h2 style="color:#4da6ff; margin-top:0;">Hello, {safeName}</h2>
            <p style="color:#ccc; line-height:1.7;">Use the 6-digit verification code below to complete your account security verification:</p>
            <div style="background:#111827; border:2px solid #0d6efd; border-radius:10px; padding:22px; text-align:center; margin:24px 0;">
                <span style="font-size:38px; font-weight:bold; letter-spacing:8px; color:#4da6ff; font-family:monospace;">{safeOtp}</span>
            </div>
            <p style="color:#888; font-size:13px;">This code is valid for 10 minutes. Do not share it with anyone.</p>
            """);

        await SendAsync(toEmail, "Your OTP Verification Code - AeroFly", body);
    }

    public async Task SendResetPasswordEmailAsync(string toEmail, string userName, string resetLink)
    {
        var safeName = WebUtility.HtmlEncode(userName);
        var safeLink = WebUtility.HtmlEncode(resetLink);

        var body = WrapEmailLayout(
            "Reset Your Password",
            "#dc3545",
            $"""
            <h2 style="color:#ff6b6b; margin-top:0;">Reset Your Password</h2>
            <p style="color:#ccc; line-height:1.7;">Hello {safeName}, we received a request to reset your AeroFly password:</p>
            <div style="text-align:center; margin:32px 0;">
                <a href="{safeLink}" style="background:#dc3545; color:#fff; padding:14px 36px; border-radius:8px; text-decoration:none; font-weight:bold;">Reset Password</a>
            </div>
            <p style="color:#888; font-size:13px;">This link expires in 1 hour. If you did not request this, you may safely ignore this email.</p>
            """);

        await SendAsync(toEmail, "Reset Your Password - AeroFly", body);
    }

    public async Task SendBookingConfirmationEmailAsync(string toEmail, string userName, BookingConfirmationEmailModel booking)
    {
        var safeName = WebUtility.HtmlEncode(userName);
        var safePnr = WebUtility.HtmlEncode(booking.Pnr);
        var safeFlight = WebUtility.HtmlEncode(booking.FlightNumber);
        var safeRoute = WebUtility.HtmlEncode(booking.Route);
        var safeClass = WebUtility.HtmlEncode(booking.SeatClass);
        var safeCurrency = WebUtility.HtmlEncode(booking.Currency);

        var rows = new StringBuilder();
        foreach (var p in booking.Passengers)
        {
            rows.Append(
                $"""
                <tr>
                    <td style="padding:8px 12px; border-bottom:1px solid #333;">{WebUtility.HtmlEncode(p.FullName)}</td>
                    <td style="padding:8px 12px; border-bottom:1px solid #333;">{WebUtility.HtmlEncode(p.MaskedPassport)}</td>
                    <td style="padding:8px 12px; border-bottom:1px solid #333;">{WebUtility.HtmlEncode(p.SeatNumber)}</td>
                </tr>
                """);
        }

        var body = WrapEmailLayout(
            "Booking Confirmed",
            "#198754",
            $"""
            <h2 style="color:#75b798; margin-top:0;">Booking Confirmed, {safeName}</h2>
            <p style="color:#ccc;">PNR: <strong style="color:#fff; font-family:monospace;">{safePnr}</strong></p>
            <p style="color:#ccc;">Flight: <strong>{safeFlight}</strong> ({safeRoute})</p>
            <p style="color:#ccc;">Departure (UTC): {booking.DepartureTimeUtc:yyyy-MM-dd HH:mm} UTC | Arrival (UTC): {booking.ArrivalTimeUtc:yyyy-MM-dd HH:mm} UTC</p>
            <p style="color:#ccc;">Cabin: {safeClass} | Total: <strong>{booking.TotalPrice:N2} {safeCurrency}</strong></p>
            <table style="width:100%; border-collapse:collapse; margin-top:16px; color:#eee;">
                <thead>
                    <tr style="background:#1a1a3e;">
                        <th style="padding:8px 12px; text-align:left;">Passenger</th>
                        <th style="padding:8px 12px; text-align:left;">Passport</th>
                        <th style="padding:8px 12px; text-align:left;">Seat</th>
                    </tr>
                </thead>
                <tbody>{rows}</tbody>
            </table>
            """);

        await SendAsync(toEmail, $"Booking Confirmed ({safePnr}) - AeroFly", body);
    }

    public async Task SendPaymentReceiptEmailAsync(string toEmail, string userName, PaymentReceiptEmailModel receipt)
    {
        var safeName = WebUtility.HtmlEncode(userName);
        var safePnr = WebUtility.HtmlEncode(receipt.Pnr);
        var safeRef = WebUtility.HtmlEncode(receipt.TransactionRef);
        var safeCurrency = WebUtility.HtmlEncode(receipt.Currency);
        var safeMethod = WebUtility.HtmlEncode(receipt.PaymentMethod);

        var body = WrapEmailLayout(
            "Payment Receipt",
            "#0dcaf0",
            $"""
            <h2 style="color:#6edff6; margin-top:0;">Payment Receipt</h2>
            <p style="color:#ccc;">Hello {safeName}, we received your payment for booking <strong>{safePnr}</strong>.</p>
            <ul style="color:#ccc; line-height:1.8;">
                <li>Transaction Ref: <code>{safeRef}</code></li>
                <li>Amount Paid: <strong>{receipt.Amount:N2} {safeCurrency}</strong></li>
                <li>Method: {safeMethod}</li>
                <li>Paid At (UTC): {receipt.PaidAtUtc:yyyy-MM-dd HH:mm:ss} UTC</li>
            </ul>
            """);

        await SendAsync(toEmail, $"Payment Receipt ({safePnr}) - AeroFly", body);
    }

    private async Task SendAsync(string toEmail, string subject, string htmlBody)
    {
        var smtpHost = _config["EmailSettings:SmtpHost"];
        var smtpPort = int.TryParse(_config["EmailSettings:SmtpPort"], out var port) ? port : 587;
        var senderEmail = _config["EmailSettings:SenderEmail"];
        var senderPass = _config["EmailSettings:SenderPassword"];
        var senderName = _config["EmailSettings:SenderName"] ?? "AeroFly";

        if (string.IsNullOrWhiteSpace(smtpHost) || string.IsNullOrWhiteSpace(senderEmail))
        {
            _logger.LogWarning("SMTP settings not configured. Skipping email '{Subject}' to {MaskedEmail}",
                subject, PiiMasker.MaskEmail(toEmail));
            return;
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(senderName, senderEmail));
        message.To.Add(MailboxAddress.Parse(toEmail));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        using var client = new SmtpClient();
        await client.ConnectAsync(smtpHost, smtpPort, SecureSocketOptions.StartTlsWhenAvailable);
        if (!string.IsNullOrWhiteSpace(senderPass))
        {
            await client.AuthenticateAsync(senderEmail, senderPass);
        }
        await client.SendAsync(message);
        await client.DisconnectAsync(true);

        _logger.LogInformation("Email '{Subject}' dispatched to {MaskedEmail}", subject, PiiMasker.MaskEmail(toEmail));
    }

    private static string WrapEmailLayout(string heading, string accentHex, string innerHtml) =>
        $"""
        <div style="font-family:Arial,sans-serif; max-width:600px; margin:auto; background:#0a0a1a; color:#ffffff; border-radius:12px; overflow:hidden;">
            <div style="background:{accentHex}; padding:28px; text-align:center;">
                <h1 style="margin:0; font-size:24px; color:#fff;">AeroFly</h1>
                <p style="margin:6px 0 0; color:rgba(255,255,255,0.9);">{WebUtility.HtmlEncode(heading)}</p>
            </div>
            <div style="padding:32px;">{innerHtml}</div>
            <div style="background:#111; padding:16px; text-align:center; color:#777; font-size:12px;">
                &copy; {DateTime.UtcNow.Year} AeroFly. Automated notification.
            </div>
        </div>
        """;
}

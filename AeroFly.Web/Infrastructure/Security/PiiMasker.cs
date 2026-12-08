namespace AeroFly.Web.Infrastructure.Security;

public static class PiiMasker
{
    public static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return "***";
        var atIndex = email.IndexOf('@');
        if (atIndex <= 1) return "***@***";

        var local = email[..atIndex];
        var domain = email[(atIndex + 1)..];
        var visiblePrefix = local[..Math.Min(2, local.Length)];
        return $"{visiblePrefix}***@{domain}";
    }

    public static string MaskPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone) || phone.Length < 4) return "***";
        return $"***{phone[^4..]}";
    }

    public static string MaskPassport(string? passport)
    {
        if (string.IsNullOrWhiteSpace(passport) || passport.Length < 3) return "***";
        return $"***{passport[^3..]}";
    }
}

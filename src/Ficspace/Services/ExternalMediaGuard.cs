using System.Net;
using System.Net.Sockets;

namespace Ficspace.Services;

public static class ExternalMediaGuard
{
    public static bool TryValidateUrlSyntax(string? rawUrl, out Uri? uri, out string? error)
    {
        uri = null;
        error = null;

        if (string.IsNullOrWhiteSpace(rawUrl) || !Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var parsed))
        {
            error = "Некорректный URL.";
            return false;
        }

        if (parsed.Scheme != "https")
        {
            error = "Разрешены только https:// ссылки.";
            return false;
        }

        if (!string.IsNullOrEmpty(parsed.UserInfo))
        {
            error = "Ссылки с логином/паролем запрещены.";
            return false;
        }

        if (parsed.Port != 443 && !parsed.IsDefaultPort)
        {
            error = "Нестандартные порты запрещены (только 443).";
            return false;
        }

        if (string.IsNullOrWhiteSpace(parsed.Host)
            || parsed.HostNameType != UriHostNameType.Dns
            || IPAddress.TryParse(parsed.Host, out _)
            || !parsed.Host.Contains('.'))
        {
            error = "Для внешних ресурсов разрешено обращение только по доменному имени (без IP-адресов).";
            return false;
        }

        if (parsed.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || parsed.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || parsed.Host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase))
        {
            error = "Локальные домены запрещены.";
            return false;
        }

        uri = parsed;
        return true;
    }

    public static bool IsBlockedIp(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.None))
            return true;

        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();

        var bytes = ip.GetAddressBytes();
        if (ip.AddressFamily == AddressFamily.InterNetwork && bytes.Length == 4)
        {
            // 0.0.0.0/8, 10.0.0.0/8, 127.0.0.0/8
            if (bytes[0] is 0 or 10 or 127)
                return true;
            // 100.64.0.0/10 (CGNAT)
            if (bytes[0] == 100 && bytes[1] is >= 64 and <= 127)
                return true;
            // 169.254.0.0/16 (link-local / cloud metadata)
            if (bytes[0] == 169 && bytes[1] == 254)
                return true;
            // 172.16.0.0/12
            if (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                return true;
            // 192.168.0.0/16
            if (bytes[0] == 192 && bytes[1] == 168)
                return true;
            // Multicast / reserved 224.0.0.0/4+
            if (bytes[0] >= 224)
                return true;

            return false;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast)
                return true;
            // fc00::/7 (Unique Local Address)
            if ((bytes[0] & 0xFE) == 0xFC)
                return true;
        }

        return false;
    }

    public static async Task<(bool Ok, string? Error)> ValidateHostDnsAsync(string host, CancellationToken ct)
    {
        if (IPAddress.TryParse(host, out var directIp))
            return IsBlockedIp(directIp) ? (false, "IP-адрес заблокирован политикой SSRF.") : (true, null);

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(host, ct);
        }
        catch
        {
            return (false, "Не удалось разрешить доменное имя.");
        }

        if (addresses.Length == 0)
            return (false, "Домен не имеет IP-адресов.");

        foreach (var addr in addresses)
        {
            if (IsBlockedIp(addr))
                return (false, "Домен указывает на запрещённый (локальный/служебный) IP.");
        }

        return (true, null);
    }
}

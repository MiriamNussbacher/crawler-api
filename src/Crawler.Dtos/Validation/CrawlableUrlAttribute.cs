using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Sockets;

namespace Crawler.Dtos.Validation;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class CrawlableUrlAttribute : ValidationAttribute
{
    public const int MaxNormalizedLength = 2048;

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is not string text || string.IsNullOrWhiteSpace(text))
        {
            return ValidationResult.Success;
        }

        var error = GetError(text);

        return error is null ? ValidationResult.Success : new ValidationResult(error);
    }

    private static string? GetError(string text)
    {
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return "The Url field must be an absolute http or https URL.";
        }

        if (uri.UserInfo.Length > 0)
        {
            return "The Url field must not contain credentials.";
        }

        if (IsInternalHost(uri))
        {
            return "The Url field must point to a public host.";
        }

        if (uri.GetLeftPart(UriPartial.Query).Length > MaxNormalizedLength)
        {
            return $"The Url field must be at most {MaxNormalizedLength} characters once normalized.";
        }

        return null;
    }

    private static bool IsInternalHost(Uri uri)
    {
        if (uri.IsLoopback || uri.DnsSafeHost.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IPAddress.TryParse(uri.DnsSafeHost, out var address) && IsInternalAddress(address);
    }

    private static bool IsInternalAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6UniqueLocal;
        }

        var bytes = address.GetAddressBytes();

        return bytes[0] == 0
            || bytes[0] == 10
            || (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127)
            || (bytes[0] == 169 && bytes[1] == 254)
            || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
            || (bytes[0] == 192 && bytes[1] == 168);
    }
}

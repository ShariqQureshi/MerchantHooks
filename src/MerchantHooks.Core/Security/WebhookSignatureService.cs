using System.Security.Cryptography;
using System.Text;

namespace MerchantHooks.Core.Security;

/// <summary>
/// Generates and verifies HMAC-SHA256 webhook signatures with timestamp replay protection
/// using constant-time comparison to prevent timing side-channel attacks.
/// </summary>
public static class WebhookSignatureService
{
    public const string SignatureHeaderName = "X-PayFlow-Signature";
    public static readonly TimeSpan DefaultTolerance = TimeSpan.FromMinutes(5);

    public static string SignPayload(string payload, string secret, DateTimeOffset timestampUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);

        var unixSeconds = timestampUtc.ToUnixTimeSeconds();
        var signedContent = $"{unixSeconds}.{payload}";

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hashBytes = hmac.ComputeHash(Encoding.UTF8.GetBytes(signedContent));
        var hexDigest = Convert.ToHexString(hashBytes).ToLowerInvariant();

        return $"t={unixSeconds},v1={hexDigest}";
    }

    public static bool VerifySignature(
        string payload,
        string signatureHeader,
        string secret,
        DateTimeOffset nowUtc,
        TimeSpan? tolerance = null)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader) || string.IsNullOrWhiteSpace(secret))
            return false;

        if (!TryParseHeader(signatureHeader, out var timestampSeconds, out var providedHex))
            return false;

        var signedAt = DateTimeOffset.FromUnixTimeSeconds(timestampSeconds);
        var maxAge = tolerance ?? DefaultTolerance;
        if ((nowUtc - signedAt).Duration() > maxAge)
            return false;

        var expectedHeader = SignPayload(payload, secret, signedAt);
        TryParseHeader(expectedHeader, out _, out var expectedHex);

        var providedBytes = Encoding.UTF8.GetBytes(providedHex);
        var expectedBytes = Encoding.UTF8.GetBytes(expectedHex);
        return CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes);
    }

    private static bool TryParseHeader(string header, out long timestampSeconds, out string signatureHex)
    {
        timestampSeconds = 0;
        signatureHex = string.Empty;

        foreach (var part in header.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith("t=", StringComparison.Ordinal) && long.TryParse(part[2..], out var parsedTs))
                timestampSeconds = parsedTs;
            else if (part.StartsWith("v1=", StringComparison.Ordinal))
                signatureHex = part[3..].ToLowerInvariant();
        }

        return timestampSeconds > 0 && signatureHex.Length == 64;
    }
}

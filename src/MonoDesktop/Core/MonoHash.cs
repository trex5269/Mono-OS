using System;
using System.Security.Cryptography;
using System.Text;

namespace MonoDesktop.Core;

/// <summary>SHA-256 в hex — ключи кэша иконок/каталогов (чистая логика).</summary>
public static class MonoHash
{
    public static string Sha256Hex(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}

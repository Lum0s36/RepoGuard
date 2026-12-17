using System.Security.Cryptography;
using System.Text;

namespace RepoGuard.Core.Settings;

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public static class TokenProtector
{
    public static string Protect(string token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return "";
        }

        var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(data);
    }

    public static string Unprotect(string protectedToken)
    {
        if (string.IsNullOrEmpty(protectedToken))
        {
            return "";
        }

        try
        {
            var data = ProtectedData.Unprotect(Convert.FromBase64String(protectedToken), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(data);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return "";
        }
    }
}

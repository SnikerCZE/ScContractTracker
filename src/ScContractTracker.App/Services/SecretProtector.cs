using System.Security.Cryptography;
using System.Text;

namespace ScContractTracker.App.Services;

/// <summary>
/// Šifrování citlivých hodnot nastavení (passphrase telemetrie) přes Windows DPAPI pro aktuálního uživatele.
/// Zašifrovaný text jde rozšifrovat jen pod stejným účtem Windows na stejném počítači.
/// </summary>
public static class SecretProtector
{
    // Váže šifru na tuto aplikaci (není to tajemství).
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ScContractTracker.Telemetry.v1");

    public static string Protect(string? plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(data);
    }

    /// <summary>Prázdný text, když hodnota chybí nebo nejde rozšifrovat (jiný účet / počítač, poškozené nastavení).</summary>
    public static string Unprotect(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return "";
        try
        {
            var data = ProtectedData.Unprotect(Convert.FromBase64String(stored), Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(data);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return "";
        }
    }
}

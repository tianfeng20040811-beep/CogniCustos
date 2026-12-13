namespace CogniCustos.Core;

/// <summary>Design 39, Z2 (R1): encrypts and decrypts bytes for this computer's user; Windows hosts give it DPAPI.</summary>
public interface ISecretProtector
{
    byte[] Protect(byte[] plain);

    byte[] Unprotect(byte[] sealedBytes);
}

/// <summary>
/// Design 39, Z2 (R1): secrets on disk are "dpapi1:" plus Base64 of the protected bytes. The protector is set by the host at the very
/// start (the sample's Program.Main); with none, nothing can be sealed (R6).
/// </summary>
public static class SecretBox
{
    public const string Prefix = "dpapi1:";

    public static ISecretProtector? Protector { get; set; }

    /// <summary>Whether this text is a sealed value (it may still fail to open).</summary>
    public static bool IsSealed(string? text) => text is not null && text.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>The sealed form of a plain value; null when there is no protector or it failed (R6: the caller keeps it in memory only).</summary>
    public static string? Seal(string plain)
    {
        if (Protector is not { } p) return null;
        try
        {
            return Prefix + Convert.ToBase64String(p.Protect(System.Text.Encoding.UTF8.GetBytes(plain ?? string.Empty)));
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// The plain value of a stored one: a value without the prefix is plain already (R4); a sealed one that cannot be opened (another
    /// computer or account, damaged text, no protector) is null (R5), never an exception.
    /// </summary>
    public static string? Open(string? stored)
    {
        if (stored is null) return null;
        if (!IsSealed(stored)) return stored;
        if (Protector is not { } p) return null;
        try
        {
            return System.Text.Encoding.UTF8.GetString(p.Unprotect(Convert.FromBase64String(stored[Prefix.Length..])));
        }
        catch (Exception)
        {
            return null;
        }
    }
}

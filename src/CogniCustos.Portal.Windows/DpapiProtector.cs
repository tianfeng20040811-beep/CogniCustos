using System.Security.Cryptography;
using CogniCustos.Core;

namespace CogniCustos.Portal.Windows;

/// <summary>Design 39, Z2 (R2): DPAPI for the current Windows user, the same call the portal's cookie store has always made.</summary>
public sealed class DpapiProtector : ISecretProtector
{
    public byte[] Protect(byte[] plain) => ProtectedData.Protect(plain, optionalEntropy: null, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] sealedBytes) => ProtectedData.Unprotect(sealedBytes, optionalEntropy: null, DataProtectionScope.CurrentUser);
}

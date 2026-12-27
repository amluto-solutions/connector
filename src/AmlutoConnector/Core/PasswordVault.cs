using System.Security.Cryptography;
using System.Text;

namespace AmlutoConnector.Core;

/// <summary>Saved passwords, encrypted by Windows for the current user. One-time codes never come here.</summary>
public sealed class PasswordVault
{
    public sealed record Item(string Salt, string Data);
    readonly Dictionary<string, Item> _items = AppData.Load<Dictionary<string, Item>>("passwords.json");

    public bool Has(string profileId) => _items.ContainsKey(profileId);

    public void Save(string profileId, string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16), plain = Encoding.UTF8.GetBytes(password);
        byte[] data = ProtectedData.Protect(plain, salt, DataProtectionScope.CurrentUser);
        CryptographicOperations.ZeroMemory(plain);
        _items[profileId] = new(Convert.ToBase64String(salt), Convert.ToBase64String(data));
        AppData.Save("passwords.json", _items);
    }

    public string? Get(string profileId)
    {
        if (!_items.TryGetValue(profileId, out var item)) return null;
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                Convert.FromBase64String(item.Data), Convert.FromBase64String(item.Salt), DataProtectionScope.CurrentUser));
        }
        catch (Exception e) when (e is CryptographicException or FormatException) { Forget(profileId); return null; }
    }

    public void Forget(string profileId)
    {
        if (_items.Remove(profileId)) AppData.Save("passwords.json", _items);
    }
}

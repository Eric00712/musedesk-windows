using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace MuseDesk;

internal sealed record Account(Guid Id, string Alias, string Role = "", string Duty = "");

internal sealed class LocalStore
{
    internal static readonly string DefaultRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MuseDesk");
    private readonly string root;
    private readonly string index;

    internal LocalStore(string directory)
    {
        root = Path.GetFullPath(directory);
        EnsurePrivateDirectory(root);
        index = Path.Combine(root, "accounts.dat");
    }

    private static void EnsurePrivateDirectory(string path)
    {
        var dir = Directory.CreateDirectory(path);
        if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("资料目录不能使用链接。");
    }

    internal string Profile(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException(nameof(id));
        EnsurePrivateDirectory(root);
        string parent = Path.Combine(root, "Profiles");
        EnsurePrivateDirectory(parent);
        string path = Path.Combine(parent, id.ToString("N"));
        EnsurePrivateDirectory(path);
        return path;
    }

    internal async Task EraseProfileAsync(Guid id)
    {
        // WebView2 can hold file locks briefly after the control is closed.
        for (int i = 0; ; i++)
        {
            var path = Profile(id);
            try
            {
                Directory.Delete(path, recursive: true);
                return;
            }
            catch (IOException) when (i < 16) { await Task.Delay(250); }
        }
    }

    internal static bool ValidAlias(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 32 &&
        name.All(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format);

    private static void Validate(Account[] rows)
    {
        if (rows.Any(r => r == null || r.Id == Guid.Empty || !ValidAlias(r.Alias)
            || r.Role == null || r.Duty == null || r.Role.Length != 0 && !ValidAlias(r.Role)
            || r.Duty.Length > 2000 || r.Duty.Contains('\0'))
            || rows.DistinctBy(r => r.Id).Count() != rows.Length
            || rows.DistinctBy(r => r.Alias, StringComparer.OrdinalIgnoreCase).Count() != rows.Length)
            throw new InvalidDataException("账号清单无效。");
    }

    internal Account[] Load()
    {
        if (!File.Exists(index)) return [];
        byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(index), null, DataProtectionScope.CurrentUser);
        try
        {
            var rows = JsonSerializer.Deserialize<Account[]>(plain) ?? throw new InvalidDataException();
            Validate(rows);
            return rows;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    internal void Save(Account[] rows)
    {
        Validate(rows);
        EnsurePrivateDirectory(root);
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(rows);
        string temp = index + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser));
            File.Move(temp, index, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}

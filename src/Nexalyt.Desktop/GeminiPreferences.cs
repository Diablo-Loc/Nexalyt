using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Nexalyt.Desktop;

// Account-bound UI preferences only. No keys, conversations or benchmark data are placed in the repository.
internal static class GeminiPreferences
{
    internal sealed record Saved(string Key, string Model);
    private static readonly byte[] Entropy = "Nexalyt.Gemini.Settings/v1"u8.ToArray();
    private static readonly string DirectoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nexalyt.Preferences");
    private static Saved? _current;
    private static Saved Current => _current ??= Read(DirectoryPath) ?? new("", "gemini-3.5-flash-lite");
    internal static event Action? Changed;
    internal static bool HasKey => GamingGemini.IsApiKey(Current.Key);
    internal static string Key => Current.Key;
    internal static string Model => Current.Model;
    internal static IReadOnlyList<GeminiModelOption> Models { get; private set; } = [];
    internal static bool ModelsVerified => Models.Count > 0;

    internal static void Save(string key, string model)
    {
        Write(DirectoryPath, new(key, model));
        var keyChanged = !string.Equals(key, Current.Key, StringComparison.Ordinal);
        _current = new(key, model);
        if (keyChanged) { Models = []; }
        Changed?.Invoke();
    }

    internal static void SetModels(IReadOnlyList<GeminiModelOption> models)
    {
        Models = Array.AsReadOnly(models.ToArray());
        Changed?.Invoke();
    }

    internal static bool IsStorageFailure(Exception error) =>
        error is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException
            or CryptographicException or JsonException or ArgumentException or NotSupportedException;

    internal static Saved? Read(string directory)
    {
        try
        {
            var path = Path.Combine(directory, "gemini-v1.bin");
            CheckPath(path);
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length is <= 0 or > 4096) { return null; }
            var encrypted = new byte[(int)file.Length]; file.ReadExactly(encrypted);
            var bytes = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
            try
            {
                var value = JsonSerializer.Deserialize<Saved>(bytes);
                return value is { Key: not null, Model: not null } && GamingGemini.IsApiKey(value.Key) && GamingGemini.IsModelId(value.Model) ? value : null;
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        catch (Exception error) when (IsStorageFailure(error) || error is InvalidOperationException) { return null; }
    }

    internal static void Write(string directory, Saved value)
    {
        if (!GamingGemini.IsApiKey(value.Key) || !GamingGemini.IsModelId(value.Model)) { throw new ArgumentException("Key hoặc model chưa hợp lệ."); }
        CheckPath(directory); Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "gemini-v1.bin"); CheckPath(path);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value);
        byte[] encrypted;
        try { encrypted = ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
        if (encrypted.Length > 4096) { throw new InvalidDataException("Cấu hình vượt giới hạn."); }
        var pending = Path.Combine(directory, "gemini-" + Guid.NewGuid().ToString("N") + ".pending");
        using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        { file.Write(encrypted); file.Flush(true); }
        CheckPath(path); CheckPath(directory);
        File.Move(pending, path, overwrite: true);
    }

    private static void CheckPath(string path)
    {
        if (!Path.IsPathFullyQualified(path)) { throw new IOException("Đường dẫn cấu hình phải tuyệt đối."); }
        for (var entry = Path.GetFullPath(path); !string.IsNullOrEmpty(entry); entry = Path.GetDirectoryName(entry))
        {
            try { if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0) { throw new IOException("Đường dẫn cấu hình bị chuyển hướng."); } }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }
}

internal sealed record GeminiModelOption(string Id, string Name);

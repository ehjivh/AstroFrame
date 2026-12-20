using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Windows.Security.Credentials;

namespace AstroFrame.App.Services;

/// <summary>
/// SwitchBot トークン／シークレットと Google カレンダー非公開 iCal URL を保存・取得する。
/// MSIX パッケージ実行時は Windows の PasswordVault を優先し、非パッケージ実行時や
/// PasswordVault 利用不可時は DPAPI（CurrentUser スコープ）で暗号化したファイルへ保存する。
/// リポジトリには一切含めない。
/// </summary>
public sealed class SecretVaultService
{
    private const string SwitchBotResource = "AstroFrame.SwitchBot";
    private const string SwitchBotTokenUser = "token";
    private const string SwitchBotSecretUser = "secret";
    private const string CalendarResource = "AstroFrame.GoogleCalendar";
    private const string DpapiFileName = "secrets.dpapi";

    private static readonly object DpapiLock = new();
    private static readonly byte[] DpapiEntropy = Encoding.UTF8.GetBytes("AstroFrame.Windows.SecretVault.v1");

    public static SecretVaultService Instance { get; } = new();

    private SecretVaultService() { }

    public (string? Token, string? Secret) GetSwitchBotCredentials() =>
        (Retrieve(SwitchBotResource, SwitchBotTokenUser), Retrieve(SwitchBotResource, SwitchBotSecretUser));

    public bool SaveSwitchBotCredentials(string token, string secret) =>
        Store(SwitchBotResource, SwitchBotTokenUser, token)
        && Store(SwitchBotResource, SwitchBotSecretUser, secret);

    public string? GetCalendarUrl(string key) => Retrieve(CalendarResource, key);

    public bool SaveCalendarUrl(string key, string url) => Store(CalendarResource, key, url);

    public void RemoveCalendarUrl(string key) => Remove(CalendarResource, key);

    private static string? Retrieve(string resource, string userName)
    {
        if (string.IsNullOrWhiteSpace(userName)) return null;

        if (AppRuntimeEnvironment.IsPackaged)
        {
            if (TryRetrievePasswordVault(resource, userName, out string? vaultValue))
            {
                return vaultValue;
            }
        }

        return RetrieveDpapi(resource, userName);
    }

    private static bool Store(string resource, string userName, string secret)
    {
        if (string.IsNullOrWhiteSpace(userName)) return false;

        if (AppRuntimeEnvironment.IsPackaged)
        {
            if (TryStorePasswordVault(resource, userName, secret))
            {
                return true;
            }
        }

        return StoreDpapi(resource, userName, secret);
    }

    private static void Remove(string resource, string userName)
    {
        if (string.IsNullOrWhiteSpace(userName)) return;

        if (AppRuntimeEnvironment.IsPackaged)
        {
            TryRemovePasswordVault(resource, userName);
        }

        RemoveDpapi(resource, userName);
    }

    private static bool TryRetrievePasswordVault(string resource, string userName, out string? value)
    {
        value = null;
        try
        {
            var vault = new PasswordVault();
            var cred = vault.Retrieve(resource, userName);
            cred.RetrievePassword();
            value = cred.Password;
            return true;
        }
        catch
        {
            // 未登録または PasswordVault 利用不可時は DPAPI 側を確認する
            return false;
        }
    }

    private static bool TryStorePasswordVault(string resource, string userName, string secret)
    {
        try
        {
            var vault = new PasswordVault();
            TryRemovePasswordVault(resource, userName);
            if (!string.IsNullOrEmpty(secret))
            {
                vault.Add(new PasswordCredential(resource, userName, secret));
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void TryRemovePasswordVault(string resource, string userName)
    {
        try
        {
            var vault = new PasswordVault();
            var existing = vault.Retrieve(resource, userName);
            vault.Remove(existing);
        }
        catch
        {
            // 未登録時は何もしない
        }
    }

    private static string MakeKey(string resource, string userName) => $"{resource}\u001f{userName}";

    private static string? RetrieveDpapi(string resource, string userName)
    {
        lock (DpapiLock)
        {
            var map = LoadDpapiMap();
            return map.TryGetValue(MakeKey(resource, userName), out string? value) ? value : null;
        }
    }

    private static bool StoreDpapi(string resource, string userName, string secret)
    {
        lock (DpapiLock)
        {
            var map = LoadDpapiMap();
            string key = MakeKey(resource, userName);
            if (string.IsNullOrEmpty(secret))
            {
                if (!map.Remove(key))
                {
                    return true;
                }
            }
            else
            {
                map[key] = secret;
            }
            return SaveDpapiMap(map);
        }
    }

    private static void RemoveDpapi(string resource, string userName)
    {
        lock (DpapiLock)
        {
            string path = StorageService.Instance.GetPath(DpapiFileName);
            if (!File.Exists(path)) return;

            var map = LoadDpapiMap();
            if (map.Remove(MakeKey(resource, userName)))
            {
                SaveDpapiMap(map);
            }
        }
    }

    private static Dictionary<string, string> LoadDpapiMap()
    {
        string path = StorageService.Instance.GetPath(DpapiFileName);
        if (!File.Exists(path))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        byte[]? plainBytes = null;
        try
        {
            byte[] encryptedBytes = File.ReadAllBytes(path);
            if (encryptedBytes.Length == 0)
            {
                return new Dictionary<string, string>(StringComparer.Ordinal);
            }

            plainBytes = ProtectedData.Unprotect(encryptedBytes, DpapiEntropy, DataProtectionScope.CurrentUser);
            var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(plainBytes);
            return parsed is not null
                ? new Dictionary<string, string>(parsed, StringComparer.Ordinal)
                : new Dictionary<string, string>(StringComparer.Ordinal);
        }
        catch (Exception ex)
        {
            StorageService.Instance.AppendLog($"[認証情報読込エラー] DPAPI復号に失敗しました（{ex.GetType().Name}）");
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
        finally
        {
            if (plainBytes is not null)
            {
                CryptographicOperations.ZeroMemory(plainBytes);
            }
        }
    }

    private static bool SaveDpapiMap(Dictionary<string, string> map)
    {
        string path = StorageService.Instance.GetPath(DpapiFileName);
        if (map.Count == 0)
        {
            StorageService.Instance.DeleteFile(DpapiFileName);
            return true;
        }

        byte[]? plainBytes = null;
        string? tmpPath = null;
        try
        {
            Directory.CreateDirectory(StorageService.Instance.DataDirectory);
            plainBytes = JsonSerializer.SerializeToUtf8Bytes(map);
            byte[] encryptedBytes = ProtectedData.Protect(plainBytes, DpapiEntropy, DataProtectionScope.CurrentUser);

            tmpPath = $"{path}.{Guid.NewGuid():N}.tmp";
            File.WriteAllBytes(tmpPath, encryptedBytes);
            File.Move(tmpPath, path, overwrite: true);
            tmpPath = null;
            return true;
        }
        catch (Exception ex)
        {
            StorageService.Instance.AppendLog($"[認証情報保存エラー] DPAPI暗号化保存に失敗しました（{ex.GetType().Name}）");
            return false;
        }
        finally
        {
            if (plainBytes is not null)
            {
                CryptographicOperations.ZeroMemory(plainBytes);
            }
            if (tmpPath is not null)
            {
                try
                {
                    if (File.Exists(tmpPath))
                    {
                        File.Delete(tmpPath);
                    }
                }
                catch
                {
                    // 一時ファイル削除失敗は無視する
                }
            }
        }
    }
}

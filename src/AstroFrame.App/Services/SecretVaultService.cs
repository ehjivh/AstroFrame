using Windows.Security.Credentials;

namespace AstroFrame.App.Services;

/// <summary>
/// SwitchBot トークン／シークレットと Google カレンダー非公開 iCal URL を
/// Windows の PasswordVault に保存・取得する。リポジトリには一切含めない。
/// </summary>
public sealed class SecretVaultService
{
    private const string SwitchBotResource = "AstroFrame.SwitchBot";
    private const string SwitchBotTokenUser = "token";
    private const string SwitchBotSecretUser = "secret";
    private const string CalendarResource = "AstroFrame.GoogleCalendar";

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
        try
        {
            var vault = new PasswordVault();
            var cred = vault.Retrieve(resource, userName);
            cred.RetrievePassword();
            return cred.Password;
        }
        catch
        {
            return null;
        }
    }

    private static bool Store(string resource, string userName, string secret)
    {
        if (string.IsNullOrWhiteSpace(userName)) return false;
        try
        {
            var vault = new PasswordVault();
            Remove(resource, userName);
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

    private static void Remove(string resource, string userName)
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
}

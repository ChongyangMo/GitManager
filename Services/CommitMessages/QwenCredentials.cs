using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;

namespace GitManager.Services.CommitMessages;

public static class QwenCredentials
{
    private static string Target(QwenOptions options) => "GitManager/Qwen/" +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(options.Endpoint().AbsoluteUri)));

    public static string? Read(QwenOptions options)
    {
        try { return WindowsCredentialStore.Read(Target(options)); }
        catch (Win32Exception ex) { throw new InvalidOperationException("读取千问密钥失败，请检查 Windows 凭据管理器。", ex); }
    }

    public static void Save(QwenOptions options, string apiKey)
    {
        apiKey = apiKey.Trim();
        if (apiKey.Length == 0 || apiKey.Any(char.IsWhiteSpace) || apiKey.Length > 1200)
            throw new InvalidOperationException("请填写有效的千问 API Key。");
        try { WindowsCredentialStore.Save(Target(options), "api-key", apiKey); }
        catch (Win32Exception ex) { throw new InvalidOperationException("保存千问密钥失败，请检查 Windows 凭据管理器。", ex); }
    }
}

using System.Diagnostics;
using System.IO;
using System.Text.Json;
using GitManager.Services.CommitMessages.Usage;

namespace GitManager.Services.CommitMessages;

public sealed record AntigravityReply(string Message, QwenCostEstimate Cost);

// 通过本机 Antigravity CLI (agy) 轻量模型总结，复用本机 Antigravity 登录账号，无需单独 API Key。
public static class AntigravityClient
{
    public static string? FindExecutable(AntigravityOptions options) => AntigravityProcess.FindExecutable(options);

    public static async Task<bool> IsLoggedInAsync(string executable, CancellationToken token)
    {
        try
        {
            var reply = await AntigravityProcess.RunAsync(executable, ["usage"], Path.GetTempPath(), null, 15, token);
            string combined = reply.Output + "\n" + reply.Error;
            if (reply.ExitCode != 0) return false;
            if (combined.Contains("authentication required", StringComparison.OrdinalIgnoreCase)
                || combined.Contains("not logged in", StringComparison.OrdinalIgnoreCase))
                return false;
            return !string.IsNullOrWhiteSpace(reply.Output);
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception) { return false; }
    }

    public static async Task<AntigravityReply> GenerateAsync(AntigravityOptions options, string executable, string content,
        CancellationToken token, QwenUsageStore? usageStore = null, string? systemPrompt = null)
    {
        options.Validate();
        string id = Guid.NewGuid().ToString("N"), outcome = "失败";
        string directory = Path.Combine(Path.GetTempPath(), "GitManagerAntigravity", id);
        var startedAt = DateTimeOffset.Now;
        var timer = Stopwatch.StartNew();
        int? input = null, cached = null, output = null;
        var cost = new QwenCostEstimate(0m, 0m, "使用本机 Antigravity 登录账号的额度，不产生千问费用");
        try
        {
            Directory.CreateDirectory(directory);
            string prompt = (systemPrompt ?? QwenPrompt.System)
                + "\n\n不要调用任何工具，也不要读取任何本地文件，只根据下方提供的内容直接输出最终中文结果。\n\n"
                + content;
            string stdinLine = JsonSerializer.Serialize(new { @event = "user", message = new { content = prompt } }) + "\n";

            string[] arguments =
            [
                "--model", options.Model.Trim(),
                "--disable-slash-commands",
                "--input-format", "stream-json",
                "--output-format", "stream-json",
                "--print-timeout", options.TimeoutSeconds + "s"
            ];

            var reply = await AntigravityProcess.RunAsync(executable, arguments, directory, stdinLine, options.TimeoutSeconds + 15, token);

            string message = "";
            string? errorDetail = null;
            bool succeeded = false;
            foreach (string rawLine in reply.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!rawLine.StartsWith('{')) continue;
                using var doc = JsonDocument.Parse(rawLine);
                var root = doc.RootElement;
                if (!root.TryGetProperty("event", out var eventProp) || eventProp.GetString() != "result") continue;
                if (!root.TryGetProperty("result", out var resultObj) || resultObj.ValueKind != JsonValueKind.Object) continue;

                string? status = resultObj.TryGetProperty("status", out var statusProp) ? statusProp.GetString() : null;
                if (resultObj.TryGetProperty("error", out var errProp) && errProp.ValueKind == JsonValueKind.String)
                    errorDetail = errProp.GetString();
                if (resultObj.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
                {
                    input = Count(usage, "input_tokens");
                    cached = Count(usage, "cache_read_tokens");
                    output = Count(usage, "output_tokens");
                }
                if (resultObj.TryGetProperty("response", out var respProp) && respProp.ValueKind == JsonValueKind.String)
                    message = respProp.GetString()!.Trim();
                succeeded = string.Equals(status, "SUCCESS", StringComparison.OrdinalIgnoreCase);
            }

            if (reply.ExitCode != 0 || !succeeded)
            {
                string detail = !string.IsNullOrWhiteSpace(errorDetail) ? errorDetail! : reply.Error.Trim();
                AppLog.Write("Antigravity 调用失败，退出码：" + reply.ExitCode + "，错误：" + AppLog.Clean(detail));
                throw new InvalidOperationException("Antigravity 调用失败" + (string.IsNullOrWhiteSpace(detail) ? "，请检查登录状态、模型名称或账号额度。" : "：" + AppLog.Clean(detail).Split('\n')[0]));
            }
            if (message.Length == 0 || message.Contains('\0'))
                throw new InvalidOperationException("Antigravity 返回的总结为空或无效。");

            outcome = "成功";
            AppLog.Write($"Antigravity 调用用量：模型 {options.Model.Trim()}，输入 {Display(input)}，缓存 {Display(cached)}，输出 {Display(output)} 个令牌，耗时 {timer.ElapsedMilliseconds} 毫秒，调用编号 {id}");
            return new(message, cost);
        }
        catch (TimeoutException) { outcome = "超时"; throw; }
        catch (OperationCanceledException) { outcome = "已取消"; throw; }
        catch (JsonException) { throw new InvalidOperationException("Antigravity 返回了无法识别的结果。"); }
        catch (IOException) { throw new InvalidOperationException("Antigravity 总结文件读写失败。"); }
        finally
        {
            (usageStore ?? QwenUsageStore.Default).TrySave(new QwenUsageEntry
            {
                Id = id,
                Time = startedAt,
                Provider = QwenUsageEntry.AntigravityProvider,
                Model = options.Model.Trim(),
                Result = outcome,
                Milliseconds = timer.ElapsedMilliseconds,
                InputTokens = input,
                CachedTokens = cached,
                OutputTokens = output,
                Cost = cost
            });
            try { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Write("清理 Antigravity 总结临时目录失败", ex); }
        }
    }

    private static int? Count(JsonElement body, string name) => body.TryGetProperty(name, out var number)
        && number.TryGetInt32(out int count) && count >= 0 ? count : null;

    private static string Display(int? count) => count?.ToString() ?? "未返回";
}

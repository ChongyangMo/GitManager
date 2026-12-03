namespace GitManager.Services.CommitMessages;

public sealed class AntigravityOptions
{
    public bool Enabled { get; set; } = true;
    public string ExecutablePath { get; set; } = "";
    public string Model { get; set; } = "gemini-4-hydrogen-low";
    public int TimeoutSeconds { get; set; } = 90;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Model) || Model.Any(char.IsControl) || TimeoutSeconds is < 10 or > 600)
            throw new InvalidOperationException("Antigravity 配置中的模型名称或超时设置无效。");
    }
}

namespace AiUsageBar.Core;

/// <summary>所有讀寫位置都由家目錄推得，測試可換成暫存目錄。</summary>
public sealed record AppPaths(string Home)
{
    public static AppPaths Default { get; } = new(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    string Data => Path.Combine(Home, ".ai-usage-bar");
    public string Settings => Path.Combine(Data, "settings.json");
    public string QuotaCache => Path.Combine(Data, "quota.json");
    public string ProjectMap => Path.Combine(Data, "projects.json");
    public string ClaudeQuota => Path.Combine(Data, "claude");
    public string Update => Path.Combine(Data, "update");

    public string ClaudeLogs => Path.Combine(Home, ".claude", "projects");
    public string CodexLogs => Path.Combine(Home, ".codex", "sessions");
    public string AntigravityDatabase => Path.Combine(Home, ".gemini", "antigravity-cli", "conversation_summaries.db");
}

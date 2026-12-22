using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;

namespace AiUsageBar.App;

/// <summary>開機啟動設定實際存放的地方。</summary>
public interface IStartupStore
{
    string? Read();
    void Write(string content);
    void Delete();
}

public sealed class StartupRegistration(IStartupStore store, string executable, bool macOS)
{
    readonly string _content = macOS
        ? $"""
           <?xml version="1.0" encoding="UTF-8"?>
           <plist version="1.0"><dict>
             <key>Label</key><string>local.ai-usage-bar</string>
             <key>ProgramArguments</key><array><string>{SecurityElement.Escape(executable)}</string></array>
             <key>RunAtLoad</key><true/>
           </dict></plist>
           """
        : $"\"{executable}\"";

    public static StartupRegistration CreateDefault(string home) => new(
        OperatingSystem.IsWindows() ? new RunKeyStore() : new FileStore(Path.Combine(home, "Library", "LaunchAgents", "local.ai-usage-bar.plist")),
        Environment.ProcessPath!, !OperatingSystem.IsWindows());

    /// <summary>程式搬過位置時舊設定已無效，視為未啟用。</summary>
    public bool IsEnabled => store.Read() == _content;

    /// <summary>系統裡有這個程式的設定，不論指向哪個位置。</summary>
    public bool HasEntry => store.Read() is not null;

    public void Set(bool enabled)
    {
        if (enabled) store.Write(_content);
        else store.Delete();
    }

    [SupportedOSPlatform("windows")]
    sealed class RunKeyStore : IStartupStore
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "AiUsageBar";

        public string? Read()
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return key?.GetValue(Name) as string;
        }

        public void Write(string content)
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            key.SetValue(Name, content);
        }

        public void Delete()
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key, true);
            key?.DeleteValue(Name, false);
        }
    }

    sealed class FileStore(string path) : IStartupStore
    {
        public string? Read() => File.Exists(path) ? File.ReadAllText(path) : null;

        public void Write(string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        public void Delete() => File.Delete(path);
    }
}

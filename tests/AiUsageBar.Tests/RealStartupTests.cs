using AiUsageBar.App;

namespace AiUsageBar.Tests;

/// <summary>對真實系統開關一次「開機時啟動」並還原；設 AIUSAGEBAR_REAL=1 才跑。原本已有設定就略過，不覆寫。</summary>
public class RealStartupTests
{
    [Fact]
    public void 開關一次後還原()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("AIUSAGEBAR_REAL") == "1", "未設 AIUSAGEBAR_REAL=1");
        var startup = StartupRegistration.CreateDefault(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        Assert.SkipWhen(startup.HasEntry, "已有開機啟動設定");
        try
        {
            startup.Set(true);
            Assert.True(startup.IsEnabled);
        }
        finally { startup.Set(false); }
        Assert.False(startup.HasEntry);
    }
}

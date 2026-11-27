using CodexProfiles;
using System.Text.Json;
if (args.FirstOrDefault() == "app-server") { RunFakeUsageServer(); return; }
if(args.Contains("--child")){Thread.Sleep(60000);return;}
var root=Path.Combine(Path.GetTempPath(),"CodexProfilesTests-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var parent=Path.Combine(root,"profiles");Directory.CreateDirectory(parent);
var a=Guid.NewGuid().ToString("N");var b=Guid.NewGuid().ToString("N");
Directory.CreateDirectory(Path.Combine(parent,a,"app-data"));File.WriteAllText(Path.Combine(parent,a,"app-data","cookie"),"fake-session");
Directory.CreateDirectory(Path.Combine(parent,b));File.WriteAllText(Path.Combine(parent,b,"sentinel"),"keep");
foreach(var bad in new[]{"..","../outside","","invalid"}){try{ProfileStorage.Delete(parent,bad);throw new Exception("Invalid ID accepted");}catch(IOException){}}
var locked=Path.Combine(parent,a,"lock");
using(var handle=new FileStream(locked,FileMode.Create,FileAccess.ReadWrite,FileShare.None)){
 try{ProfileStorage.Delete(parent,a);throw new Exception("Locked file unexpectedly deleted");}catch(IOException){}
}
ProfileStorage.Delete(parent,a);
if(Directory.Exists(Path.Combine(parent,a))||!File.Exists(Path.Combine(parent,b,"sentinel")))throw new Exception("Deletion boundary failure");
ProfileStorage.Delete(parent,a);
Console.WriteLine("PASS: invalid IDs rejected, locked files fail, nested data removed, sibling preserved, missing directory tolerated.");
// Only generated test files exist here.
if(Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.GetTempPath()),StringComparison.OrdinalIgnoreCase))Directory.Delete(root,true);
var data=Path.Combine(Path.GetTempPath(),"Fake Profile","app-data");
string Cmd(string path)=>"ChatGPT.exe --user-data-dir=\""+path+"\"";
if(!ProfileProcesses.Matches(Cmd(data),data))throw new Exception("Exact quoted profile not matched");
if(ProfileProcesses.Matches(Cmd(data+"-other"),data))throw new Exception("Prefix false positive");
if(ProfileProcesses.Matches("ChatGPT.exe --title=\""+data+"\"",data))throw new Exception("Unrelated argument matched");
if(ProfileProcesses.Matches("ChatGPT.exe",data))throw new Exception("Default app matched");
var fake=new List<ProcessRow>{
 new(101,1,Cmd(data),"2026-10-28T00:00:00Z"),
 new(102,101,"codex.exe app-server","2026-10-28T00:00:00Z"),
 new(103,1,"ChatGPT.exe","2026-10-28T00:00:00Z"),
 new(104,103,"codex.exe app-server","2026-10-28T00:00:00Z")};
var owned=ProfileProcesses.Owned(fake,data);
if(owned.Count!=2||owned.Any(x=>x.ProcessId==103||x.ProcessId==104))throw new Exception("Process ownership crossed profile boundary");
Console.WriteLine("PASS: exact user-data path, spaced paths, unrelated arguments, default app exclusion, backend descendants.");

if(args.Contains("--process-integration")){
 var fakePath=Path.Combine(Path.GetTempPath(),"CodexProfileProcessTest-"+Guid.NewGuid().ToString("N"),"Dữ liệu • giả");
 var start=new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};
 start.ArgumentList.Add("--child");start.ArgumentList.Add("--user-data-dir="+fakePath);
 using var child=System.Diagnostics.Process.Start(start)!;
 try{
 await Task.Delay(500);
 var snap=await ProfileProcesses.Snapshot(); if(!ProfileProcesses.Owned(snap,fakePath).Any(p=>p.ProcessId==child.Id))throw new Exception("Fake child not detected");
await ProfileProcesses.Stop(fakePath);
 child.Refresh();if(!child.HasExited)throw new Exception("Fake child not stopped");
 Console.WriteLine("PASS: live Windows snapshot detects and stops only generated fake profile process.");
 }finally{if(!child.HasExited)child.Kill();}
}




AppLanguage.Code="en";
if(AppLanguage.T("● Đã dừng")!="● Stopped")throw new Exception("English state translation failed");
if(AppLanguage.T("● Đang chạy · 3 tiến trình")!="● Running · 3 processes")throw new Exception("Count translation failed");
AppLanguage.Code="vi";
if(AppLanguage.T("● Đã dừng")!="● Đã dừng")throw new Exception("Vietnamese state translation failed");
AppLanguage.Code="en";
Console.WriteLine("PASS: English/Vietnamese labels and running process counts.");

var legacyProfile = JsonSerializer.Deserialize<Profile>($$"""{"Id":"{{a}}","Name":"Old name"}""")!;
if (legacyProfile.Id != a || legacyProfile.Name != "Old name" || legacyProfile.IsPinned || legacyProfile.HasProject)
    throw new Exception("A saved profile without project settings did not load with legacy defaults.");
legacyProfile.State = "● Đã dừng";
var projectPath = Path.Combine(Path.GetTempPath(), "Dự án có dấu");
legacyProfile.ApplyDetails(new(a, "New name", true, "Dự án", projectPath));
var profileJson = JsonSerializer.Serialize(legacyProfile);
var restoredProfile = JsonSerializer.Deserialize<Profile>(profileJson)!;
if (restoredProfile.Id != a || restoredProfile.Name != "New name" || !restoredProfile.IsPinned ||
    restoredProfile.ProjectDisplay != "Dự án" || restoredProfile.ProjectFolder != projectPath ||
    legacyProfile.StatusKind != "Stopped" || profileJson.Contains(nameof(Profile.StatusKind), StringComparison.Ordinal))
    throw new Exception("Profile edits did not preserve profile identity or metadata.");
Console.WriteLine("PASS: legacy profiles load and edited profile details persist without changing identity.");

using var usage = JsonDocument.Parse("""
    {
      "rateLimits": { "limitId": "other", "primary": { "usedPercent": 0 } },
      "rateLimitsByLimitId": {
        "codex": {
          "primary": { "usedPercent": 25, "windowDurationMins": 300, "resetsAt": 1730947200 },
          "secondary": { "usedPercent": 100, "windowDurationMins": 10080 }
        }
      },
      "rateLimitResetCredits": { "availableCount": 0 }
    }
    """);
var quotas = CodexUsage.ParseLimits(usage.RootElement, "a•••@example.com", "plus");
if (quotas.Status != UsageStatus.Ready || quotas.Primary is not { Remaining: 75, Minutes: 300 } ||
    quotas.Primary.ResetsAt?.ToUnixTimeSeconds() != 1730947200 || quotas.Secondary is not { Remaining: 0 } ||
    quotas.ResetCredits != 0) throw new Exception("Codex usage windows were not decoded correctly");

using var legacyUsage = JsonDocument.Parse("""
    { "rateLimits": { "primary": { "usedPercent": 19.5, "windowDurationMins": 60 }, "secondary": null } }
    """);
var legacyQuotas = CodexUsage.ParseLimits(legacyUsage.RootElement, null, null);
if (legacyQuotas.Primary is not { Remaining: 80.5, Minutes: 60, ResetsAt: null } ||
    legacyQuotas.Secondary is not null || legacyQuotas.ResetCredits is not null || legacyQuotas.Windows.Count() != 1)
    throw new Exception("Unavailable usage fields must remain distinct from zero");

foreach (var weeklySlot in new[] { "primary", "secondary" })
{
    using var weeklyOnly = JsonDocument.Parse($$"""
        { "rateLimits": { "{{weeklySlot}}": { "usedPercent": 100, "windowDurationMins": 10080 } } }
        """);
    var weeklyQuota = CodexUsage.ParseLimits(weeklyOnly.RootElement, null, null);
    if (weeklyQuota.Status != UsageStatus.Ready || weeklyQuota.Windows.Single() is not { Remaining: 0, Minutes: 10080 })
        throw new Exception($"A weekly-only account lost its {weeklySlot} quota");
}

using var otherUsage = JsonDocument.Parse("""
    { "rateLimits": { "limitId": "other", "primary": { "usedPercent": 0 } } }
    """);
if (CodexUsage.ParseLimits(otherUsage.RootElement, null, null).Status != UsageStatus.Unavailable)
    throw new Exception("An unrelated limit bucket was attributed to Codex");
Console.WriteLine("PASS: Codex quotas, weekly-only and hourly-only windows, reset timestamps and missing data.");

var recommendationTime = DateTimeOffset.UnixEpoch.AddDays(1);
var high = new QuotaWindow(95, 300, recommendationTime.AddHours(1));
var weekly = new QuotaWindow(61, 10080, recommendationTime.AddDays(1));
var recommendation = new UsageResult(UsageStatus.Ready, Primary: high, Secondary: weekly);
if (recommendation.RecommendationScore(UsageStatus.Ready, recommendationTime, recommendationTime) != 61 ||
    legacyQuotas.RecommendationScore(UsageStatus.Ready, recommendationTime, recommendationTime) != 80.5 ||
    recommendation.RecommendationScore(UsageStatus.Ready, recommendationTime.AddMinutes(-5), recommendationTime) is not null ||
    recommendation.RecommendationScore(UsageStatus.TimedOut, recommendationTime, recommendationTime) is not null ||
    (recommendation with { Secondary = weekly with { Remaining = 20 } })
        .RecommendationScore(UsageStatus.Ready, recommendationTime, recommendationTime) is not null ||
    (recommendation with { Secondary = weekly with { ResetsAt = recommendationTime } })
        .RecommendationScore(UsageStatus.Ready, recommendationTime, recommendationTime) is not null ||
    new UsageResult(UsageStatus.Ready).RecommendationScore(UsageStatus.Ready, recommendationTime, recommendationTime) is not null)
    throw new Exception("Quota recommendations must use the most limited fresh window and exclude low or unavailable data.");
Console.WriteLine("PASS: recommendations rank the lowest reported quota and exclude low, expired, stale, or failed readings.");

if (args.Contains("--process-integration"))
{
    var fixture = Directory.CreateTempSubdirectory("CodexUsageTests-");
    try
    {
        foreach (var (alias, expected) in new[] { ("alpha", 75d), ("bravo", 5d) })
        {
            var home = fixture.CreateSubdirectory(alias).FullName;
            File.WriteAllText(Path.Combine(home, "auth.json"), "{}");
            var result = await CodexUsage.ReadAsync(Environment.ProcessPath!, home, CancellationToken.None);
            if (result.Status != UsageStatus.Ready || result.Primary?.Remaining != expected ||
                result.Email != $"{alias[0]}•••@example.com")
                throw new Exception("Stdio usage request did not use the selected profile's home");
        }
        var legacyHome = fixture.CreateSubdirectory("legacy").FullName;
        File.WriteAllText(Path.Combine(legacyHome, "auth.json"), "{}");
        var legacy = await CodexUsage.ReadAsync(Environment.ProcessPath!, legacyHome, CancellationToken.None);
        if (legacy.Status != UsageStatus.ClientUnavailable)
            throw new Exception("An unsupported quota method was reported as a connection failure");
        Console.WriteLine("PASS: App Server stdio handshake, account scoping and email masking with two fake profiles.");
        Console.WriteLine("PASS: App Server method-not-found reports an incompatible Codex client.");
    }
    finally
    {
        if (fixture.Parent!.FullName.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())),
                StringComparison.OrdinalIgnoreCase)) fixture.Delete(recursive: true);
    }
}

static void RunFakeUsageServer()
{
    var home = Environment.GetEnvironmentVariable("CODEX_HOME");
    var alias = Path.GetFileName(home);
    if (alias is not ("alpha" or "bravo" or "legacy") || Environment.CurrentDirectory != home)
        throw new Exception("Unexpected test home");

    Read("initialize");
    Console.WriteLine("""{"id":1,"result":{}}""");
    Read("initialized");
    Console.WriteLine("""{"method":"account/updated","params":{}}""");
    Read("account/read");
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        id = 2,
        result = new { account = new { type = "chatgpt", email = alias + "@example.com", planType = "plus" } },
    }));
    Read("account/rateLimits/read");
    if (alias == "legacy")
    {
        Console.WriteLine("""{"id":3,"error":{"code":-32601,"message":"Method not found"}}""");
        return;
    }
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        id = 3,
        result = new { rateLimits = new { primary = new { usedPercent = alias == "alpha" ? 25 : 95 } } },
    }));

    static void Read(string method)
    {
        using var request = JsonDocument.Parse(Console.ReadLine() ?? "{}");
        if (!request.RootElement.TryGetProperty("method", out var value) || value.GetString() != method)
            throw new Exception($"Expected {method}");
    }
}

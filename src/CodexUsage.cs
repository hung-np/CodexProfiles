using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace CodexProfiles;

internal enum UsageStatus { NotChecked, Ready, SignIn, Unsupported, ClientUnavailable, Unavailable, TimedOut, Failed }

internal sealed record QuotaWindow(double Remaining, int? Minutes, DateTimeOffset? ResetsAt);

internal sealed record UsageResult(UsageStatus Status, string? Email = null, string? Plan = null,
    QuotaWindow? Primary = null, QuotaWindow? Secondary = null, int? ResetCredits = null)
{
    internal const double LowQuotaThreshold = 20;
    private static readonly TimeSpan RecommendationLifetime = TimeSpan.FromMinutes(5);

    public IEnumerable<QuotaWindow> Windows
    {
        get
        {
            if (Primary is not null) yield return Primary;
            if (Secondary is not null) yield return Secondary;
        }
    }

    public double? RecommendationScore(UsageStatus latestStatus, DateTimeOffset? updated, DateTimeOffset now)
    {
        if (latestStatus != UsageStatus.Ready || updated is not { } time ||
            now - time >= RecommendationLifetime) return null;

        var lowest = 100d;
        var hasWindow = false;
        foreach (var window in Windows)
        {
            if (window.Remaining <= LowQuotaThreshold || window.ResetsAt <= now) return null;
            lowest = Math.Min(lowest, window.Remaining);
            hasWindow = true;
        }
        return hasWindow ? lowest : null;
    }
}

internal static class CodexUsage
{
    // This launcher prepares a file-backed credential store in each profile's CODEX_HOME.
    public static bool HasLocalSignIn(string home)
    {
        var file = new FileInfo(Path.Combine(home, "auth.json"));
        if (!file.Exists) return false;
        if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Profile credentials are linked.");
        for (var folder = file.Directory; folder is not null; folder = folder.Parent)
            if ((folder.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Profile directory is linked.");
        return true;
    }

    public static async Task<UsageResult> ReadAsync(string cli, string home, CancellationToken cancellationToken)
    {
        if (!HasLocalSignIn(home)) return new(UsageStatus.SignIn);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var token = timeout.Token;
        var start = new ProcessStartInfo(cli)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            WorkingDirectory = home,
        };
        start.ArgumentList.Add("app-server");
        start.ArgumentList.Add("--listen");
        start.ArgumentList.Add("stdio://");
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("cli_auth_credentials_store=\"file\"");
        start.Environment["CODEX_HOME"] = home;
        foreach (var name in new[] { "OPENAI_API_KEY", "CODEX_API_KEY", "CODEX_ID_TOKEN", "CODEX_ELECTRON_USER_DATA_PATH" })
            start.Environment.Remove(name);

        using var process = Process.Start(start) ?? throw new IOException("Unable to start Codex.");
        Task stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null, token);
        try
        {
            await RequestAsync(process, new
            {
                id = 1,
                method = "initialize",
                @params = new { clientInfo = new { name = "codex_profiles", title = "Codex Profiles", version = "1.0.1" } },
            }, 1, token).ConfigureAwait(false);
            await SendAsync(process, new { method = "initialized" }, token).ConfigureAwait(false);
            var account = await RequestAsync(process,
                new { id = 2, method = "account/read", @params = new { refreshToken = false } }, 2, token).ConfigureAwait(false);
            var identity = Member(account, "account");
            if (identity.ValueKind == JsonValueKind.Null) return new(UsageStatus.SignIn);
            var type = StringMember(identity, "type") ?? throw new IOException("Invalid Codex account response.");
            if (type != "chatgpt") return new(UsageStatus.Unsupported);

            var email = MaskEmail(StringMember(identity, "email"));
            var plan = StringMember(identity, "planType");
            try
            {
                var response = await RequestAsync(process, new { id = 3, method = "account/rateLimits/read" }, 3, token)
                    .ConfigureAwait(false);
                return ParseLimits(response, email, plan);
            }
            catch (IOException) { return new(UsageStatus.Failed, email, plan); }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(UsageStatus.TimedOut);
        }
        catch (NotSupportedException) { return new(UsageStatus.ClientUnavailable); }
        finally
        {
            try { process.StandardInput.Close(); }
            catch (IOException) { }
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            try { await process.WaitForExitAsync(shutdown.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
            }
            await timeout.CancelAsync().ConfigureAwait(false);
            try { await stderr.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            catch (IOException) { }
        }
    }

    private static async Task SendAsync(Process process, object message, CancellationToken token)
    {
        var input = process.StandardInput;
        await input.WriteLineAsync(JsonSerializer.Serialize(message).AsMemory(), token).ConfigureAwait(false);
        await input.FlushAsync(token).ConfigureAwait(false);
    }

    private static async Task<JsonElement> RequestAsync(Process process, object message, int id, CancellationToken token)
    {
        await SendAsync(process, message, token).ConfigureAwait(false);
        while (await process.StandardOutput.ReadLineAsync(token).ConfigureAwait(false) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (Member(root, "method").ValueKind == JsonValueKind.String) continue;
            if (IntMember(root, "id") != id) continue;
            var result = Member(root, "result");
            if (IntMember(Member(root, "error"), "code") == -32601)
                throw new NotSupportedException("The installed Codex does not support this request.");
            if (result.ValueKind != JsonValueKind.Object) throw new IOException("Codex did not return the requested data.");
            return result.Clone();
        }
        throw new IOException("Codex closed the connection.");
    }

    internal static UsageResult ParseLimits(JsonElement response, string? maskedEmail, string? plan)
    {
        var bucket = Member(Member(response, "rateLimitsByLimitId"), "codex");
        if (bucket.ValueKind != JsonValueKind.Object)
        {
            var legacy = Member(response, "rateLimits");
            if (StringMember(legacy, "limitId") is null or "codex") bucket = legacy;
        }

        var primary = ParseWindow(Member(bucket, "primary"));
        var secondary = ParseWindow(Member(bucket, "secondary"));
        var credits = IntMember(Member(response, "rateLimitResetCredits"), "availableCount");
        if (credits < 0) credits = null;
        var status = primary is not null || secondary is not null || credits is not null
            ? UsageStatus.Ready : UsageStatus.Unavailable;
        return new(status, maskedEmail, plan ?? StringMember(bucket, "planType"), primary, secondary, credits);
    }

    private static QuotaWindow? ParseWindow(JsonElement window)
    {
        var value = Member(window, "usedPercent");
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out double used) || !double.IsFinite(used))
            return null;
        var duration = IntMember(window, "windowDurationMins");
        var reset = Member(window, "resetsAt");
        DateTimeOffset? resetTime = null;
        if (reset.ValueKind == JsonValueKind.Number && reset.TryGetInt64(out var seconds))
        {
            try { resetTime = DateTimeOffset.FromUnixTimeSeconds(seconds); }
            catch (ArgumentOutOfRangeException) { }
        }
        return new(100 - Math.Clamp(used, 0, 100), duration > 0 ? duration : null, resetTime);
    }

    private static string? MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        var at = email.LastIndexOf('@');
        if (at <= 0 || at == email.Length - 1) return null;
        var first = System.Globalization.StringInfo.GetNextTextElement(email);
        return first + "•••" + email[at..];
    }

    private static JsonElement Member(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value) ? value : default;

    private static string? StringMember(JsonElement node, string name) =>
        Member(node, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static int? IntMember(JsonElement node, string name) =>
        Member(node, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number) ? number : null;
}

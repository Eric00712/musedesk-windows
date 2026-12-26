// Adapted from the Muse subscription mapper in 叠号 protocol_muse.rs,
// Copyright 2026 ldjx7 (Apache-2.0). Parse only data the site already returns.
using System.Text.Json;

namespace MuseDesk;

internal sealed record Quota(string Summary, double? Remaining, string Reset, string Extra, string Source)
{
    public DateTime Observed { get; } = DateTime.Now;
    public string Detail => string.Join("\n", new[] { Summary, Reset, Extra, $"{Source} · {Observed:HH:mm:ss} 读取" }
        .Where(s => s.Length > 0));

    private static JsonElement Field(JsonElement node, params string[] keys)
    {
        if (node.ValueKind == JsonValueKind.Object)
            foreach (string key in keys) if (node.TryGetProperty(key, out var value)) return value;
        return default;
    }

    private static double? Number(JsonElement node, params string[] keys)
    {
        var value = Field(node, keys);
        return value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double n) &&
               double.IsFinite(n) && n >= 0 ? n : null;
    }

    private static string Label(JsonElement node, params string[] keys)
    {
        var value = Field(node, keys);
        if (value.ValueKind != JsonValueKind.String) return "";
        string s = value.GetString()!.Trim();
        return s.Length <= 96 && !s.Any(char.IsControl) ? s : "";
    }

    private static Quota? Map(JsonElement s)
    {
        var usage = Field(s, "usage");
        if (usage.ValueKind != JsonValueKind.Object) return null;
        string status = Label(usage, "quotaStatus", "quota_status");
        double? left = null;
        string value;
        if (Label(usage, "state") == "UNLIMITED") value = "无限额度";
        else if (status == "DEPLETED") { left = 0; value = "基础额度已用尽"; }
        else if (Number(usage, "percentUsed", "percent_used") is double used && used <= 100)
        {
            left = Math.Round(100 - used, 1);
            value = $"剩余 {left:0.#}%";
        }
        else if (Number(usage, "remainingCredits", "remaining_credits", "remaining") is double balance)
        {
            value = $"剩余 {balance:0.##}";
            if (Number(usage, "totalCredits", "total_credits", "total", "limit") is double total &&
                total > 0 && balance <= total)
            {
                value += $" / {total:0.##}";
                left = balance * 100 / total;
            }
        }
        else if (status == "LOW") value = "额度偏低";
        else
        {
            value = Label(s, "usageRowValueLabel", "usage_row_value_label");
            if (value.Length == 0) return null;
        }
        string reset = Label(s, "usageRowFooter", "usage_row_footer", "statusSubtitle", "status_subtitle");
        if (Number(usage, "resetsAt", "resets_at") is double ts)
        {
            if (ts is >= 1_000_000_000 and < 100_000_000_000) ts *= 1000;
            if (ts is >= 1_000_000_000_000 and < 253402214400000)
                reset = $"重置 {DateTimeOffset.FromUnixTimeMilliseconds((long)ts).LocalDateTime:MM-dd HH:mm}";
        }
        string extra = Label(s, "topupRowValueLabel", "topup_row_value_label");
        if (Number(s, "topupBalance", "topup_balance") is double extraBalance)
        {
            extra = $"{extraBalance:0.##}";
            if (Number(s, "topupTotal", "topup_total") is double topup && topup > 0)
                extra += $" / {topup:0.##}";
        }
        return new(value, left, reset, extra.Length == 0 ? "" : "额外额度 " + extra, "官网订阅信息");
    }

    private static Quota? Find(JsonElement node, int depth, bool root = false)
    {
        if (depth > 12) return null;
        if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in node.EnumerateArray())
                if (Find(item, depth + 1) is { } match) return match;
        }
        else if (node.ValueKind == JsonValueKind.Object)
        {
            if ((root || Field(node, "subscriptionType", "subscription_type", "usageRowLabel", "usage_row_label").ValueKind != JsonValueKind.Undefined)
                && Map(node) is { } direct) return direct;
            foreach (var property in node.EnumerateObject())
            {
                if (property.Name is "messages" or "history" or "content" or "prompt" or "text") continue;
                if (Find(property.Value, depth + 1, property.Name == "subscription") is { } match) return match;
            }
        }
        return null;
    }

    internal static Quota? Parse(string body)
    {
        if (body.Length > 524288 || !body.Contains("\"usage\"", StringComparison.Ordinal)) return null;
        static Quota? ParsePart(string part)
        {
            try
            {
                using var doc = JsonDocument.Parse(part, new JsonDocumentOptions { MaxDepth = 32 });
                return Find(doc.RootElement, 0, true);
            }
            catch (JsonException) { return null; }
        }
        if (body.TrimStart().StartsWith('{') || body.TrimStart().StartsWith('[')) return ParsePart(body);
        foreach (string line in body.Split('\n'))
        {
            int index = line.IndexOf(':');
            if (index is < 1 or > 8 || !line[..index].All(Uri.IsHexDigit) || !line.Contains("\"usage\"")) continue;
            if (ParsePart(line[(index + 1)..]) is { } result) return result;
        }
        return null;
    }

    internal static Quota? FromPage(JsonElement node)
    {
        string reset = Label(node, "reset");
        if (Number(node, "remaining") is double n && n <= 100)
            return new($"剩余 {n:0.#}%", n, reset, "", "官网用量区");
        return Label(node, "state") switch
        {
            "unlimited" => new("无限额度", null, reset, "", "官网用量区"),
            "depleted" => new("基础额度已用尽", 0, reset, "", "官网用量区"),
            _ => null
        };
    }
}

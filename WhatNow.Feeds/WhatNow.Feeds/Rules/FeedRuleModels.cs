using System.Text.Json.Serialization;

namespace WhatNow.Feeds.Rules;

/// <summary>rules/pipeline.json 的模型。</summary>
internal sealed class PipelineRules
{
    [JsonPropertyName("execution")]
    public ExecutionRules Execution { get; set; } = new();

    [JsonPropertyName("steps")]
    public List<PipelineStepRules> Steps { get; set; } = [];
}

/// <summary>rules/pipeline.json 中的 execution 节。</summary>
internal sealed class ExecutionRules
{
    [JsonPropertyName("mode")]
    public string Mode { get; set; } = "sequential_round_robin";

    [JsonPropertyName("itemsPerTrigger")]
    public int ItemsPerTrigger { get; set; } = 1;

    [JsonPropertyName("requestTimeoutSeconds")]
    public int RequestTimeoutSeconds { get; set; } = 10;

    [JsonPropertyName("cacheMinutes")]
    public int CacheMinutes { get; set; } = 60;
}

/// <summary>rules/pipeline.json 中的一个数据源步骤。</summary>
internal sealed class PipelineStepRules
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("config")]
    public string? Config { get; set; }
}

/// <summary>rules/sources/github.json 的模型。</summary>
internal sealed class GitHubSourceRules
{
    [JsonPropertyName("source")]
    public string Source { get; set; } = "github";

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("displayName")]
    public string? DisplayName { get; set; }

    [JsonPropertyName("refreshMinutes")]
    public int RefreshMinutes { get; set; }

    [JsonPropertyName("since")]
    public string Since { get; set; } = "daily";

    [JsonPropertyName("languages")]
    public List<string>? Languages { get; set; }

    [JsonPropertyName("maxItems")]
    public int MaxItems { get; set; } = 10;
}

/// <summary>rules/sources/steam.json 的模型。</summary>
internal sealed class SteamSourceRules
{
    [JsonPropertyName("source")]
    public string Source { get; set; } = "steam";

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("displayName")]
    public string? DisplayName { get; set; }

    [JsonPropertyName("refreshMinutes")]
    public int RefreshMinutes { get; set; }

    [JsonPropertyName("region")]
    public string Region { get; set; } = "CN";

    [JsonPropertyName("minDiscountPercent")]
    public int MinDiscountPercent { get; set; }

    [JsonPropertyName("maxItems")]
    public int MaxItems { get; set; } = 10;
}

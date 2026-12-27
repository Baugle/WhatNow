using System.Text.Json;

namespace WhatNow.Feeds.Rules;

/// <summary>从 rules 目录读取 JSON 配置。</summary>
internal static class RuleFileLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static PipelineRules LoadPipeline(string rulesDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rulesDirectory);

        var path = Path.Combine(rulesDirectory, "pipeline.json");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"找不到规则文件：{path}", path);
        }

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<PipelineRules>(json, Options) ?? new PipelineRules();
    }

    public static GitHubSourceRules LoadGitHubSource(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"找不到 GitHub 规则文件：{path}", path);
        }

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<GitHubSourceRules>(json, Options)
            ?? throw new InvalidDataException($"GitHub 规则文件为空或格式不正确：{path}");
    }

    public static SteamSourceRules LoadSteamSource(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"找不到 Steam 规则文件：{path}", path);
        }

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<SteamSourceRules>(json, Options)
            ?? throw new InvalidDataException($"Steam 规则文件为空或格式不正确：{path}");
    }
}

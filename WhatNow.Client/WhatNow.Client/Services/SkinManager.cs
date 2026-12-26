using System.IO;
using System.Text.Json;
using WhatNow.Client.Models;

namespace WhatNow.Client.Services;

/// <summary>
/// 扫描并校验运行目录下 Skins/ 中的可用皮肤。
/// 合法皮肤须满足：含合法 config.json、至少定义 idle 状态、且 idle 对应资源存在。
/// </summary>
public sealed class SkinManager
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public string SkinsDirectory { get; }

    public SkinManager(string skinsDirectory)
    {
        SkinsDirectory = skinsDirectory;
        if (!Directory.Exists(SkinsDirectory))
        {
            Directory.CreateDirectory(SkinsDirectory);
        }
    }

    public IReadOnlyList<SkinInfo> DiscoverSkins()
    {
        var result = new List<SkinInfo>();
        if (!Directory.Exists(SkinsDirectory))
            return result;

        foreach (var dir in Directory.GetDirectories(SkinsDirectory))
        {
            var configPath = Path.Combine(dir, "config.json");
            if (!File.Exists(configPath))
                continue;

            try
            {
                var json = File.ReadAllText(configPath);
                var manifest = JsonSerializer.Deserialize<SkinManifest>(json, JsonOptions);
                if (manifest?.States is null)
                    continue;

                if (!manifest.States.TryGetValue("idle", out var idleState))
                    continue;

                if (!HasValidMedia(dir, idleState))
                    continue;

                if (string.IsNullOrWhiteSpace(manifest.Id))
                    manifest.Id = Path.GetFileName(dir);

                result.Add(new SkinInfo(dir, manifest));
            }
            catch
            {
                // 自动跳过格式损坏的皮肤目录，不打断启动
            }
        }

        return result.OrderBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public SkinInfo? FindSkin(string? skinId)
    {
        var all = DiscoverSkins();
        if (all.Count == 0)
            return null;

        if (!string.IsNullOrWhiteSpace(skinId))
        {
            var match = all.FirstOrDefault(s =>
                string.Equals(s.Id, skinId, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
                return match;
        }

        return all.FirstOrDefault(s =>
                   string.Equals(s.Id, "default", StringComparison.OrdinalIgnoreCase))
               ?? all[0];
    }

    public static bool HasValidMedia(string skinFolder, SkinStateConfig state)
    {
        if (string.Equals(state.Mode, "gif", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(state.File))
                return false;
            return File.Exists(Path.Combine(skinFolder, state.File));
        }

        if (string.Equals(state.Mode, "png_sequence", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(state.Folder))
                return false;
            var folderPath = Path.Combine(skinFolder, state.Folder);
            return Directory.Exists(folderPath) &&
                   Directory.GetFiles(folderPath, "*.png").Length > 0;
        }

        return false;
    }
}

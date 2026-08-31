namespace PokemonDex.Core.Models;

/// <summary>更新检查结果。</summary>
public class UpdateInfo
{
    public bool HasUpdate { get; set; }
    public string? RemoteSha { get; set; }
    public DateTime? RemoteDate { get; set; }
    public string? Error { get; set; }
}

/// <summary>下载并应用更新的结果。</summary>
public class UpdateResult
{
    public bool Success { get; set; }
    public string? Error { get; set; }
}

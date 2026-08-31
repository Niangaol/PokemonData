using PokemonDex.Core.Models;

namespace PokemonDex.Core.Sync;

/// <summary>GitHub 数据更新服务。</summary>
public interface IUpdateService
{
    /// <summary>
    /// 检查远端是否有更新（与本地 source_sha 比对）。429/网络错误不抛，返回 Error。
    /// </summary>
    Task<UpdateInfo> CheckForUpdatesAsync(CancellationToken ct = default);

    /// <summary>
    /// 下载并应用更新。429/网络错误等返回 <see cref="UpdateResult"/>（Success=false + Error），不抛；
    /// 应用过程中失败自动回滚，旧数据不受影响。
    /// </summary>
    Task<UpdateResult> DownloadAndApplyAsync(IProgress<double>? progress = null, CancellationToken ct = default);
}

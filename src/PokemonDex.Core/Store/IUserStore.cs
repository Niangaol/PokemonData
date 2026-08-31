namespace PokemonDex.Core.Store;

/// <summary>
/// 用户数据存储（收藏/标签/备注/应用设置），与数据集同库分表。
/// </summary>
public interface IUserStore
{
    // ---- 收藏 ----
    void ToggleFavorite(int nationalNo);
    bool IsFavorite(int nationalNo);
    DateTime? GetFavoriteTime(int nationalNo);

    // ---- 标签 ----
    void AddTag(string tag);
    void DeleteTag(string tag);
    void RenameTag(string oldName, string newName);
    List<string> GetTags();
    void SetPokemonTags(int nationalNo, IEnumerable<string> tags);
    List<string> GetPokemonTags(int nationalNo);
    List<int> GetPokemonIdsByTag(string tag);

    // ---- 备注 ----
    void SetNote(int nationalNo, string note);
    string? GetNote(int nationalNo);
}

/// <summary>应用设置（app_settings 表）读写。</summary>
public interface IAppSettings
{
    string? GetSetting(string key);
    void SetSetting(string key, string? value);
}

namespace PokemonDex.Core.Data;

/// <summary>数据根目录无效（缺少 data/pokemon 或 data/pokedex/national.json）时抛出。</summary>
public class DataDirectoryNotFoundException : Exception
{
    public DataDirectoryNotFoundException(string message) : base(message) { }
    public DataDirectoryNotFoundException(string message, Exception inner) : base(message, inner) { }
}

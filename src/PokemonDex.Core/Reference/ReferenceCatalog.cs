using PokemonDex.Core.Data;

namespace PokemonDex.Core.Reference;

/// <summary>原始数据集的只读资料目录；文件缺失时按目录粒度降级，不影响应用启动。</summary>
public sealed class ReferenceCatalog
{
    private readonly string _dataRoot;
    private readonly string? _connectionString;
    private readonly object _gate = new();
    private MoveCatalog? _moves;
    private AbilityCatalog? _abilities;
    private ItemCatalog? _items;

    public ReferenceCatalog(string? dataRoot = null, string? connectionString = null)
    {
        _dataRoot = dataRoot ?? PokedexPaths.GetDataRoot();
        _connectionString = connectionString;
    }

    public string DataRoot => _dataRoot;
    public MoveCatalog Moves => Ensure(ref _moves, () => new MoveCatalog(_dataRoot, _connectionString));
    public AbilityCatalog Abilities => Ensure(ref _abilities, () => new AbilityCatalog(_dataRoot, _connectionString));
    public ItemCatalog Items => Ensure(ref _items, () => new ItemCatalog(_dataRoot, _connectionString));

    public void Invalidate()
    {
        lock (_gate)
        {
            _moves = null;
            _abilities = null;
            _items = null;
        }
    }

    private T Ensure<T>(ref T? value, Func<T> factory) where T : class
    {
        if (value != null) return value;
        lock (_gate)
        {
            value ??= factory();
            return value;
        }
    }
}

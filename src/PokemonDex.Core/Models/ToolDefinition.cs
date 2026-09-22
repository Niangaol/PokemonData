namespace PokemonDex.Core.Models;

/// <summary>
/// 暴露给模型的工具定义：名称 / 中文说明 / JSON Schema 参数。
/// 系统提示里的文本工具目录与 OpenAI tools 数组都由它生成，避免两处手写漂移。
/// </summary>
public class ToolDefinition
{
    public string Name { get; init; } = "";

    /// <summary>中文说明（写给模型看，要求说清「什么时候用」而不只是「是什么」）。</summary>
    public string Description { get; init; } = "";

    /// <summary>参数 JSON Schema（object）。原生 tools 与文本兜底目录共用。</summary>
    public string ParametersJson { get; init; } = """{"type":"object","properties":{}}""";

    /// <summary>文本兜底目录里的参数速记（省略则从 Schema 派生）。</summary>
    public string? ParamsHint { get; init; }
}

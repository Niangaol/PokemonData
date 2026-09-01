using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace PokemonDex.Core.Store;

/// <summary>
/// 派生数据存储（可永久保留、数据更新时重算）：
/// 1. type_effectiveness 表：每只宝可梦受击 18 属性倍率矩阵（由 typechart × 属性现算，导入后统一重算）；
/// 2. coverage_cache 表：打击面计算结果缓存（key=攻击方+招式+参数哈希），数据更新时清空，下次访问自动重算。
/// </summary>
public class DerivedStore
{
    private readonly string _connectionString;

    public DerivedStore(string? connectionString = null)
    {
        _connectionString = connectionString ?? Data.PokedexPaths.GetConnectionString();
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        Data.AppDbContext.EnsureCreatedSafe(conn);
        return conn;
    }

    /// <summary>
    /// 重算受击相克矩阵：对每只宝可梦，用 typechart 对其属性组合现算 18 系倍率，
    /// 原子替换 type_effectiveness 表全部内容。返回写入行数。
    /// typechartJson 结构：{"zh":{"normal":"一般",...},"chart":{"normal":{"rock":0.5,...},...}}
    /// </summary>
    public int FillTypeEffectiveness(string typechartJson)
    {
        using var doc = JsonDocument.Parse(typechartJson);
        var zh = doc.RootElement.GetProperty("zh");
        var chart = doc.RootElement.GetProperty("chart");

        var atkTypes = new List<(string En, string Zh)>();
        foreach (var p in zh.EnumerateObject())
            atkTypes.Add((p.Name, p.Value.GetString() ?? p.Name));

        using var conn = Open();
        using var tx = conn.BeginTransaction();

        using (var del = conn.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM type_effectiveness";
            del.ExecuteNonQuery();
        }

        using (var sel = conn.CreateCommand())
        {
            sel.Transaction = tx;
            sel.CommandText = "SELECT national_no, types FROM pokemon ORDER BY national_no";
            using var r = sel.ExecuteReader();

            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = "INSERT INTO type_effectiveness (national_no, form, attacking_type, damage) VALUES (@no, '', @t, @d)";
            var pNo = ins.Parameters.Add("@no", SqliteType.Integer);
            var pT = ins.Parameters.Add("@t", SqliteType.Text);
            var pD = ins.Parameters.Add("@d", SqliteType.Real);

            var rows = new List<(int No, string Type, double Damage)>();
            while (r.Read())
            {
                var no = r.GetInt32(0);
                var defEn = r.GetString(1).Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(t => ToEn(zh, t.Trim())).ToList();
                foreach (var (atkEn, atkZh) in atkTypes)
                {
                    double m = 1.0;
                    foreach (var d in defEn)
                        if (chart.TryGetProperty(atkEn, out var row) && row.TryGetProperty(d, out var v))
                            m *= v.GetDouble();
                    rows.Add((no, atkZh, m));
                }
            }
            r.Close();
            foreach (var (no, t, d) in rows)
            {
                pNo.Value = no; pT.Value = t; pD.Value = d;
                ins.ExecuteNonQuery();
            }
        }

        tx.Commit();
        // 行数 = 宝可梦数 × 属性数，由调用方按需展示
        using var cnt = conn.CreateCommand();
        cnt.CommandText = "SELECT COUNT(*) FROM type_effectiveness";
        return Convert.ToInt32(cnt.ExecuteScalar());
    }

    private static string ToEn(JsonElement zh, string typeZh)
    {
        foreach (var p in zh.EnumerateObject())
            if (p.Value.GetString() == typeZh) return p.Name;
        return typeZh;
    }

    // ---- 打击面结果缓存 ----

    public static string CoverageKey(params object?[] parts)
        => "cov:" + string.Join(":", parts.Select(p => p?.ToString() ?? "-"));

    public string? GetCoverage(string key)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT result_json FROM coverage_cache WHERE cache_key=@k";
        cmd.Parameters.AddWithValue("@k", key);
        return cmd.ExecuteScalar() as string;
    }

    public void SetCoverage(string key, string resultJson)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"INSERT INTO coverage_cache (cache_key, result_json, created_at)
                            VALUES (@k, @j, @t)
                            ON CONFLICT(cache_key) DO UPDATE SET result_json=@j, created_at=@t";
        cmd.Parameters.AddWithValue("@k", key);
        cmd.Parameters.AddWithValue("@j", resultJson);
        cmd.Parameters.AddWithValue("@t", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    /// <summary>清空打击面缓存（数据更新后调用，下次访问自动按新数据重算）。返回清除条数。</summary>
    public int ClearCoverage()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM coverage_cache";
        return cmd.ExecuteNonQuery();
    }

    public int CoverageCount()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM coverage_cache";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }
}

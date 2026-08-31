using Microsoft.Data.Sqlite;
using PokemonDex.Core.Data;

namespace PokemonDex.Web;

public static class PokedexConn
{
    public static string String => PokedexPaths.GetConnectionString();

    public static SqliteConnection Open()
    {
        var conn = new SqliteConnection(String);
        conn.Open();
        return conn;
    }
}

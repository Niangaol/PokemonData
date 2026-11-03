using PokemonDex.Web.Controllers;
using Xunit;

namespace PokemonDex.Web.Tests;

public class ChampionsNamingTests
{
    [Theory]
    [InlineData("Mega Absol Z", "Absol")]
    [InlineData("Mega Garchomp Z", "Garchomp")]
    [InlineData("Mega Charizard X", "Charizard")]
    [InlineData("Alolan Ninetales", "Ninetales")]
    [InlineData("Hisuian Arcanine", "Arcanine")]
    [InlineData("Paldean Tauros (Blaze)", "Tauros")]
    [InlineData("Heat Rotom", "Rotom")]
    [InlineData("Eternal Floette", "Floette")]
    [InlineData("Basculegion-M", "Basculegion")]
    [InlineData("Lycanroc-Dusk", "Lycanroc")]
    [InlineData("Squawkabilly-Blue", "Squawkabilly")]
    [InlineData("Porygon-Z", "Porygon-Z")]
    [InlineData("Ho-Oh", "Ho-Oh")]
    [InlineData("Meganium", "Meganium")]
    public void BaseSpeciesEn_StripsOnlyFormTokens(string input, string expected)
        => Assert.Equal(expected, ChampionsController.BaseSpeciesEn(input));

    [Theory]
    [InlineData("Mega Absol Z", "阿勃梭鲁", "超级阿勃梭鲁Ｚ")]
    [InlineData("Alolan Ninetales", "九尾", "阿罗拉九尾")]
    [InlineData("Hisuian Arcanine", "风速狗", "洗翠风速狗")]
    [InlineData("Paldean Tauros (Blaze)", "肯泰罗", "肯泰罗（帕底亚·火炽种）")]
    [InlineData("Heat Rotom", "洛托姆", "加热洛托姆")]
    [InlineData("Eternal Floette", "花叶蒂", "花叶蒂（永恒之花）")]
    [InlineData("Lycanroc-Dusk", "鬃岩狼人", "鬃岩狼人（黄昏）")]
    [InlineData("Squawkabilly-Blue", "怒鹦哥", "怒鹦哥（蓝羽毛）")]
    [InlineData("Meowstic-M", "超能妙喵", "超能妙喵（雄性）")]
    public void FormNameZh_ProducesReadableChinese(string input, string baseZh, string expected)
        => Assert.Equal(expected, ChampionsController.FormNameZh(input, baseZh));

    [Theory]
    [InlineData("Meganium", false)]
    [InlineData("Mega Absol Z", true)]
    [InlineData("Mega Garchomp Z", true)]
    public void IsMegaName_DoesNotMatchMeganium(string input, bool expected)
        => Assert.Equal(expected, ChampionsController.IsMegaName(input));
}

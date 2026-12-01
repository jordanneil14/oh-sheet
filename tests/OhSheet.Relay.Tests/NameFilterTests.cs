using OhSheet.Rooms;

namespace OhSheet.Relay.Tests;

public sealed class NameFilterTests
{
    [Theory]
    [InlineData("Fuck")]
    [InlineData("fuuuuck")]
    [InlineData("F.U.C.K")]
    [InlineData("f u c k")]
    [InlineData("5h1t")]
    [InlineData("ShitLord")]
    [InlineData("Bitch99")]
    [InlineData("@ss")]
    [InlineData("Assss")]
    [InlineData("Dick")]
    [InlineData("BigDick")]
    [InlineData("big_dick")]
    [InlineData("Diiick")]
    [InlineData("D1ck")]
    [InlineData("Boobs")]
    [InlineData("C0ck")]
    [InlineData("Wanker")]
    [InlineData("TWAT")]
    [InlineData("Fück")]
    [InlineData("Captain Butthole")]
    [InlineData("$lut")]
    public void Rude_names_are_caught(string name) => Assert.True(NameFilter.IsRude(name), name);

    [Theory]
    [InlineData("Nana")]
    [InlineData("Bob")]
    [InlineData("Dickens")]
    [InlineData("Hancock")]
    [InlineData("Cassie")]
    [InlineData("Titus")]
    [InlineData("Sexton")]
    [InlineData("Fagan")]
    [InlineData("Nazir")]
    [InlineData("Fukuda")]
    [InlineData("Kshitij")]
    [InlineData("Matilda")]
    [InlineData("Grandad")]
    [InlineData("Shirley")]
    [InlineData("Glasshouse")]
    [InlineData("Peniston")]
    [InlineData("Dominic")]
    [InlineData("Jo")]
    [InlineData("Ash")]
    [InlineData("Ann-Marie")]
    [InlineData("Zoë")]
    [InlineData("Player 2")]
    public void Ordinary_names_are_fine(string name) => Assert.False(NameFilter.IsRude(name), name);

    [Fact]
    public void An_empty_name_is_not_rude() => Assert.False(NameFilter.IsRude("  "));
}

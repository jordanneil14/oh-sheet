using OhSheet.Rooms;

namespace OhSheet.Relay.Tests;

public sealed class InviteLinkTests
{
    [Fact]
    public void The_link_points_at_the_invite_page_with_the_code() =>
        Assert.Equal("https://jordanneil14.github.io/oh-sheet/join/?code=BCDF", InviteLink.For("BCDF"));

    [Theory]
    [InlineData("ohsheet://join/BCDF", "BCDF")]
    [InlineData("ohsheet://join/bcdf/", "BCDF")]
    [InlineData("https://jordanneil14.github.io/oh-sheet/join/?code=XZQT", "XZQT")]
    [InlineData("https://jordanneil14.github.io/oh-sheet/join/?from=chat&code=xzqt", "XZQT")]
    public void A_code_is_read_from_an_invite(string link, string code) => Assert.Equal(code, InviteLink.CodeFrom(link));

    [Theory]
    [InlineData(null)]
    [InlineData("ohsheet://join/ABCD")]            // a vowel: never a real code
    [InlineData("ohsheet://join/BCD")]
    [InlineData("ohsheet://room/BCDF")]
    [InlineData("https://example.com/oh-sheet/join/?code=BCDF")]
    [InlineData("https://jordanneil14.github.io/oh-sheet/join/")]
    [InlineData("not a link")]
    public void Anything_else_is_not_an_invite(string? link) => Assert.Null(InviteLink.CodeFrom(link));

    [Fact]
    public void Codes_the_relay_makes_are_valid_in_links()
    {
        var rooms = new Rooms(TimeProvider.System);
        for (var i = 0; i < 50; i++)
        {
            var code = rooms.Create($"host{i}").Code;
            Assert.Equal(code, InviteLink.CodeFrom(InviteLink.For(code)));
        }
    }
}

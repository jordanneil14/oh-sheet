using Microsoft.Extensions.Time.Testing;
using OhSheet.Rooms;

namespace OhSheet.Relay.Tests;

public sealed class EmoteTests
{
    [Fact]
    public void There_are_the_six_emotes_from_the_spec()
    {
        Assert.Equal(["👏 Nice one!", "😂 Ha!", "😱 Oh no!", "🤞 Come on…", "😎 Easy", "😠 Argh!"],
            Emotes.All.Select(e => $"{e.Emoji} {e.Label}"));
        Assert.Equal(6, Emotes.All.Select(e => e.Id).Distinct().Count());
    }

    [Fact]
    public void The_host_passes_on_only_emotes_from_the_list()
    {
        var gate = new EmoteGate(new FakeTimeProvider());

        Assert.Null(gate.Allow(1, "hello everyone, my address is…"));   // no free text, ever
        Assert.Null(gate.Allow(1, null));
        Assert.Equal("Nice one!", gate.Allow(1, "nice")?.Label);
    }

    [Fact]
    public void Each_player_can_send_one_emote_every_two_seconds()
    {
        var clock = new FakeTimeProvider();
        var gate = new EmoteGate(clock);

        Assert.NotNull(gate.Allow(1, "ha"));
        Assert.Null(gate.Allow(1, "ohno"));         // too soon
        Assert.NotNull(gate.Allow(2, "ohno"));      // someone else isn't held up

        clock.Advance(Emotes.Cooldown);
        Assert.NotNull(gate.Allow(1, "ohno"));
    }

    [Fact]
    public void An_emote_survives_a_room_message()
    {
        var back = RoomMessage.FromJson(RoomMessage.ForEmote("argh", seat: 3).ToJson())!;

        Assert.Equal(RoomMessage.EmoteType, back.Type);
        Assert.Equal("argh", back.Emote);
        Assert.Equal(3, back.Seat);
    }
}

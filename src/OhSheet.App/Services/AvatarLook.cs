namespace OhSheet.App.Services;

public enum AvatarHair { Bald, Buzz, Short, Quiff, Afro, Long, Bun, Mohawk }
public enum AvatarFacialHair { None, Stubble, Moustache, Beard }

/// <summary>
/// A head-and-shoulders avatar, drawn like Pocket Gaffer's player avatars. The player builds their own; each bot
/// gets a random one every game. Colours are indexes into the palettes below.
/// </summary>
public sealed record AvatarLook(AvatarHair Hair, int HairColour, int Skin, AvatarFacialHair FacialHair, int Shirt)
{
    public static readonly (string Name, string Hex)[] HairColours =
    [
        ("Black", "#1f1a17"), ("Dark brown", "#4a2f1d"), ("Brown", "#7a4b2a"),
        ("Auburn", "#9c4a22"), ("Blonde", "#d9b25e"), ("Grey", "#a3a3a3"),
    ];

    public static readonly (string Name, string Hex)[] SkinTones =
    [
        ("Light", "#f3d3b5"), ("Fair", "#e8b896"), ("Medium", "#c98e63"),
        ("Tan", "#a86b43"), ("Brown", "#7a4a2b"), ("Dark", "#4d2e1c"),
    ];

    public static readonly (string Name, string Hex)[] ShirtColours =
    [
        ("Red", "#c23b3f"), ("Gold", "#efbd4a"), ("Blue", "#2f6fb3"), ("Green", "#2e8b57"),
        ("Purple", "#6c4bb3"), ("Orange", "#e07a2e"), ("White", "#f2f2f2"), ("Black", "#26292c"),
    ];

    public static AvatarLook Default { get; } = new(AvatarHair.Short, 1, 1, AvatarFacialHair.None, 0);

    public string HairHex => HairColours[Math.Clamp(HairColour, 0, HairColours.Length - 1)].Hex;
    public string SkinHex => SkinTones[Math.Clamp(Skin, 0, SkinTones.Length - 1)].Hex;
    public string ShirtHex => ShirtColours[Math.Clamp(Shirt, 0, ShirtColours.Length - 1)].Hex;

    /// <summary>A light shirt needs a dark collar, and the other way round.</summary>
    public string CollarHex => Shirt is 1 or 6 ? "#1d2124" : "#f7f4ec";

    // Most people have no facial hair, so random looks are weighted that way.
    private static readonly AvatarFacialHair[] FacialHairWeights =
    [
        AvatarFacialHair.None, AvatarFacialHair.None, AvatarFacialHair.None, AvatarFacialHair.None,
        AvatarFacialHair.Stubble, AvatarFacialHair.Stubble, AvatarFacialHair.Moustache, AvatarFacialHair.Beard,
    ];

    public static AvatarLook Random(Random rng) => new(
        Enum.GetValues<AvatarHair>()[rng.Next(Enum.GetValues<AvatarHair>().Length)],
        rng.Next(HairColours.Length),
        rng.Next(SkinTones.Length),
        FacialHairWeights[rng.Next(FacialHairWeights.Length)],
        rng.Next(ShirtColours.Length));

    /// <summary>Stored on the phone as five numbers, e.g. "2,1,1,0,0".</summary>
    public string Encode() => $"{(int)Hair},{HairColour},{Skin},{(int)FacialHair},{Shirt}";

    public static AvatarLook Decode(string? text)
    {
        var parts = (text ?? "").Split(',');
        if (parts.Length != 5 || !parts.All(p => int.TryParse(p, out _))) return Default;
        var n = parts.Select(int.Parse).ToArray();
        return new((AvatarHair)n[0], n[1], n[2], (AvatarFacialHair)n[3], n[4]);
    }
}

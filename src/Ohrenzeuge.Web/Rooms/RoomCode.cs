using System.Security.Cryptography;

namespace Ohrenzeuge.Web.Rooms;

/// <summary>Raumcode aus 4 Zeichen ohne verwechselbare Zeichen (kein I, O, 0, 1); Groß- und Kleinschreibung egal.</summary>
public static class RoomCode
{
    public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    public const int Length = 4;

    public static string Generate()
    {
        Span<char> code = stackalloc char[Length];
        for (var i = 0; i < Length; i++)
            code[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return new string(code);
    }

    /// <summary>Großgeschrieben und ohne Leerraum; <c>null</c>, wenn es kein gültiger Code sein kann.</summary>
    public static string? Normalize(string? text)
    {
        var code = text?.Trim().ToUpperInvariant();
        return code is { Length: Length } && code.All(Alphabet.Contains) ? code : null;
    }
}

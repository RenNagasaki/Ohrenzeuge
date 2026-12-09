using System.Security.Cryptography;
using System.Text;

namespace Ohrenzeuge.Web.Favorites;

/// <summary>PIN einer Favoritenliste (SPEC 19.1): 4 bis 12 Zeichen, gespeichert nur als PBKDF2-SHA256-Hash mit Salz.</summary>
public static class FavoritePin
{
    public const int MinLength = 4;
    public const int MaxLength = 12;
    public const int Iterations = 100_000;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;

    /// <summary>Die PIN ohne Leerzeichen am Rand, oder <c>null</c>, wenn sie zu kurz oder zu lang ist.</summary>
    public static string? Normalize(string? pin) =>
        pin?.Trim() is { Length: >= MinLength and <= MaxLength } trimmed ? trimmed : null;

    public static (string Salt, string Hash, int Iterations) Create(string pin)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        return (Convert.ToBase64String(salt), Convert.ToBase64String(Derive(pin, salt, Iterations)), Iterations);
    }

    public static bool Verify(FavoriteList list, string pin)
    {
        try
        {
            var expected = Convert.FromBase64String(list.Hash);
            return CryptographicOperations.FixedTimeEquals(Derive(pin, Convert.FromBase64String(list.Salt), list.Iterations), expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static byte[] Derive(string pin, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), salt, iterations, HashAlgorithmName.SHA256, HashBytes);
}

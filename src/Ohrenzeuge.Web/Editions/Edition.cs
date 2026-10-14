namespace Ohrenzeuge.Web.Editions;

/// <summary>Eine geladene und validierte Edition.</summary>
public sealed record Edition(
    string Slug,
    string Code,
    string Name,
    string? Description,
    string Color,
    IReadOnlyList<Card> Cards)
{
    private readonly Dictionary<int, Card> _byNumber = Cards.ToDictionary(c => c.Number);

    public Card? FindCard(int number) => _byNumber.GetValueOrDefault(number);
}

/// <summary>Eine Karte. Nummern sind nur innerhalb ihrer Edition eindeutig.</summary>
public sealed record Card(
    int Number,
    string Title,
    string Artist,
    int Year,
    string? Work,
    string? Type,
    int? WorkYear,
    bool Cast,
    string? AppleId);

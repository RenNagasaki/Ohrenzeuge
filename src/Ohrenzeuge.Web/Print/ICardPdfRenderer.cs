using Ohrenzeuge.Web.Editions;

namespace Ohrenzeuge.Web.Print;

/// <summary>Was gedruckt wird: Karten einer Edition (sortiert), Basis-URL für die QR-Codes, optional die Spielregeln.</summary>
public sealed record CardPrintRequest(Edition Edition, IReadOnlyList<Card> Cards, string BaseUrl, bool IncludeRules);

/// <summary>Erzeugt das druckfertige Karten-PDF (SPEC 11).</summary>
public interface ICardPdfRenderer
{
    byte[] Render(CardPrintRequest request);
}

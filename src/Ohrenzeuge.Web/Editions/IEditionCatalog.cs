namespace Ohrenzeuge.Web.Editions;

/// <summary>Die beim Start geladenen Editionen.</summary>
public interface IEditionCatalog
{
    IReadOnlyList<Edition> Editions { get; }

    Edition? Find(string slug);
}

using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Ohrenzeuge.Web.Hosting;

/// <summary>
/// Forwarded Headers hinter einem Reverse Proxy (SPEC 10): X-Forwarded-For und X-Forwarded-Proto gelten nur von
/// vertrauenswürdigen Proxys. Loopback ist immer vertraut (ASP.NET-Standard); dazu kommen die Einträge aus
/// <c>App:TrustedProxies</c> (einzelne Adressen oder Netze in CIDR-Schreibweise, durch Semikolon getrennt).
/// </summary>
public static class TrustedProxies
{
    /// <summary>Überträgt <paramref name="configured"/> in <paramref name="options"/> und liefert unlesbare Einträge.</summary>
    public static IReadOnlyList<string> Apply(ForwardedHeadersOptions options, string? configured)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        // Ohne Grenze geht die Middleware X-Forwarded-For von rechts durch, solange der Absender vertraut ist.
        // So landet auch bei mehreren Proxys hintereinander (z. B. nginx → Ingress → App) die Adresse des Besuchers.
        options.ForwardLimit = null;

        var invalid = new List<string>();
        foreach (var entry in (configured ?? "").Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (entry.Contains('/'))
            {
                if (System.Net.IPNetwork.TryParse(entry, out var network))
                    options.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(network.BaseAddress, network.PrefixLength));
                else
                    invalid.Add(entry);
            }
            else if (IPAddress.TryParse(entry, out var address))
                options.KnownProxies.Add(address);
            else
                invalid.Add(entry);
        }
        return invalid;
    }
}

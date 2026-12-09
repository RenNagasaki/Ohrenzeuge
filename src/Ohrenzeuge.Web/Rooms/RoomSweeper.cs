using Microsoft.AspNetCore.SignalR;

namespace Ohrenzeuge.Web.Rooms;

/// <summary>
/// Räumt regelmäßig auf (SPEC 17.6): beendet Räume nach Inaktivität oder Höchstdauer, gibt die Leitung weiter,
/// wenn der Spielleiter zu lange getrennt ist, und löst abgelaufene Zugfristen auf. Jede Sekunde, damit die Frist
/// pünktlich endet; bei höchstens 20 Räumen kostet das nichts. Die Regeln stehen in <see cref="RoomManager.Sweep"/>.
/// </summary>
public sealed class RoomSweeper(IRoomManager rooms, IHubContext<RoomHub> hub, TimeProvider time, ILogger<RoomSweeper> log) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(Interval, time, stoppingToken);
                await Publish(rooms.Sweep(), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Aufräumen der Räume fehlgeschlagen.");
            }
        }
    }

    private async Task Publish(SweepResult result, CancellationToken ct)
    {
        foreach (var closed in result.Closed)
        {
            log.LogInformation("Raum {Code} beendet ({Reason}).", closed.Code, closed.Reason);
            foreach (var connection in closed.Connections)
                await hub.Groups.RemoveFromGroupAsync(connection, closed.Code, ct);
            await hub.Clients.Clients(closed.Connections).SendAsync(RoomHub.RoomClosed, closed.Reason, ct);
        }
        foreach (var room in result.Changed)
            await hub.Clients.Group(room.Code).SendAsync(RoomHub.RoomUpdated, room, ct);
    }
}

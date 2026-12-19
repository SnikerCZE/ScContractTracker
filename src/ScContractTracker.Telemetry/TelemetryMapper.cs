using Sc.Game.Telemetry.V1;
using ScContractTracker.Core.Telemetry;
using CoreFrame = ScContractTracker.Core.Telemetry.TelemetryFrame;
using ProtoGameState = Sc.Game.Telemetry.V1.GameState;

namespace ScContractTracker.Telemetry;

/// <summary>
/// Převod zpráv telemetrické služby na neutrální typy z Core. Čte jen to, co aplikace potřebuje
/// (kontrakt, zůstatek, poloha, kvantový skok, stav hry). Pole <c>player_name</c> se záměrně nikdy nečte.
/// </summary>
public static class TelemetryMapper
{
    public static CoreFrame Map(TelemetryStreamResponse response)
    {
        var state = response.Actor?.State;
        return new CoreFrame
        {
            GameState = Map(response.Game?.State ?? ProtoGameState.Unspecified),
            HasActor = state is not null,
            Balance = state?.UecBalance,
            Location = state is { Location: { } location } ? Map(location) : null,
            TrackedRevision = state is { TrackedContract: { } tracked } ? tracked.Revision : null,
            TrackedDetails = state is { TrackedContract: { Details: { } details } contract } ? Map(contract.Revision, details) : null,
            QuantumTravel = response.Vehicle?.State is { QuantumTravel: { } quantum } ? Map(quantum) : null
        };
    }

    public static GameSessionState Map(ProtoGameState state) => state switch
    {
        ProtoGameState.FrontEnd => GameSessionState.FrontEnd,
        ProtoGameState.Loading => GameSessionState.Loading,
        ProtoGameState.InGame => GameSessionState.InGame,
        _ => GameSessionState.Unknown
    };

    public static TrackedContractSnapshot Map(uint revision, ContractDetails details) => new(
        Revision: revision,
        ContractId: details.ContractId,
        Title: details.Title,
        GiverName: details.GiverName,
        CurrentObjective: details.CurrentObjective is { Text.Length: > 0 } objective ? objective.Text : null,
        ObjectivesCompleted: (int)details.ObjectivesCompleted,
        ObjectivesTotal: (int)details.ObjectivesTotal,
        EndsAt: details.HasEndsAtUnixMs ? FromUnixMs(details.EndsAtUnixMs) : null);

    public static LocationSnapshot Map(ActorLocation location) =>
        new(location.Hierarchy.Select(h => new LocationPart(h.Id, h.DisplayName)).ToList());

    /// <summary>null, když se zrovna nikam neskáče (pohon vypnutý, připravený, chladne).</summary>
    public static QuantumTravelSnapshot? Map(VehicleQuantumTravel quantum)
    {
        if (quantum.State is not (QuantumTravelState.Aligning or QuantumTravelState.Traveling)) return null;
        var name = quantum.Destination is { } d ? (d.DisplayName.Length > 0 ? d.DisplayName : d.Id) : null;
        return new QuantumTravelSnapshot(
            Destination: string.IsNullOrWhiteSpace(name) ? null : name,
            EtaSeconds: quantum.HasEtaSeconds ? quantum.EtaSeconds : null,
            RemainingDistanceMeters: quantum.HasRemainingDistanceM ? quantum.RemainingDistanceM : null);
    }

    private static DateTimeOffset? FromUnixMs(long ms)
    {
        try { return DateTimeOffset.FromUnixTimeMilliseconds(ms); }
        catch (ArgumentOutOfRangeException) { return null; }
    }
}

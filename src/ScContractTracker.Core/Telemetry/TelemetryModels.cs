namespace ScContractTracker.Core.Telemetry;

// Neutrální datové typy telemetrie hry. Core nezná gRPC ani protobuf – projekt ScContractTracker.Telemetry
// na tyto typy mapuje zprávy služby. Jméno ani ID hráče sem záměrně NEPATŘÍ (pravidlo projektu).

/// <summary>Hrubý stav herní relace (jen doplňkový signál – rozhoduje Game.log).</summary>
public enum GameSessionState
{
    Unknown,
    FrontEnd,
    Loading,
    InGame
}

public enum TelemetryConnectionState
{
    /// <summary>Telemetrie je v nastavení vypnutá – žádné spojení.</summary>
    Disabled,
    Disconnected,
    Connecting,
    /// <summary>Spojení je otevřené (na hlavním menu nemusí chodit žádné framy).</summary>
    Connected,
    /// <summary>Hra odmítla passphrase (UNAUTHENTICATED) – další pokusy se nedělají, dokud ji uživatel neopraví.</summary>
    BadPassphrase
}

/// <summary>Kde telemetrická služba poslouchá a čím se k ní přihlásit.</summary>
public sealed record TelemetryOptions(string Host, int Port, string Passphrase)
{
    public const string DefaultHost = "127.0.0.1";
    public const int DefaultPort = 2942;

    // Passphrase se nesmí dostat do logu ani do výpisu výjimky.
    public override string ToString() => $"{Host}:{Port}";
}

/// <summary>Kontrakt, který má hráč ve hře právě sledovaný (jiné kontrakty telemetrie neposílá).</summary>
public sealed record TrackedContractSnapshot(
    uint Revision,
    string ContractId,
    string Title,
    string GiverName,
    string? CurrentObjective,
    int ObjectivesCompleted,
    int ObjectivesTotal,
    DateTimeOffset? EndsAt);

public sealed record WalletSnapshot(long Balance, DateTimeOffset Time);

public sealed record LocationPart(string Id, string DisplayName);

/// <summary>Poloha hráče v hierarchii hvězdné mapy: systém → planeta → měsíc → místo (vnější první).</summary>
public sealed record LocationSnapshot(IReadOnlyList<LocationPart> Hierarchy)
{
    public bool IsKnown => Hierarchy.Count > 0;

    /// <summary>Klíč pro porovnání dvou poloh (stabilní ID, případně zobrazovaný název).</summary>
    public string Key => string.Join("/", Hierarchy.Select(p => p.Id.Length > 0 ? p.Id : p.DisplayName));

    public string DisplayText => string.Join(" › ", Hierarchy.Select(p => p.DisplayName.Length > 0 ? p.DisplayName : p.Id));
}

/// <summary>Probíhající kvantový skok (zaměřování nebo let) k pojmenovanému cíli.</summary>
public sealed record QuantumTravelSnapshot(string? Destination, double? EtaSeconds, double? RemainingDistanceMeters);

/// <summary>Jeden frame telemetrie převedený na neutrální typy. Chybějící části jsou null.</summary>
public sealed record TelemetryFrame
{
    public GameSessionState GameState { get; init; }
    /// <summary>false = hra neposlala stav postavy (menu, načítání) – zůstatek, poloha ani kontrakt nejsou známé.</summary>
    public bool HasActor { get; init; }
    public long? Balance { get; init; }
    public LocationSnapshot? Location { get; init; }
    /// <summary>Revize sledovaného kontraktu; null = hráč žádný nesleduje.</summary>
    public uint? TrackedRevision { get; init; }
    /// <summary>Detaily přicházejí jen jednou za revizi – jinak null a platí poslední přijaté.</summary>
    public TrackedContractSnapshot? TrackedDetails { get; init; }
    public QuantumTravelSnapshot? QuantumTravel { get; init; }
}

/// <summary>Zdroj telemetrie. Události chodí z vlákna na pozadí a jen při ZMĚNĚ hodnoty (ne 20× za vteřinu).</summary>
public interface ITelemetrySource : IDisposable
{
    TelemetryConnectionState State { get; }

    event Action<TelemetryConnectionState>? StateChanged;
    /// <summary>null = hráč přestal kontrakt sledovat.</summary>
    event Action<TrackedContractSnapshot?>? TrackedContractChanged;
    event Action<WalletSnapshot>? WalletChanged;
    /// <summary>null = poloha není známá.</summary>
    event Action<LocationSnapshot?>? LocationChanged;
    /// <summary>null = žádný skok neprobíhá.</summary>
    event Action<QuantumTravelSnapshot?>? QuantumTravelChanged;
    event Action<GameSessionState>? GameStateChanged;

    /// <summary>Začne se připojovat (a po výpadku znovu). Opakované volání nahradí předchozí spojení.</summary>
    void Start(TelemetryOptions options);

    /// <summary>Ukončí spojení; stav přejde na Disabled.</summary>
    void Stop();
}

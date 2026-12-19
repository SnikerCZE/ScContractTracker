namespace ScContractTracker.Core.Telemetry;

/// <summary>
/// Z proudu framů (~20 Hz) vybírá jen změny: sledovaný kontrakt podle revize, zůstatek, polohu,
/// kvantový skok a stav hry. Není vláknově bezpečný – volá ho jedno čtecí vlákno streamu.
/// </summary>
public sealed class TelemetryChangeTracker
{
    private bool _hasContract;
    private uint? _emittedRevision;
    private long? _balance;
    private string? _locationKey;
    private (string? Destination, long? Eta)? _quantum;
    private GameSessionState? _gameState;

    public event Action<TrackedContractSnapshot?>? TrackedContractChanged;
    public event Action<WalletSnapshot>? WalletChanged;
    public event Action<LocationSnapshot?>? LocationChanged;
    public event Action<QuantumTravelSnapshot?>? QuantumTravelChanged;
    public event Action<GameSessionState>? GameStateChanged;

    /// <summary>Nové spojení: hra pošle detaily kontraktu znovu a první hodnoty se berou jako změna.</summary>
    public void Reset()
    {
        _hasContract = false;
        _emittedRevision = null;
        _balance = null;
        _locationKey = null;
        _quantum = null;
        _gameState = null;
    }

    public void Process(TelemetryFrame frame, DateTimeOffset now)
    {
        if (_gameState != frame.GameState)
        {
            _gameState = frame.GameState;
            GameStateChanged?.Invoke(frame.GameState);
        }

        // Bez postavy (menu, načítání) nic o hráči nevíme – poslední hodnoty necháme být.
        if (!frame.HasActor) return;

        ProcessContract(frame);

        if (frame.Balance is { } balance && _balance != balance)
        {
            _balance = balance;
            WalletChanged?.Invoke(new WalletSnapshot(balance, now));
        }

        var location = frame.Location is { IsKnown: true } l ? l : null;
        var key = location?.Key ?? "";
        if (_locationKey != key)
        {
            _locationKey = key;
            LocationChanged?.Invoke(location);
        }

        // ETA se mění každý frame – ven jde jen změna cíle nebo celé vteřiny.
        (string?, long?)? quantum = frame.QuantumTravel is { } q
            ? (q.Destination, q.EtaSeconds is { } eta ? (long)Math.Ceiling(eta) : null)
            : null;
        if (_quantum != quantum)
        {
            _quantum = quantum;
            QuantumTravelChanged?.Invoke(frame.QuantumTravel);
        }
    }

    private void ProcessContract(TelemetryFrame frame)
    {
        if (frame.TrackedRevision is not { } revision)
        {
            if (!_hasContract) return;
            _hasContract = false;
            _emittedRevision = null;
            TrackedContractChanged?.Invoke(null);
            return;
        }

        _hasContract = true;
        // Detaily chodí jednou za revizi (v prvním framu revize nebo krátce po něm). Frame bez detailů,
        // nebo s detaily revize, kterou už známe, není změna.
        if (frame.TrackedDetails is not { } details || _emittedRevision == revision) return;
        _emittedRevision = revision;
        TrackedContractChanged?.Invoke(details with { Revision = revision });
    }
}

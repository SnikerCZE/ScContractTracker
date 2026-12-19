using System.Net.Sockets;
using Grpc.Core;
using Grpc.Net.Client;
using Sc.Game.Telemetry.V1;
using ScContractTracker.Core.Telemetry;

namespace ScContractTracker.Telemetry;

/// <summary>
/// Klient lokální telemetrické služby hry: gRPC přes čisté HTTP/2 (bez TLS), jen server stream
/// <c>TelemetryStream</c>. Metody <c>TriggerGameAction</c> a <c>ListTriggerableActions</c> se NIKDY nevolají –
/// aplikace do hry nic neposílá a licence zakazuje, aby telemetrie spouštěla herní akce.
/// </summary>
public sealed class GrpcTelemetrySource : ITelemetrySource
{
    public static readonly TimeSpan MinBackoff = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(30);
    /// <summary>Po otevření spojení čekáme chvilku na případné odmítnutí; na hlavním menu žádný frame nepřijde.</summary>
    private static readonly TimeSpan OpenGrace = TimeSpan.FromSeconds(1);

    private readonly object _gate = new();
    private readonly TelemetryChangeTracker _changes = new();
    private CancellationTokenSource? _cts;
    private TelemetryConnectionState _state = TelemetryConnectionState.Disabled;

    public GrpcTelemetrySource()
    {
        _changes.TrackedContractChanged += s => TrackedContractChanged?.Invoke(s);
        _changes.WalletChanged += w => WalletChanged?.Invoke(w);
        _changes.LocationChanged += l => LocationChanged?.Invoke(l);
        _changes.QuantumTravelChanged += q => QuantumTravelChanged?.Invoke(q);
        _changes.GameStateChanged += g => GameStateChanged?.Invoke(g);
    }

    public TelemetryConnectionState State
    {
        get { lock (_gate) return _state; }
    }

    public event Action<TelemetryConnectionState>? StateChanged;
    public event Action<TrackedContractSnapshot?>? TrackedContractChanged;
    public event Action<WalletSnapshot>? WalletChanged;
    public event Action<LocationSnapshot?>? LocationChanged;
    public event Action<QuantumTravelSnapshot?>? QuantumTravelChanged;
    public event Action<GameSessionState>? GameStateChanged;
    /// <summary>Neočekávaná chyba (ne běžný výpadek spojení). Zpráva nikdy neobsahuje passphrase.</summary>
    public event Action<Exception>? Error;

    public void Start(TelemetryOptions options)
    {
        CancellationTokenSource cts;
        lock (_gate)
        {
            _cts?.Cancel();
            _cts = cts = new CancellationTokenSource();
        }
        _ = Task.Run(() => RunAsync(options, cts.Token));
    }

    public void Stop()
    {
        lock (_gate)
        {
            _cts?.Cancel();
            _cts = null;
        }
        SetState(TelemetryConnectionState.Disabled, CancellationToken.None, force: true);
    }

    public void Dispose() => Stop();

    /// <summary>Jeden pokus o spojení pro tlačítko „Test spojení“: Connected, BadPassphrase nebo Disconnected.</summary>
    public static async Task<TelemetryConnectionState> TestAsync(TelemetryOptions options, TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        try
        {
            await ReadStreamAsync(options, onOpen: () => throw new OpenedException(), onFrame: _ => { }, cts.Token).ConfigureAwait(false);
            return TelemetryConnectionState.Disconnected;
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.Unauthenticated)
        {
            return TelemetryConnectionState.BadPassphrase;
        }
        catch (OpenedException)
        {
            return TelemetryConnectionState.Connected;
        }
        catch (Exception)
        {
            return TelemetryConnectionState.Disconnected;
        }
    }

    private async Task RunAsync(TelemetryOptions options, CancellationToken ct)
    {
        var backoff = MinBackoff;
        while (!ct.IsCancellationRequested)
        {
            SetState(TelemetryConnectionState.Connecting, ct);
            try
            {
                await ReadStreamAsync(options,
                    onOpen: () =>
                    {
                        backoff = MinBackoff;
                        _changes.Reset();
                        SetState(TelemetryConnectionState.Connected, ct);
                    },
                    onFrame: frame =>
                    {
                        if (!ct.IsCancellationRequested) _changes.Process(TelemetryMapper.Map(frame), DateTimeOffset.UtcNow);
                    }, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.Unauthenticated)
            {
                // Špatná (nebo ve hře nově vygenerovaná) passphrase: další pokusy nemají smysl, dokud ji uživatel neopraví.
                SetState(TelemetryConnectionState.BadPassphrase, ct);
                return;
            }
            catch (RpcException)
            {
                // UNAVAILABLE (hra neběží / nemá passphrase), RESOURCE_EXHAUSTED i ostatní stavy → zkusit znovu.
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested) Error?.Invoke(ex);
            }

            if (ct.IsCancellationRequested) return;
            SetState(TelemetryConnectionState.Disconnected, ct);
            try { await Task.Delay(backoff, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
            backoff = NextBackoff(backoff);
        }
    }

    /// <summary>1 s → 2 → 4 → … → 30 s.</summary>
    public static TimeSpan NextBackoff(TimeSpan current)
    {
        var next = TimeSpan.FromTicks(Math.Max(current.Ticks, MinBackoff.Ticks) * 2);
        return next > MaxBackoff ? MaxBackoff : next;
    }

    /// <summary>
    /// Otevře stream a čte framy, dokud ho server neukončí (pak se vrátí) nebo nenastane chyba (výjimka).
    /// <paramref name="onOpen"/> se zavolá jednou: s prvním framem, nebo když je socket otevřený a hra spojení
    /// do <see cref="OpenGrace"/> neodmítla (na hlavním menu žádné framy nechodí).
    /// </summary>
    private static async Task ReadStreamAsync(TelemetryOptions options, Action onOpen,
        Action<TelemetryStreamResponse> onFrame, CancellationToken outerToken)
    {
        // Vlastní token: po skončení pokusu zruší i čekání na otevření socketu.
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(outerToken);
        var ct = attempt.Token;
        try
        {
            await ReadStreamCoreAsync(options, onOpen, onFrame, ct).ConfigureAwait(false);
        }
        finally
        {
            attempt.Cancel();
        }
    }

    private static async Task ReadStreamCoreAsync(TelemetryOptions options, Action onOpen,
        Action<TelemetryStreamResponse> onFrame, CancellationToken ct)
    {
        var socketOpen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var handler = new SocketsHttpHandler
        {
            UseProxy = false, // služba běží na tomto počítači
            ConnectTimeout = TimeSpan.FromSeconds(5),
            ConnectCallback = async (context, token) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(context.DnsEndPoint, token).ConfigureAwait(false);
                    socketOpen.TrySetResult();
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };
        // http:// = HTTP/2 bez TLS (prior knowledge), jak službu vystavuje hra.
        var address = new UriBuilder(Uri.UriSchemeHttp, options.Host, options.Port).Uri;
        using var channel = GrpcChannel.ForAddress(address, new GrpcChannelOptions { HttpHandler = handler, DisposeHttpClient = false });
        var client = new GameTelemetryService.GameTelemetryServiceClient(channel);
        // "Bearer " rozlišuje velikost písmen. Passphrase jde jen do hlavičky – nikdy do logu.
        var headers = new Metadata { { "authorization", "Bearer " + options.Passphrase } };

        using var call = client.TelemetryStream(new TelemetryStreamRequest(), headers, cancellationToken: ct);
        var stream = call.ResponseStream;
        var next = stream.MoveNext(ct);

        var opened = false;
        var grace = GraceAsync(socketOpen.Task, ct);
        if (await Task.WhenAny(next, grace).ConfigureAwait(false) == grace && grace.IsCompletedSuccessfully)
        {
            opened = true;
            onOpen();
        }

        while (await next.ConfigureAwait(false))
        {
            if (!opened)
            {
                opened = true;
                onOpen();
            }
            onFrame(stream.Current);
            next = stream.MoveNext(ct);
        }
    }

    private static async Task GraceAsync(Task socketOpen, CancellationToken ct)
    {
        await socketOpen.WaitAsync(ct).ConfigureAwait(false);
        await Task.Delay(OpenGrace, ct).ConfigureAwait(false);
    }

    private void SetState(TelemetryConnectionState state, CancellationToken ct, bool force = false)
    {
        lock (_gate)
        {
            // Spojení nahrazené novým Start() / Stop() už stav měnit nesmí.
            if (!force && ct.IsCancellationRequested) return;
            if (_state == state) return;
            _state = state;
        }
        StateChanged?.Invoke(state);
    }

    /// <summary>Jen pro <see cref="TestAsync"/>: spojení se otevřelo, dál číst nepotřebujeme.</summary>
    private sealed class OpenedException : Exception;
}

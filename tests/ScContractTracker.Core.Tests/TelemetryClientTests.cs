using System.Collections.Concurrent;
using System.Net;
using Google.Protobuf;
using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sc.Game.Telemetry.V1;
using ScContractTracker.Core.Telemetry;
using ScContractTracker.Telemetry;
using Xunit;

namespace ScContractTracker.Core.Tests;

/// <summary>
/// Klient telemetrie proti falešnému gRPC serveru na 127.0.0.1 (čisté HTTP/2 bez TLS, náhodný port) – bez hry.
/// </summary>
public class TelemetryClientTests
{
    private const string Passphrase = "test-passphrase";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    [Fact]
    public async Task Connects_with_bearer_passphrase_and_reports_changes_only()
    {
        await using var server = await FakeServer.StartAsync(Passphrase);
        for (var i = 0; i < 40; i++) server.Frames.Add(Frame(balance: 5_000, revision: 1, withDetails: i == 0));
        server.Frames.Add(Frame(balance: 20_000, revision: 1, withDetails: false));

        using var source = new GrpcTelemetrySource();
        var states = new ConcurrentQueue<TelemetryConnectionState>();
        var wallet = new ConcurrentQueue<WalletSnapshot>();
        var contracts = new ConcurrentQueue<TrackedContractSnapshot?>();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.StateChanged += states.Enqueue;
        source.TrackedContractChanged += contracts.Enqueue;
        source.WalletChanged += w =>
        {
            wallet.Enqueue(w);
            if (w.Balance == 20_000) done.TrySetResult();
        };

        source.Start(new TelemetryOptions("127.0.0.1", server.Port, Passphrase));
        await done.Task.WaitAsync(Timeout);

        Assert.Equal(TelemetryConnectionState.Connected, source.State);
        Assert.Contains(TelemetryConnectionState.Connecting, states);
        Assert.Equal([5_000, 20_000], wallet.Select(w => w.Balance));      // 41 framů → 2 změny
        Assert.Equal("Covalex Local Delivery", Assert.Single(contracts)!.Title);
        Assert.Equal("Bearer " + Passphrase, server.LastAuthorization);
        Assert.Equal(["TelemetryStream"], server.CalledMethods.Distinct()); // žádné jiné metody služby

        source.Stop();
        Assert.Equal(TelemetryConnectionState.Disabled, source.State);
    }

    [Fact]
    public async Task Wrong_passphrase_stops_retrying()
    {
        await using var server = await FakeServer.StartAsync(Passphrase);
        using var source = new GrpcTelemetrySource();
        var bad = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.StateChanged += s => { if (s == TelemetryConnectionState.BadPassphrase) bad.TrySetResult(); };

        source.Start(new TelemetryOptions("127.0.0.1", server.Port, "wrong"));
        await bad.Task.WaitAsync(Timeout);
        await Task.Delay(TimeSpan.FromSeconds(2.5));   // déle než první backoff

        Assert.Equal(TelemetryConnectionState.BadPassphrase, source.State);
        Assert.Equal(1, server.CallCount);
    }

    [Fact]
    public async Task Open_stream_without_frames_counts_as_connected()
    {
        // Hlavní menu: hra spojení přijme, ale žádné framy neposílá.
        await using var server = await FakeServer.StartAsync(Passphrase);
        using var source = new GrpcTelemetrySource();
        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.StateChanged += s => { if (s == TelemetryConnectionState.Connected) connected.TrySetResult(); };

        source.Start(new TelemetryOptions("127.0.0.1", server.Port, Passphrase));
        await connected.Task.WaitAsync(Timeout);

        Assert.Equal(TelemetryConnectionState.Connected, source.State);
    }

    [Fact]
    public async Task Unavailable_and_resource_exhausted_are_retried()
    {
        await using var server = await FakeServer.StartAsync(Passphrase);
        server.FailFirstCallsWith.Enqueue(StatusCode.Unavailable);         // hra ještě nemá passphrase
        server.FailFirstCallsWith.Enqueue(StatusCode.ResourceExhausted);   // po sérii špatných pokusů
        using var source = new GrpcTelemetrySource();
        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var states = new ConcurrentQueue<TelemetryConnectionState>();
        source.StateChanged += s =>
        {
            states.Enqueue(s);
            if (s == TelemetryConnectionState.Connected) connected.TrySetResult();
        };

        source.Start(new TelemetryOptions("127.0.0.1", server.Port, Passphrase));
        await connected.Task.WaitAsync(Timeout);   // 1 s + 2 s backoff

        Assert.Equal(3, server.CallCount);
        Assert.Contains(TelemetryConnectionState.Disconnected, states);
        Assert.DoesNotContain(TelemetryConnectionState.BadPassphrase, states);
    }

    [Fact]
    public async Task Test_connection_reports_connected_bad_passphrase_or_disconnected()
    {
        await using var server = await FakeServer.StartAsync(Passphrase);
        var port = server.Port;

        Assert.Equal(TelemetryConnectionState.Connected,
            await GrpcTelemetrySource.TestAsync(new TelemetryOptions("127.0.0.1", port, Passphrase), Timeout));
        Assert.Equal(TelemetryConnectionState.BadPassphrase,
            await GrpcTelemetrySource.TestAsync(new TelemetryOptions("127.0.0.1", port, "wrong"), Timeout));

        await server.DisposeAsync();   // hra neběží
        Assert.Equal(TelemetryConnectionState.Disconnected,
            await GrpcTelemetrySource.TestAsync(new TelemetryOptions("127.0.0.1", port, Passphrase), TimeSpan.FromSeconds(5)));
    }

    private static TelemetryStreamResponse Frame(long balance, uint revision, bool withDetails)
    {
        var contract = new ActorContract { Revision = revision };
        if (withDetails)
            contract.Details = new ContractDetails { ContractId = "covalex_local_delivery", Title = "Covalex Local Delivery", GiverName = "Covalex Shipping" };
        return new TelemetryStreamResponse
        {
            Game = new GameFrame { State = GameState.InGame },
            Actor = new ActorFrame { State = new ActorState { UecBalance = balance, TrackedContract = contract } }
        };
    }

    /// <summary>Minimální napodobenina služby hry: ověří hlavičku a pošle připravené framy, pak drží stream otevřený.</summary>
    private sealed class FakeServer : IAsyncDisposable
    {
        private WebApplication? _app;
        private int _callCount;

        public string Expected { get; private init; } = "";
        public int Port { get; private set; }
        public BlockingCollection<TelemetryStreamResponse> Frames { get; } = new();
        public ConcurrentQueue<StatusCode> FailFirstCallsWith { get; } = new();
        public ConcurrentQueue<string> CalledMethods { get; } = new();
        public string? LastAuthorization { get; private set; }
        public int CallCount => _callCount;

        public static async Task<FakeServer> StartAsync(string passphrase)
        {
            var server = new FakeServer { Expected = "Bearer " + passphrase };
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0, o => o.Protocols = HttpProtocols.Http2));
            builder.Services.AddGrpc();
            builder.Services.AddSingleton(server);
            var app = builder.Build();
            app.MapGrpcService<FakeTelemetryService>();
            await app.StartAsync();
            server._app = app;
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            server.Port = new Uri(address).Port;
            return server;
        }

        public async Task StreamAsync(IServerStreamWriter<TelemetryStreamResponse> writer, ServerCallContext context)
        {
            Interlocked.Increment(ref _callCount);
            CalledMethods.Enqueue(context.Method.Split('/')[^1]);
            LastAuthorization = context.RequestHeaders.GetValue("authorization");
            if (FailFirstCallsWith.TryDequeue(out var status)) throw new RpcException(new Status(status, "not now"));
            if (!string.Equals(LastAuthorization, Expected, StringComparison.Ordinal))
                throw new RpcException(new Status(StatusCode.Unauthenticated, "bad passphrase"));
            try
            {
                foreach (var frame in Frames.GetConsumingEnumerable(context.CancellationToken))
                    await writer.WriteAsync(frame);
            }
            catch (OperationCanceledException) { /* klient se odpojil */ }
        }

        public async ValueTask DisposeAsync()
        {
            if (_app is null) return;
            var app = _app;
            _app = null;
            Frames.CompleteAdding();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try { await app.StopAsync(cts.Token); } catch (OperationCanceledException) { }
            await app.DisposeAsync();
        }
    }

    /// <summary>
    /// Ručně svázaná služba (aplikace generuje jen klienta) – stejný tvar jako generovaný kód: základ s virtuální
    /// metodou a implementace. Váže se pouze TelemetryStream; kdyby klient zavolal TriggerGameAction nebo
    /// ListTriggerableActions, dostane UNIMPLEMENTED.
    /// </summary>
    [BindServiceMethod(typeof(FakeTelemetryServiceBase), nameof(Bind))]
    public abstract class FakeTelemetryServiceBase
    {
        private static readonly Method<TelemetryStreamRequest, TelemetryStreamResponse> StreamMethod = new(
            MethodType.ServerStreaming, "sc.game.telemetry.v1.GameTelemetryService", "TelemetryStream",
            Marshallers.Create(m => m.ToByteArray(), TelemetryStreamRequest.Parser.ParseFrom),
            Marshallers.Create(m => m.ToByteArray(), TelemetryStreamResponse.Parser.ParseFrom));

        public static void Bind(ServiceBinderBase binder, FakeTelemetryServiceBase? service) =>
            binder.AddMethod(StreamMethod, service is null ? null
                : new ServerStreamingServerMethod<TelemetryStreamRequest, TelemetryStreamResponse>(service.TelemetryStream));

        public virtual Task TelemetryStream(TelemetryStreamRequest request,
            IServerStreamWriter<TelemetryStreamResponse> responseStream, ServerCallContext context) =>
            throw new RpcException(new Status(StatusCode.Unimplemented, ""));
    }

    private sealed class FakeTelemetryService(FakeServer server) : FakeTelemetryServiceBase
    {
        public override Task TelemetryStream(TelemetryStreamRequest request,
            IServerStreamWriter<TelemetryStreamResponse> responseStream, ServerCallContext context) =>
            server.StreamAsync(responseStream, context);
    }
}

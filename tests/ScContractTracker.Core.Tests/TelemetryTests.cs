using System.Text.Json;
using Sc.Game.Telemetry.V1;
using ScContractTracker.Core.Localization;
using ScContractTracker.Core.Logs;
using ScContractTracker.Core.Models;
using ScContractTracker.Core.Navigation;
using ScContractTracker.Core.Ocr;
using ScContractTracker.Core.Settings;
using ScContractTracker.Core.Stats;
using ScContractTracker.Core.Telemetry;
using ScContractTracker.Core.Tracking;
using ScContractTracker.Telemetry;
using Xunit;
using ContractDetails = Sc.Game.Telemetry.V1.ContractDetails;
using ContractObjective = Sc.Game.Telemetry.V1.ContractObjective;
using GameState = Sc.Game.Telemetry.V1.GameState;

namespace ScContractTracker.Core.Tests;

/// <summary>
/// Telemetrie hry bez hry: zprávy služby jsou postavené ručně. Žádná fixture neobsahuje skutečné jméno hráče.
/// </summary>
public class TelemetryTests
{
    private const string IdA = "5b2c7f10-1a2b-4c3d-8e9f-0123456789ab";
    private const string IdB = "6c3d8a21-2b3c-4d5e-9fa0-123456789abc";
    private const string PlaceholderHandle = "HANDLE_THAT_MUST_NOT_LEAK";
    private static readonly GameLogParser Parser = new(GameLanguagePack.BuiltIn.English);
    private static readonly DateTimeOffset T0 = new(2026, 9, 20, 18, 0, 0, TimeSpan.Zero);

    // ---------- Pomocné ----------

    private static TelemetryStreamResponse Frame(long balance = 1000, uint? revision = null, ContractDetails? details = null,
        GameState game = GameState.InGame)
    {
        var state = new ActorState { UecBalance = balance, PlayerName = PlaceholderHandle };
        if (revision is { } r)
        {
            state.TrackedContract = new ActorContract { Revision = r };
            if (details is not null) state.TrackedContract.Details = details;
        }
        return new TelemetryStreamResponse
        {
            Header = new FrameHeader { Sequence = 1 },
            Game = new GameFrame { State = game },
            Actor = new ActorFrame { State = state }
        };
    }

    private static ContractDetails Details(string title = "Covalex Local Delivery", string giver = "Covalex Shipping",
        string? objective = "Deliver 1/3 boxes to Everus Harbor", uint done = 1, uint total = 3, long? endsAtMs = null)
    {
        var d = new ContractDetails
        {
            ContractId = "covalex_local_delivery",
            Title = title,
            GiverName = giver,
            ObjectivesCompleted = done,
            ObjectivesTotal = total
        };
        if (objective is not null) d.CurrentObjective = new ContractObjective { Text = objective };
        if (endsAtMs is { } ms) d.EndsAtUnixMs = ms;
        return d;
    }

    private static TrackedContractSnapshot Snapshot(string title = "Covalex Local Delivery", string giver = "Covalex Shipping",
        string? objective = "Deliver 1/3 boxes to Everus Harbor", int done = 1, int total = 3, uint revision = 1,
        DateTimeOffset? endsAt = null) =>
        new(revision, "covalex_local_delivery", title, giver, objective, done, total, endsAt);

    private static string Stamp(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fff") + "Z";

    private static string Accepted(string id, string title, DateTimeOffset t) =>
        $"<{Stamp(t)}> [Notice] <SHUDEvent_OnNotification> Added notification \"Contract Accepted: {title}\" [1] to queue. MissionId: [{id}]";

    private static string Metadata(string id, string record, DateTimeOffset t) =>
        $"<{Stamp(t)}> [Notice] <CContractGenerator> missionId [{id}], generator name [{record}_Gen], contract [{record}]";

    private static string Completed(string id, DateTimeOffset t) =>
        $"<{Stamp(t)}> [Notice] <MissionEnded> mission_id {id} - mission_state MISSION_STATE_COMPLETED";

    private static void Log(ContractTracker t, params string[] lines) =>
        t.ApplyMany(lines.Select(Parser.Parse).Where(e => e is not null)!);

    // ---------- Mapování proto → DTO ----------

    [Fact]
    public void Maps_actor_contract_wallet_location_and_game_state()
    {
        var response = Frame(balance: 123_456, revision: 7, details: Details(endsAtMs: 1_790_000_000_000));
        response.Actor.State.Location = new ActorLocation
        {
            Hierarchy =
            {
                new LocationName { Id = "StantonSystem", DisplayName = "Stanton" },
                new LocationName { Id = "Stanton1", DisplayName = "Hurston" },
                new LocationName { Id = "Stanton1_Lorville", DisplayName = "Lorville" }
            }
        };

        var frame = TelemetryMapper.Map(response);

        Assert.Equal(GameSessionState.InGame, frame.GameState);
        Assert.True(frame.HasActor);
        Assert.Equal(123_456, frame.Balance);
        Assert.Equal(7u, frame.TrackedRevision);
        var d = frame.TrackedDetails!;
        Assert.Equal(7u, d.Revision);
        Assert.Equal("covalex_local_delivery", d.ContractId);
        Assert.Equal("Covalex Local Delivery", d.Title);
        Assert.Equal("Covalex Shipping", d.GiverName);
        Assert.Equal("Deliver 1/3 boxes to Everus Harbor", d.CurrentObjective);
        Assert.Equal(1, d.ObjectivesCompleted);
        Assert.Equal(3, d.ObjectivesTotal);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1_790_000_000_000), d.EndsAt);
        Assert.Equal(["Stanton", "Hurston", "Lorville"], frame.Location!.Hierarchy.Select(p => p.DisplayName));
        Assert.Equal("Stanton1_Lorville", frame.Location.Hierarchy[^1].Id);
        Assert.Equal("Stanton › Hurston › Lorville", frame.Location.DisplayText);
        Assert.Null(frame.QuantumTravel);
    }

    [Fact]
    public void Maps_missing_parts_to_null()
    {
        // Hlavní menu: žádná postava.
        var menu = TelemetryMapper.Map(new TelemetryStreamResponse { Game = new GameFrame { State = GameState.FrontEnd } });
        Assert.Equal(GameSessionState.FrontEnd, menu.GameState);
        Assert.False(menu.HasActor);
        Assert.Null(menu.Balance);
        Assert.Null(menu.TrackedRevision);

        // Hráč nic nesleduje.
        var untracked = TelemetryMapper.Map(Frame());
        Assert.Null(untracked.TrackedRevision);
        Assert.Null(untracked.TrackedDetails);
        Assert.Null(untracked.Location);

        // Revize bez detailů (detaily chodí jen jednou za revizi), kontrakt bez cíle a bez časového limitu.
        Assert.Null(TelemetryMapper.Map(Frame(revision: 3)).TrackedDetails);
        var bare = TelemetryMapper.Map(Frame(revision: 3, details: Details(objective: null))).TrackedDetails!;
        Assert.Null(bare.CurrentObjective);
        Assert.Null(bare.EndsAt);

        Assert.Equal(GameSessionState.Loading, TelemetryMapper.Map(GameState.Loading));
        Assert.Equal(GameSessionState.Unknown, TelemetryMapper.Map(GameState.Unspecified));
    }

    [Fact]
    public void Maps_quantum_travel_only_while_aligning_or_traveling()
    {
        var response = Frame();
        response.Vehicle = new VehicleFrame
        {
            State = new VehicleState
            {
                QuantumTravel = new VehicleQuantumTravel
                {
                    State = QuantumTravelState.Traveling,
                    Destination = new LocationName { Id = "Stanton3", DisplayName = "ArcCorp" },
                    EtaSeconds = 72.4f,
                    RemainingDistanceM = 24_300_000_000
                }
            }
        };
        var q = TelemetryMapper.Map(response).QuantumTravel!;
        Assert.Equal("ArcCorp", q.Destination);
        Assert.Equal(72.4, q.EtaSeconds!.Value, 1);
        Assert.Equal(24_300_000_000, q.RemainingDistanceMeters);

        response.Vehicle.State.QuantumTravel = new VehicleQuantumTravel { State = QuantumTravelState.Idle };
        Assert.Null(TelemetryMapper.Map(response).QuantumTravel);
    }

    [Fact]
    public void Player_name_never_reaches_the_mapped_data()
    {
        var response = Frame(revision: 1, details: Details());
        Assert.Equal(PlaceholderHandle, response.Actor.State.PlayerName);

        var frame = TelemetryMapper.Map(response);
        var json = JsonSerializer.Serialize(frame);

        Assert.DoesNotContain(PlaceholderHandle, json);
        Assert.DoesNotContain("PlayerName", json, StringComparison.OrdinalIgnoreCase);
    }

    // ---------- Jen změny, ne 20 Hz ----------

    [Fact]
    public void Tracked_contract_is_deduplicated_by_revision()
    {
        var changes = new TelemetryChangeTracker();
        var seen = new List<TrackedContractSnapshot?>();
        changes.TrackedContractChanged += seen.Add;
        void Feed(TelemetryStreamResponse r, int times = 1)
        {
            for (var i = 0; i < times; i++) changes.Process(TelemetryMapper.Map(r), T0);
        }

        Feed(Frame(revision: 1));                                  // revize bez detailů → čekáme
        Assert.Empty(seen);
        Feed(Frame(revision: 1, details: Details()));              // detaily „krátce po“ prvním framu
        Feed(Frame(revision: 1), times: 200);                      // 10 s streamu beze změny
        Feed(Frame(revision: 1, details: Details()));              // stejná revize znovu → nic
        Assert.Single(seen);
        Assert.Equal(1u, seen[0]!.Revision);

        Feed(Frame(revision: 2), times: 3);                        // nová revize, detaily ještě nedorazily
        Assert.Single(seen);
        Feed(Frame(revision: 2, details: Details(objective: "Deliver 2/3 boxes to Everus Harbor", done: 2)));
        Assert.Equal(2, seen.Count);
        Assert.Equal(2, seen[1]!.ObjectivesCompleted);

        Feed(Frame(), times: 50);                                  // hráč přestal sledovat → jednou null
        Assert.Equal(3, seen.Count);
        Assert.Null(seen[2]);

        Feed(Frame(revision: 2, details: Details()));              // znovu sledovaný se stejným číslem revize
        Assert.Equal(4, seen.Count);
    }

    [Fact]
    public void Wallet_location_and_game_state_fire_only_on_change()
    {
        var changes = new TelemetryChangeTracker();
        var wallet = new List<WalletSnapshot>();
        var locations = new List<LocationSnapshot?>();
        var states = new List<GameSessionState>();
        changes.WalletChanged += wallet.Add;
        changes.LocationChanged += locations.Add;
        changes.GameStateChanged += states.Add;

        TelemetryStreamResponse At(long balance, string place)
        {
            var r = Frame(balance);
            r.Actor.State.Location = new ActorLocation { Hierarchy = { new LocationName { Id = place, DisplayName = place } } };
            return r;
        }

        for (var i = 0; i < 100; i++) changes.Process(TelemetryMapper.Map(At(1000, "Lorville")), T0.AddMilliseconds(50 * i));
        Assert.Single(wallet);
        Assert.Single(locations);
        Assert.Equal([GameSessionState.InGame], states);

        changes.Process(TelemetryMapper.Map(At(16_000, "Lorville")), T0.AddSeconds(6));
        changes.Process(TelemetryMapper.Map(At(16_000, "Everus Harbor")), T0.AddSeconds(7));
        Assert.Equal([1000, 16_000], wallet.Select(w => w.Balance));
        Assert.Equal(T0.AddSeconds(6), wallet[1].Time);
        Assert.Equal(2, locations.Count);

        // Menu bez postavy: zůstatek 0 se nesmí tvářit jako změna.
        changes.Process(TelemetryMapper.Map(new TelemetryStreamResponse { Game = new GameFrame { State = GameState.FrontEnd } }), T0.AddSeconds(8));
        Assert.Equal(2, wallet.Count);
        Assert.Equal([GameSessionState.InGame, GameSessionState.FrontEnd], states);

        // Nové spojení začíná od nuly.
        changes.Reset();
        changes.Process(TelemetryMapper.Map(At(16_000, "Everus Harbor")), T0.AddSeconds(20));
        Assert.Equal(3, wallet.Count);
    }

    [Fact]
    public void Quantum_travel_is_throttled_to_whole_seconds()
    {
        var changes = new TelemetryChangeTracker();
        var seen = new List<QuantumTravelSnapshot?>();
        changes.QuantumTravelChanged += seen.Add;
        TelemetryFrame Q(double eta) => new() { HasActor = true, QuantumTravel = new QuantumTravelSnapshot("ArcCorp", eta, eta * 1e6) };

        for (var i = 0; i < 20; i++) changes.Process(Q(60 - i * 0.05), T0);   // 1 s letu při 20 Hz
        Assert.InRange(seen.Count, 1, 2);
        changes.Process(new TelemetryFrame { HasActor = true }, T0);
        Assert.Null(seen[^1]);
    }

    [Fact]
    public void Reconnect_backoff_grows_from_1s_to_30s()
    {
        var delays = new List<double>();
        var d = GrpcTelemetrySource.MinBackoff;
        for (var i = 0; i < 7; i++) { delays.Add(d.TotalSeconds); d = GrpcTelemetrySource.NextBackoff(d); }
        Assert.Equal([1, 2, 4, 8, 16, 30, 30], delays);
    }

    // ---------- Párování sledovaného kontraktu s kontraktem z logu ----------

    [Fact]
    public void Tracked_contract_fills_giver_objective_progress_and_deadline_by_title()
    {
        var t = new ContractTracker();
        Log(t, Accepted(IdA, "Covalex Local Delivery [300 Rep]", T0), Accepted(IdB, "Bounty: Nine Tails", T0.AddMinutes(1)));
        var deadline = T0.AddHours(1);

        Assert.True(t.ApplyTrackedContract(Snapshot(endsAt: deadline), T0.AddMinutes(5)));

        var c = t.Snapshot().Single(x => x.Id == IdA);
        Assert.Equal(IdA, t.TelemetryTrackedId);
        Assert.Equal("Covalex Local Delivery", c.Title);
        Assert.Equal("Covalex Shipping", c.Contractor);
        Assert.Equal("telemetry", c.ContractorSource);
        Assert.Equal("Deliver 1/3 boxes to Everus Harbor", c.TelemetryObjective);
        Assert.Equal(1, c.TelemetryObjectivesCompleted);
        Assert.Equal(3, c.TelemetryObjectivesTotal);
        Assert.Equal(deadline, c.Deadline);
        Assert.Null(t.Snapshot().Single(x => x.Id == IdB).TelemetryObjective);

        // Další revize aktualizuje postup; přestane-li hráč sledovat, údaje zůstanou, jen už nejsou „živé“.
        t.ApplyTrackedContract(Snapshot(objective: "Deliver 3/3 boxes to Everus Harbor", done: 2, revision: 2), T0.AddMinutes(9));
        Assert.Equal(2, t.Snapshot().Single(x => x.Id == IdA).TelemetryObjectivesCompleted);
        t.ApplyTrackedContract(null, T0.AddMinutes(10));
        Assert.Null(t.TelemetryTrackedId);
        Assert.Equal("Deliver 3/3 boxes to Everus Harbor", t.Snapshot().Single(x => x.Id == IdA).TelemetryObjective);
    }

    [Fact]
    public void Tracked_contract_matches_by_accept_time_when_log_has_only_the_internal_name()
    {
        var t = new ContractTracker();
        Log(t, Accepted(IdB, "Bounty: Nine Tails", T0.AddMinutes(-30)), Metadata(IdA, "Covalex_Local", T0));

        Assert.True(t.ApplyTrackedContract(Snapshot(), T0.AddSeconds(4)));

        var c = t.Snapshot().Single(x => x.Id == IdA);
        Assert.Equal("Covalex Local Delivery", c.Title);   // interní název nahrazen názvem z telemetrie
        Assert.Equal("Covalex Shipping", c.Contractor);
    }

    [Fact]
    public void Tracked_contract_waits_for_the_log_when_telemetry_is_faster()
    {
        var t = new ContractTracker();

        Assert.False(t.ApplyTrackedContract(Snapshot(), T0));
        Assert.Null(t.TelemetryTrackedId);

        Log(t, Accepted(IdA, "Covalex Local Delivery", T0.AddSeconds(2)));
        var c = Assert.Single(t.Snapshot());
        Assert.Equal(IdA, t.TelemetryTrackedId);
        Assert.Equal("Covalex Shipping", c.Contractor);
    }

    [Fact]
    public void Telemetry_fields_are_not_read_from_ocr_but_description_reward_and_fee_still_are()
    {
        var t = new ContractTracker();
        Log(t, Accepted(IdA, "Covalex Local Delivery", T0));
        t.ApplyTrackedContract(Snapshot(), T0.AddSeconds(5));
        var c = Assert.Single(t.Snapshot());
        Assert.True(c.HasTelemetryDetails());
        Assert.True(ContractTracker.NeedsOcr(c));   // popis a odměnu telemetrie nemá

        t.ApplyMobiGlas(new MobiGlasSnapshot(true, true, [],
            new MobiGlasDetail("Covalex Local Delivery", "Cova1ex Shlpping", 15_000, "Deliver the boxes.",
                ["De1iver boxes to Everus Harbor"], Fee: 500)));

        c = Assert.Single(t.Snapshot());
        Assert.Equal("Covalex Shipping", c.Contractor);
        Assert.Empty(c.Objectives);
        Assert.Equal("Deliver the boxes.", c.Description);
        Assert.Equal(15_000, c.Reward);
        Assert.Equal(500, c.Fee);
        Assert.False(ContractTracker.NeedsOcr(c));  // nic dalšího už OCR dodat nemá
    }

    // ---------- Skutečná výplata ze zůstatku ----------

    [Fact]
    public void Payout_is_the_positive_balance_change_around_completion()
    {
        var t = new ContractTracker();
        t.SetTelemetryOnline(true, T0);
        t.ApplyWallet(new WalletSnapshot(100_000, T0));
        Log(t, Accepted(IdA, "Covalex Local Delivery", T0.AddMinutes(1)));
        t.Update(IdA, c => { c.Reward = 14_000; c.RewardSource = "ocr"; });
        t.ApplyWallet(new WalletSnapshot(99_500, T0.AddMinutes(2)));          // útrata během kontraktu
        var finished = T0.AddMinutes(20);
        Log(t, Completed(IdA, finished));
        t.ApplyWallet(new WalletSnapshot(114_500, finished.AddSeconds(3)));   // výplata
        t.ResolveTelemetryPayouts(finished.AddSeconds(61));
        t.ApplyWallet(new WalletSnapshot(214_500, finished.AddSeconds(90)));  // pozdější příjem už mimo okno

        var c = Assert.Single(t.Snapshot());
        Assert.Equal(100_000, c.BalanceAtAccept);
        Assert.Equal(99_500, c.BalanceAtCompletion);
        Assert.Equal(15_000, c.ActualPayout);
        Assert.False(c.ActualPayoutUncertain);
        Assert.Equal(14_000, c.Reward);          // odměna z OCR zůstává
        Assert.Equal("ocr", c.RewardSource);
        Assert.Equal(15_000, StatisticsService.Overall(t.Snapshot()).TotalActualPayout);
        Assert.Equal(15_000, StatisticsService.Build("x", t.Snapshot()).TotalActualPayout);
    }

    [Fact]
    public void Payout_counts_a_credit_that_arrives_just_before_the_log_line()
    {
        var t = new ContractTracker();
        t.SetTelemetryOnline(true, T0);
        t.ApplyWallet(new WalletSnapshot(1_000, T0));
        Log(t, Accepted(IdA, "Covalex Local Delivery", T0.AddMinutes(1)));
        var finished = T0.AddMinutes(20);
        t.ApplyWallet(new WalletSnapshot(9_000, finished.AddSeconds(-2)));
        Log(t, Completed(IdA, finished));

        Assert.Equal(8_000, Assert.Single(t.Snapshot()).ActualPayout);
    }

    [Fact]
    public void Payout_is_uncertain_when_several_contracts_finish_in_the_window()
    {
        var t = new ContractTracker();
        t.SetTelemetryOnline(true, T0);
        t.ApplyWallet(new WalletSnapshot(50_000, T0));
        Log(t, Accepted(IdA, "Covalex Local Delivery", T0.AddMinutes(1)), Accepted(IdB, "Bounty: Nine Tails", T0.AddMinutes(2)));
        var finished = T0.AddMinutes(20);
        Log(t, Completed(IdA, finished));
        t.ApplyWallet(new WalletSnapshot(65_000, finished.AddSeconds(2)));
        Assert.Equal(15_000, t.Snapshot().Single(x => x.Id == IdA).ActualPayout);   // zatím jediný kontrakt v okně

        Log(t, Completed(IdB, finished.AddSeconds(20)));
        t.ApplyWallet(new WalletSnapshot(90_000, finished.AddSeconds(22)));
        t.ResolveTelemetryPayouts(finished.AddMinutes(5));

        foreach (var c in t.Snapshot())
        {
            Assert.Null(c.ActualPayout);
            Assert.True(c.ActualPayoutUncertain);
        }
        Assert.Equal(0, StatisticsService.Overall(t.Snapshot()).TotalActualPayout);
    }

    [Fact]
    public void No_payout_without_telemetry_coverage_or_outside_the_window()
    {
        // Log přečtený zpětně (telemetrie se připojila až po dokončení).
        var replayed = new ContractTracker();
        Log(replayed, Accepted(IdA, "Covalex Local Delivery", T0), Completed(IdA, T0.AddMinutes(10)));
        replayed.SetTelemetryOnline(true, T0.AddMinutes(11));
        replayed.ApplyWallet(new WalletSnapshot(1_000, T0.AddMinutes(11)));
        replayed.ApplyWallet(new WalletSnapshot(9_000, T0.AddMinutes(11).AddSeconds(5)));
        var c = Assert.Single(replayed.Snapshot());
        Assert.Null(c.ActualPayout);
        Assert.Null(c.BalanceAtAccept);
        Assert.False(c.ActualPayoutUncertain);

        // Přírůstek až 90 s po dokončení.
        var late = new ContractTracker();
        late.SetTelemetryOnline(true, T0);
        late.ApplyWallet(new WalletSnapshot(1_000, T0));
        Log(late, Accepted(IdA, "Covalex Local Delivery", T0.AddMinutes(1)), Completed(IdA, T0.AddMinutes(10)));
        late.ApplyWallet(new WalletSnapshot(9_000, T0.AddMinutes(10).AddSeconds(90)));
        Assert.Null(Assert.Single(late.Snapshot()).ActualPayout);

        // Telemetrie vypadla před dokončením.
        var offline = new ContractTracker();
        offline.SetTelemetryOnline(true, T0);
        offline.ApplyWallet(new WalletSnapshot(1_000, T0));
        Log(offline, Accepted(IdA, "Covalex Local Delivery", T0.AddMinutes(1)));
        offline.SetTelemetryOnline(false, T0.AddMinutes(5));
        Log(offline, Completed(IdA, T0.AddMinutes(10)));
        Assert.Null(Assert.Single(offline.Snapshot()).BalanceAtCompletion);
    }

    // ---------- Poloha ----------

    [Fact]
    public void Telemetry_location_resolves_to_the_innermost_known_place()
    {
        var nav = new NavigationService(LocationDatabase.Load(Path.Combine(AppContext.BaseDirectory, "Assets", "locations.json")));
        LocationSnapshot Loc(params (string Id, string Name)[] parts) => new(parts.Select(p => new LocationPart(p.Id, p.Name)).ToList());

        Assert.Equal("Lorville", nav.ResolveHierarchy(Loc(("StantonSystem", "Stanton"), ("Stanton1", "Hurston"), ("Stanton1_Lorville", "Lorville")))!.Name);
        // Neznámé místo → nejbližší známá úroveň výš; lokalizovaný název → stabilní ID.
        Assert.Equal("Hurston", nav.ResolveHierarchy(Loc(("StantonSystem", "Stanton"), ("Stanton1", "Hurston"), ("x_unknown_cave", "Neznámá jeskyně")))!.Name);
        Assert.Equal("Hurston", nav.ResolveHierarchy(Loc(("Stanton1", "Hurston (lokalizováno)")))!.Name);
        Assert.Null(nav.ResolveHierarchy(Loc()));
        Assert.Null(nav.ResolveHierarchy(null));

        var t = new ContractTracker();
        t.SetTelemetryOnline(true, T0);
        t.ApplyTelemetryLocation(Loc(("Stanton1", "Hurston")), T0);
        Assert.NotNull(t.Player.TelemetryLocation);
        t.SetTelemetryOnline(false, T0.AddMinutes(1));   // po odpojení zpět na odhad z logu
        Assert.Null(t.Player.TelemetryLocation);
    }

    // ---------- Nastavení ----------

    [Fact]
    public void Telemetry_is_off_by_default_and_old_settings_still_load()
    {
        var path = Path.Combine(Path.GetTempPath(), "sct-settings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, """{ "GamePath": "D:\\SC\\LIVE", "OcrEnabled": false }""");
            var s = AppSettings.Load(path);
            Assert.Equal(@"D:\SC\LIVE", s.GamePath);
            Assert.False(s.TelemetryEnabled);
            Assert.Equal("127.0.0.1", s.TelemetryHost);
            Assert.Equal(2942, s.TelemetryPort);
            Assert.Equal("", s.TelemetryPassphraseProtected);
        }
        finally
        {
            File.Delete(path);
        }
        Assert.DoesNotContain("secret", new TelemetryOptions("127.0.0.1", 2942, "secret").ToString());
    }
}

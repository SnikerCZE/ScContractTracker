using ScContractTracker.Core.Logs;
using ScContractTracker.Core.Models;
using ScContractTracker.Core.Telemetry;
using ScContractTracker.Core.Text;

namespace ScContractTracker.Core.Tracking;

// Volitelný zdroj dat: telemetrie hry. Doplňuje kontrakty z Game.logu (sledovaný kontrakt, zůstatek, poloha);
// o stavu kontraktu (přijetí, konec, odhlášení × pád) dál rozhoduje jen log.
public sealed partial class ContractTracker
{
    /// <summary>Okno kolem dokončení kontraktu, ve kterém se přírůstek zůstatku bere jako výplata.</summary>
    public static readonly TimeSpan PayoutWindow = TimeSpan.FromSeconds(60);
    /// <summary>Jak dlouho po přijetí kontraktu se k němu ještě páruje sledovaný kontrakt jen podle času.</summary>
    private static readonly TimeSpan AcceptMatchWindow = TimeSpan.FromSeconds(20);

    // Změny zůstatku v aktuálním spojení (první záznam = výchozí stav po připojení). Jen v paměti.
    private readonly List<WalletSnapshot> _wallet = new();
    private DateTimeOffset? _walletOfflineAt;
    // Dokončené kontrakty, u kterých ještě běží okno pro výplatu: ID → čas dokončení.
    private readonly Dictionary<string, DateTimeOffset> _payoutPending = new(StringComparer.OrdinalIgnoreCase);
    // Sledovaný kontrakt, ke kterému log ještě nenapsal přijetí (telemetrie bývá rychlejší).
    private (TrackedContractSnapshot Snapshot, DateTimeOffset Time)? _pendingTracked;
    private string? _trackedId;

    /// <summary>ID kontraktu, který má hráč ve hře právě sledovaný (null = žádný / telemetrie neběží).</summary>
    public string? TelemetryTrackedId
    {
        get { lock (_lock) return _trackedId; }
    }

    /// <summary>Spojení s telemetrií navázáno / ztraceno. Po ztrátě se živé údaje (poloha, sledovaný kontrakt) zahodí.</summary>
    public void SetTelemetryOnline(bool online, DateTimeOffset now)
    {
        bool changed;
        lock (_lock)
        {
            if (online)
            {
                _wallet.Clear();
                _walletOfflineAt = null;
                changed = false;
            }
            else
            {
                if (_wallet.Count > 0) _walletOfflineAt ??= now;
                // Opakované pokusy o spojení (hra neběží) nesmí pořád dokola překreslovat UI.
                changed = _trackedId is not null || Player.TelemetryLocation is not null;
                _trackedId = null;
                _pendingTracked = null;
                Player.TelemetryLocation = null;
                Player.TelemetryLocationTime = null;
                Player.GameState = GameSessionState.Unknown;
            }
        }
        if (changed) Changed?.Invoke();
    }

    public void ApplyTelemetryGameState(GameSessionState state)
    {
        Player.GameState = state;
    }

    public void ApplyTelemetryLocation(LocationSnapshot? location, DateTimeOffset now)
    {
        lock (_lock)
        {
            Player.TelemetryLocation = location is { IsKnown: true } ? location : null;
            Player.TelemetryLocationTime = Player.TelemetryLocation is null ? null : now;
        }
        Changed?.Invoke();
    }

    // ---------- Sledovaný kontrakt ----------

    /// <summary>
    /// Sledovaný kontrakt z telemetrie (jen při změně revize). Spáruje ho s aktivním kontraktem z logu a doplní
    /// název, zadavatele, aktuální cíl, postup a deadline. null = hráč přestal kontrakt sledovat.
    /// </summary>
    /// <returns>true, když se snímek povedlo přiřadit ke kontraktu.</returns>
    public bool ApplyTrackedContract(TrackedContractSnapshot? snapshot, DateTimeOffset now)
    {
        bool changed, matched = false;
        lock (_lock)
        {
            if (snapshot is null)
            {
                _trackedId = null;
                _pendingTracked = null;
                changed = false;
            }
            else
            {
                changed = MatchTracked(snapshot, now, out matched);
                _pendingTracked = matched ? null : (snapshot, now);
            }
        }
        if (changed) Persist();
        else Changed?.Invoke();
        return matched;
    }

    /// <summary>Log právě ohlásil nový kontrakt → zkusíme k němu přiřadit sledovaný kontrakt, který čekal.</summary>
    private bool RetryPendingTracked(DateTimeOffset time)
    {
        if (_pendingTracked is not { } p) return false;
        if ((time - p.Time).Duration() > PayoutWindow) return false;
        var changed = MatchTracked(p.Snapshot, p.Time, out var matched);
        if (matched) _pendingTracked = null;
        return changed;
    }

    private bool MatchTracked(TrackedContractSnapshot snap, DateTimeOffset now, out bool matched)
    {
        var title = GameLogParser.CleanTitle(snap.Title);
        var active = _contracts.Values.Where(c => c.Status == ContractStatus.Active).ToList();
        bool JustAccepted(Contract c) => (now - c.AcceptedAt).Duration() <= AcceptMatchWindow;

        // 1) Podle názvu. Při více stejných kontraktech vyhrává právě přijatý (hra ho začne sledovat sama),
        //    pak ten už spárovaný, shoda ID definice, podobnost a nakonec novější.
        var c = title.Length == 0 ? null : active
            .Select(x => (x, score: Math.Max(Fuzzy.Similarity(x.Title, title), Fuzzy.Similarity(x.TelemetryTitle, title))))
            .Where(p => p.score >= TitleMatchThreshold)
            .OrderByDescending(p => JustAccepted(p.x) && p.x.TelemetryTitle is null)
            .ThenByDescending(p => p.x.Id == _trackedId)
            .ThenByDescending(p => SameDefinition(p.x, snap.ContractId))
            .ThenByDescending(p => p.score)
            .ThenBy(p => IsStale(p.x))
            .ThenByDescending(p => p.x.AcceptedAt)
            .Select(p => p.x)
            .FirstOrDefault();

        // 2) Podle času přijetí: čerstvý kontrakt, u kterého log zná zatím jen interní jméno (nebo nic).
        c ??= active
            .Where(x => JustAccepted(x) && x.TelemetryTitle is null && (x.Title.Length == 0 || x.Title == x.ContractRecord))
            .OrderBy(x => (now - x.AcceptedAt).Duration())
            .FirstOrDefault();

        matched = c is not null;
        if (c is null) return false;

        var changed = false;
        if (snap.ContractId.Length > 0 && c.TelemetryContractId != snap.ContractId) { c.TelemetryContractId = snap.ContractId; changed = true; }

        if (title.Length > 0)
        {
            // Název z logu je přesný (podle něj se párují notifikace) – telemetrie ho jen doplní nebo aktualizuje svůj dřívější.
            var replaceable = c.Title.Length == 0 || c.Title == c.ContractRecord || c.Title == c.TelemetryTitle;
            if (replaceable && c.Title != title && !c.IsManual("title")) { c.Title = title; changed = true; }
            if (c.TelemetryTitle != title) { c.TelemetryTitle = title; changed = true; }
            changed |= ApplyTags(c, GameLogParser.ExtractTags(snap.Title));
        }

        var giver = snap.GiverName.Trim();
        if (giver.Length > 0 && !c.IsManual("giver") && (c.Contractor != giver || c.ContractorSource != "telemetry"))
        {
            c.Contractor = giver;
            c.ContractorSource = "telemetry";
            changed = true;
        }

        var objective = string.IsNullOrWhiteSpace(snap.CurrentObjective) ? null : snap.CurrentObjective.Trim();
        if (c.TelemetryObjective != objective)
        {
            c.TelemetryObjective = objective;
            changed = true;
            if (objective is not null && _findLocations is not null)
                foreach (var l in _findLocations(objective))
                    if (!c.LocationHints.Contains(l, StringComparer.OrdinalIgnoreCase)) c.LocationHints.Add(l);
        }
        if (c.TelemetryObjectivesCompleted != snap.ObjectivesCompleted || c.TelemetryObjectivesTotal != snap.ObjectivesTotal)
        {
            c.TelemetryObjectivesCompleted = snap.ObjectivesCompleted;
            c.TelemetryObjectivesTotal = snap.ObjectivesTotal;
            changed = true;
        }
        if (c.Deadline != snap.EndsAt) { c.Deadline = snap.EndsAt; changed = true; }

        _trackedId = c.Id;
        return changed;
    }

    private static bool SameDefinition(Contract c, string contractId) =>
        contractId.Length > 0
        && (contractId.Equals(c.TelemetryContractId, StringComparison.OrdinalIgnoreCase)
            || contractId.Equals(c.ContractDefinitionId, StringComparison.OrdinalIgnoreCase));

    // ---------- Zůstatek a skutečná výplata ----------

    /// <summary>Změna zůstatku aUEC z telemetrie.</summary>
    public void ApplyWallet(WalletSnapshot wallet)
    {
        bool changed;
        lock (_lock)
        {
            if (_wallet.Count > 0 && _wallet[^1].Balance == wallet.Balance) return;
            _wallet.Add(wallet);
            // Stačí posledních pár minut; nejstarší ponechaný záznam slouží jako výchozí stav.
            while (_wallet.Count > 2 && _wallet[1].Time < wallet.Time.AddMinutes(-10)) _wallet.RemoveAt(0);
            changed = ResolvePayouts(wallet.Time);
        }
        if (changed) Persist();
    }

    /// <summary>Volá se pravidelně (1× za vteřinu): uzavře okna výplat, kterým už vypršel čas.</summary>
    public void ResolveTelemetryPayouts(DateTimeOffset now)
    {
        bool changed;
        lock (_lock)
        {
            if (_payoutPending.Count == 0) return;
            changed = ResolvePayouts(now);
        }
        if (changed) Persist();
    }

    /// <summary>Zůstatek známý v daném čase; null, když tehdy telemetrie neběžela.</summary>
    private long? BalanceAt(DateTimeOffset time)
    {
        if (_wallet.Count == 0) return null;
        if (_walletOfflineAt is { } off && time > off) return null;
        if (time < _wallet[0].Time.AddSeconds(-5)) return null;
        var balance = _wallet[0].Balance;
        foreach (var w in _wallet)
        {
            if (w.Time > time) break;
            balance = w.Balance;
        }
        return balance;
    }

    private void NoteBalanceAtAccept(Contract c, DateTimeOffset time)
    {
        // Jen u skutečného přijetí – ne když hra kontrakt po přihlášení ohlásí znovu.
        if (c.BalanceAtAccept is not null || (time - c.AcceptedAt).Duration() > TimeSpan.FromSeconds(15)) return;
        c.BalanceAtAccept = BalanceAt(time);
    }

    private void NoteCompletionForPayout(Contract c, DateTimeOffset time)
    {
        // Řádky čtené z logu zpětně (start aplikace, import) telemetrie nepokrývá → bez výplaty.
        if (BalanceAt(time) is not { } balance) return;
        c.BalanceAtCompletion = balance;
        _payoutPending[c.Id] = time;
        ResolvePayouts(time);
    }

    /// <summary>Čas, kdy hra kontrakt dokončila (v ručním režimu čas z logu).</summary>
    private static DateTimeOffset? CompletionTime(Contract c) =>
        c.LogFinishStatus == ContractStatus.Completed && c.LogFinishedAt is { } log ? log
        : c.Status == ContractStatus.Completed ? c.FinishedAt : null;

    private bool ResolvePayouts(DateTimeOffset now)
    {
        var changed = false;
        foreach (var (id, finished) in _payoutPending.ToList())
        {
            if (!_contracts.TryGetValue(id, out var c)) { _payoutPending.Remove(id); continue; }

            var otherFinished = _contracts.Values.Any(o => !ReferenceEquals(o, c)
                && CompletionTime(o) is { } t && (t - finished).Duration() <= PayoutWindow);
            if (otherFinished)
            {
                // Víc dokončení v jednom okně: přírůstek nejde rozdělit → žádná částka, jen příznak.
                if (c.ActualPayout is not null || !c.ActualPayoutUncertain)
                {
                    c.ActualPayout = null;
                    c.ActualPayoutUncertain = true;
                    changed = true;
                }
            }
            else
            {
                long gained = 0;
                for (var i = 1; i < _wallet.Count; i++)
                {
                    var delta = _wallet[i].Balance - _wallet[i - 1].Balance;
                    if (delta > 0 && (_wallet[i].Time - finished).Duration() <= PayoutWindow) gained += delta;
                }
                if (gained > 0 && (c.ActualPayout != gained || c.ActualPayoutUncertain))
                {
                    c.ActualPayout = gained;
                    c.ActualPayoutUncertain = false;
                    changed = true;
                }
            }

            if (now > finished + PayoutWindow) _payoutPending.Remove(id);
        }
        return changed;
    }
}

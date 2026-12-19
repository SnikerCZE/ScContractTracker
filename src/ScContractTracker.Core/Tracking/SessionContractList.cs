using ScContractTracker.Core.Models;

namespace ScContractTracker.Core.Tracking;

/// <summary>
/// Co ukázat v přehledu aktivních kontraktů: aktivní kontrakty a navíc ty, které skončily za běhu aplikace
/// (zůstávají vidět se svým výsledkem, dokud je uživatel nevyčistí nebo aplikaci nezavře). V historii jsou hned.
/// </summary>
public sealed class SessionContractList
{
    /// <summary>Konec starší než tohle je z logu čteného zpětně (start aplikace, import), ne událost „teď“.</summary>
    public static readonly TimeSpan LiveWindow = TimeSpan.FromMinutes(5);

    private readonly HashSet<string> _seenActive = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _kept = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Počet ukončených kontraktů, které v přehledu ještě zůstávají.</summary>
    public int KeptCount => _kept.Count;

    /// <summary>Tlačítko „Vyčistit“: ukončené kontrakty z přehledu zmizí (v historii zůstávají).</summary>
    public void Clear() => _kept.Clear();

    public IReadOnlyList<Contract> Select(IReadOnlyList<Contract> all, DateTimeOffset now)
    {
        foreach (var c in all)
        {
            if (c.Status == ContractStatus.Active)
            {
                _seenActive.Add(c.Id);
                _kept.Remove(c.Id); // log kontrakt znovu oživil
            }
            else if (_seenActive.Remove(c.Id) && EndedJustNow(c, now))
            {
                _kept.Add(c.Id);
            }
        }
        _kept.IntersectWith(all.Select(c => c.Id)); // smazané kontrakty

        return all.Where(c => c.Status == ContractStatus.Active || _kept.Contains(c.Id))
            .OrderByDescending(c => c.AcceptedAt).ToList();
    }

    // Odhlášení ukončí všechny kontrakty naráz – ty v přehledu nenecháváme, herní relace skončila.
    private static bool EndedJustNow(Contract c, DateTimeOffset now) =>
        c.EndReason != "logout" && c.FinishedAt is { } finished && (now - finished).Duration() <= LiveWindow;
}

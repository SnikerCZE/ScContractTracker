using ScContractTracker.Core.Models;
using ScContractTracker.Core.Tracking;
using Xunit;

namespace ScContractTracker.Core.Tests;

public class SessionContractListTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 20, 18, 0, 0, TimeSpan.Zero);

    private static Contract Make(string id, ContractStatus status = ContractStatus.Active, DateTimeOffset? finished = null, int acceptedMinutesAgo = 30) =>
        new() { Id = id, Title = id, Status = status, AcceptedAt = Now.AddMinutes(-acceptedMinutesAgo), FinishedAt = finished };

    private static void Finish(Contract c, ContractStatus status, DateTimeOffset at, string? reason = null)
    {
        c.Status = status;
        c.FinishedAt = at;
        c.EndReason = reason;
    }

    [Fact]
    public void Contract_finished_while_the_app_runs_stays_in_the_overview_until_cleared()
    {
        var list = new SessionContractList();
        var a = Make("a", acceptedMinutesAgo: 30);
        var b = Make("b", acceptedMinutesAgo: 10);
        var old = Make("old", ContractStatus.Completed, Now.AddDays(-1));
        Contract[] all = [a, b, old];

        Assert.Equal(["b", "a"], list.Select(all, Now).Select(c => c.Id));   // stará historie se nezobrazuje

        Finish(a, ContractStatus.Completed, Now);
        Assert.Equal(["b", "a"], list.Select(all, Now.AddSeconds(1)).Select(c => c.Id));   // zůstává na svém místě
        Assert.Equal(1, list.KeptCount);
        // …i dlouho po dokončení
        Assert.Equal(["b", "a"], list.Select(all, Now.AddHours(3)).Select(c => c.Id));

        list.Clear();
        Assert.Equal(["b"], list.Select(all, Now.AddHours(3)).Select(c => c.Id));
        Assert.Equal(0, list.KeptCount);
    }

    [Fact]
    public void Failed_and_abandoned_contracts_stay_too_but_not_those_ended_by_logout()
    {
        var list = new SessionContractList();
        var failed = Make("failed");
        var abandoned = Make("abandoned");
        var logout = Make("logout");
        Contract[] all = [failed, abandoned, logout];
        list.Select(all, Now);

        Finish(failed, ContractStatus.Failed, Now);
        Finish(abandoned, ContractStatus.Abandoned, Now);
        Finish(logout, ContractStatus.Abandoned, Now, "logout");

        Assert.Equal(["abandoned", "failed"], list.Select(all, Now).Select(c => c.Id).Order());
    }

    [Fact]
    public void Ends_replayed_from_an_old_log_are_not_kept()
    {
        // Při startu je kontrakt z uložených dat aktivní; zpětně přečtený log ho ukončí se starým časem.
        var list = new SessionContractList();
        var c = Make("a", acceptedMinutesAgo: 600);
        list.Select([c], Now);

        Finish(c, ContractStatus.Completed, Now.AddHours(-8));

        Assert.Empty(list.Select([c], Now));
    }

    [Fact]
    public void Deleted_and_reactivated_contracts_are_handled()
    {
        var list = new SessionContractList();
        var a = Make("a");
        var b = Make("b");
        list.Select([a, b], Now);
        Finish(a, ContractStatus.Abandoned, Now);
        Finish(b, ContractStatus.Completed, Now);
        Assert.Equal(2, list.Select([a, b], Now).Count);

        // a: log o kontraktu znovu píše → zase aktivní; b: smazán z historie.
        a.Status = ContractStatus.Active;
        a.FinishedAt = null;
        var shown = list.Select([a], Now.AddMinutes(2));
        Assert.Equal("a", Assert.Single(shown).Id);
        Assert.Equal(0, list.KeptCount);
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CSVM.Session.Career;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The economy simulation. It is deterministic, and its report compares the current tunes with those
/// <c>CSVM_TUNES</c> changes (<see cref="TuneOverrides"/>), over the same seeds. <c>scripts/SimulateEconomy.ps1</c> runs it.</summary>
public class CareerSimulationTests
{
    private const int Seeds = 20;
    private const int Weeks = 52;

    private readonly ITestOutputHelper _output;

    public CareerSimulationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void TheSimulation_IsDeterministic()
    {
        var (a, b) = (Run(3, 12), Run(3, 12));
        Assert.Equal(a.Weeks, b.Weeks);
        Assert.Equal(a.Entries, b.Entries);
    }

    [Fact]
    public void TheGang_PlaysTheWholeEconomy()
    {
        var run = Run(5, 12);
        Assert.Equal(12, run.Weeks.Count);
        foreach (var category in new[] { LedgerCategory.ContractFee, LedgerCategory.Ammunition, LedgerCategory.Repair, LedgerCategory.Wages, LedgerCategory.Sale })
        {
            Assert.Contains(run.Entries, e => e.Category == category);
        }
    }

    [Theory]
    [InlineData("FeeScale=0.5")]
    [InlineData("CostScale=2")]
    public void TheScales_ReachTheCareer(string text)
    {
        var changed = CareerSimulation.Run(5, 12, GangSkill.Average, GangSpending.Thrifty, TuneOverrides.Apply(CareerTunes.Default, text));
        var now = CareerSimulation.Run(5, 12, GangSkill.Average, GangSpending.Thrifty);
        Assert.NotEqual(now.Weeks[2].Cash, changed.Weeks[2].Cash);
    }

    [Fact]
    public void TheOverrides_ChangeOnlyTheTunesNamed()
    {
        var tunes = TuneOverrides.Apply(CareerTunes.Default, "SellRate=0.5; UpgradeCosts=9000,22000; WoundedDays=1..2; Collectors=false");
        Assert.Equal(0.5, tunes.Market.SellRate);
        Assert.Equal(new[] { 9000, 22000 }, tunes.Travel.UpgradeCosts);
        Assert.Equal((1, 2), tunes.Crew.WoundedDays);
        Assert.Equal(CareerTunes.Default, tunes with
        {
            Market = tunes.Market with { SellRate = CareerTunes.Default.Market.SellRate },
            Travel = tunes.Travel with { UpgradeCosts = CareerTunes.Default.Travel.UpgradeCosts },
            Crew = tunes.Crew with { WoundedDays = CareerTunes.Default.Crew.WoundedDays },
            Contracts = tunes.Contracts with { Collectors = CareerTunes.Default.Contracts.Collectors },
        });
        Assert.NotEqual(0.5, CareerTunes.Default.Market.SellRate);
    }

    [Theory]
    [InlineData("SelRate=0.5")]
    [InlineData("SellRate")]
    [InlineData("SellRate=half")]
    [InlineData("UpgradeCosts=9000")]
    [InlineData("WoundedDays=3")]
    [InlineData("RocketPrices=3")]
    [InlineData("LegendsOn=true")]
    public void TheOverrides_RefuseWhatTheyCannotRead(string text)
    {
        Assert.Throws<ArgumentException>(() => TuneOverrides.Apply(CareerTunes.Default, text));
    }

    [Fact]
    public void ASimulatedGang_FliesTipsAndCommissions_AndPaysThePlansBills()
    {
        var plan = TuneOverrides.Apply(EconomyPlan.Today, "FameWages=0.01");
        var run = CareerSimulation.Run(5, 26, GangSkill.Average, GangSpending.Thrifty, plan: plan);
        Assert.True(run.Plan.Tips > run.Plan.Commissions);
        Assert.True(run.Plan.Commissions > 0);
        Assert.Contains(run.Entries, e => e.Note == CareerSimulation.BillNote + "fame");
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void TheReport_ComparesTheTunes()
    {
        string? changes = Environment.GetEnvironmentVariable("CSVM_TUNES");
        var report = new StringBuilder();
        var now = All(CareerTunes.Default);
        Write(report, "CURRENT TUNES", now);
        var term = Enum.TryParse<NegotiationTerm>(Environment.GetEnvironmentVariable("CSVM_TERMS"), out var asked) ? asked : NegotiationTerm.Fee;
        string? plan = Environment.GetEnvironmentVariable("CSVM_PLAN");
        if (term != NegotiationTerm.Fee || !string.IsNullOrWhiteSpace(changes) || !string.IsNullOrWhiteSpace(plan))
        {
            Write(report, $"CHANGED: {changes}{(term != NegotiationTerm.Fee ? $" every negotiation point on {term}, none on the fee" : "")} PLAN: {plan}",
                All(TuneOverrides.Apply(CareerTunes.Default, changes), term, TuneOverrides.Apply(EconomyPlan.Today, plan)));
        }

        _output.WriteLine(report.ToString());
        if (Environment.GetEnvironmentVariable("CSVM_ECONOMY_REPORT") is { Length: > 0 } path)
        {
            File.WriteAllText(path, report.ToString());
        }

        Assert.All(now, g => Assert.All(g.Runs, r => Assert.Equal(Weeks, r.Weeks.Count)));
    }

    private static SimulatedCareer Run(ulong seed, int weeks) => CareerSimulation.Run(seed, weeks, GangSkill.Average, GangSpending.Free);

    private static List<(string Name, SimulatedCareer[] Runs)> All(CareerTunes tunes, NegotiationTerm term = NegotiationTerm.Fee, EconomyPlan? plan = null) =>
        (from skill in new[] { GangSkill.Weak, GangSkill.Average, GangSkill.Strong }
         from spending in new[] { GangSpending.Thrifty, GangSpending.Free }
         select ($"{skill.Name}/{spending.Name}", Careers(skill, spending, tunes, term, plan))).ToList();

    private static SimulatedCareer[] Careers(GangSkill skill, GangSpending spending, CareerTunes tunes, NegotiationTerm term, EconomyPlan? plan)
    {
        var runs = new SimulatedCareer[Seeds];
        Parallel.For(0, Seeds, i => runs[i] = CareerSimulation.Run((ulong)i + 1, Weeks, skill, spending, tunes, term, plan));
        return runs;
    }

    // The bills that come whatever the gang flies. Their share of the money in says how hard they press it.
    private static bool Fixed(LedgerEntry e) => e.Category is LedgerCategory.Wages or LedgerCategory.Upkeep or LedgerCategory.Provisions or LedgerCategory.Fuel or LedgerCategory.DebtPayment;

    private static void Write(StringBuilder to, string title, List<(string Name, SimulatedCareer[] Runs)> gangs)
    {
        void Row(string name, Func<SimulatedCareer[], double> value, string format = "N0") =>
            to.AppendLine(name.PadRight(16) + string.Concat(gangs.Select(g => value(g.Runs).ToString(format, CultureInfo.InvariantCulture).PadLeft(16))));

        to.AppendLine().AppendLine($"{title} (mean of {Seeds} careers of {Weeks} weeks)");
        to.AppendLine(string.Empty.PadRight(16) + string.Concat(gangs.Select(g => g.Name.PadLeft(16))));
        to.AppendLine("Cash less debt at week");
        foreach (int week in new[] { 2, 4, 8, 12, 24, 36, 51 })
        {
            Row("  " + week, r => r.Average(c => c.Weeks[week].Cash - c.Weeks[week].Debt));
        }

        Row("Debt at 51", r => r.Average(c => c.Weeks[^1].Debt));
        Row("Arrears, % runs", r => 100.0 * r.Count(c => c.Entries.Any(e => e.Category == LedgerCategory.Arrears)) / r.Length);
        Row("Ended, % runs", r => 100.0 * r.Count(c => c.Finished) / r.Length);
        Row("Sorties a week", r => r.Average(c => c.Weeks[^1].Flown / (double)Weeks), "N1");
        Row("Won, %", r => 100.0 * r.Sum(c => c.Weeks[^1].Won) / Math.Max(1, r.Sum(c => c.Weeks[^1].Flown)));
        Row("Wrecks", r => r.Average(c => c.Weeks[^1].Wrecks), "N1");
        Row("Kills a sortie", r => r.Average(c => c.KillsASortie), "N1");
        Row("Plane pools", r => r.Average(c => c.PlanePools), "N1");
        Row("Planes taken", r => r.Average(c => c.PlanesTaken), "N1");
        Row("Tips flown", r => r.Average(c => c.Plan.Tips), "N1");
        Row("Commissions", r => r.Average(c => c.Plan.Commissions), "N1");
        Row("Liked, % runs", r => 100.0 * r.Count(c => c.Plan.Liked != null) / r.Length);
        Row("  first week", r => r.Where(c => c.Plan.Liked != null).Select(c => (double)c.Plan.Liked!.Value).DefaultIfEmpty(0).Average(), "N1");
        Row("Trusted, % runs", r => 100.0 * r.Count(c => c.Plan.Trusted != null) / r.Length);
        Row("  first week", r => r.Where(c => c.Plan.Trusted != null).Select(c => (double)c.Plan.Trusted!.Value).DefaultIfEmpty(0).Average(), "N1");
        Row("Honoured, % runs", r => 100.0 * r.Count(c => c.Plan.Honoured != null) / r.Length);
        Row("  first week", r => r.Where(c => c.Plan.Honoured != null).Select(c => (double)c.Plan.Honoured!.Value).DefaultIfEmpty(0).Average(), "N1");
        Row("Broker tips bought", r => r.Average(c => c.Brokers.Bought), "N1");
        Row("Broker orders filled", r => r.Average(c => c.Brokers.Orders), "N1");
        Row("Broker likes, % runs", r => 100.0 * r.Count(c => c.Brokers.Liked != null) / r.Length);
        Row("  first week", r => r.Where(c => c.Brokers.Liked != null).Select(c => (double)c.Brokers.Liked!.Value).DefaultIfEmpty(0).Average(), "N1");
        Row("Broker trusts, % runs", r => 100.0 * r.Count(c => c.Brokers.Trusted != null) / r.Length);
        Row("Broker jobs flown", r => r.Average(c => c.Chains.Jobs), "N1");
        Row("Marked targets flown", r => r.Average(c => c.Chains.Marked), "N1");
        Row("  brought home", r => r.Average(c => c.Chains.Met), "N1");
        Row("Agreement signed, % runs", r => 100.0 * r.Count(c => c.Signed != null) / r.Length);
        Row("  first week", r => r.Where(c => c.Signed != null).Select(c => (double)c.Signed!.Value).DefaultIfEmpty(0).Average(), "N1");
        Row("Treasures unsold", r => r.Average(c => c.Brokers.Kept), "N1");
        Row("Fame at 51", r => r.Average(c => c.Plan.Fame));
        Row("Fixed bills, %", r => 100.0 * r.Sum(c => c.Entries.Where(Fixed).Sum(e => -(double)e.Cash)) / Math.Max(1, r.Sum(c => c.Entries.Where(e => e.Cash > 0).Sum(e => (double)e.Cash))), "N1");
        to.AppendLine("Cash a career, by ledger category");
        foreach (var category in Enum.GetValues<LedgerCategory>())
        {
            if (gangs.Any(g => g.Runs.Any(r => r.Entries.Any(e => e.Category == category && e.Cash != 0))))
            {
                Row("  " + category, r => r.Average(c => c.Entries.Where(e => e.Category == category).Sum(e => (double)e.Cash)));
            }
        }

        // The sales by what was sold, read from the ledger's own notes.
        to.AppendLine("Of the sales");
        foreach (var (name, prefix) in new[] { ("salvage", "salvage: "), ("zeppelins", "zeppelin "), ("old hulls", "old zeppelin "), ("treasure", "treasure") })
        {
            Row("  " + name, r => r.Average(c => c.Entries.Where(e => e.Category == LedgerCategory.Sale && e.Note.StartsWith(prefix, StringComparison.Ordinal)).Sum(e => (double)e.Cash)));
        }

        Row("Zeppelins kept", r => r.Average(c => c.Entries.Count(e => e.Note.StartsWith("old zeppelin ", StringComparison.Ordinal))), "N1");
        Row("  bill: fame", r => r.Average(c => c.Entries.Where(e => e.Note == CareerSimulation.BillNote + "fame").Sum(e => (double)e.Cash)));

        Row("Salvage / won", r => r.Sum(c => c.Entries.Where(e => e.Category == LedgerCategory.Sale && e.Note.StartsWith("salvage: ", StringComparison.Ordinal)).Sum(e => (double)e.Cash))
            / Math.Max(1, r.Sum(c => c.Weeks[^1].Won)));
    }
}

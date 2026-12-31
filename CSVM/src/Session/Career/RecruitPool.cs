using System;
using System.Collections.Generic;
using System.Linq;

namespace CSVM.Session.Career;

/// <summary>
/// The port's weekly recruit pool: a few pilots and ground crew, each at the fixed asking wage of
/// <see cref="CrewTunes.WageFor"/>, a Greedy pilot's raised. The pool is pure in the career's seed and the week. A save
/// keeps only which slots were hired, and a hired candidate leaves the pool until the next restock.
/// </summary>
public sealed class RecruitPool
{
    private static readonly CrewRole[] GroundRoles =
        { CrewRole.Mechanic, CrewRole.Quartermaster, CrewRole.Surgeon, CrewRole.Gunner, CrewRole.Navigator, CrewRole.RadioOperator };

    // ⚠ Append only: trait t draws pick.Unit(2 + t), so a reorder rerolls every earlier recruit.
    private static readonly PilotTraits[] Traits =
        { PilotTraits.Gunslinger, PilotTraits.Careful, PilotTraits.Hothead, PilotTraits.Greedy, PilotTraits.Loyal, PilotTraits.RivalAce };

    private readonly List<CrewMember> _slots = new();
    private readonly SortedSet<int> _hired = new();

    /// <summary>This week's candidates not yet hired, in slot order.</summary>
    public IReadOnlyList<CrewMember> Candidates => _slots.Where((_, i) => !_hired.Contains(i)).ToList();

    /// <summary>The slots hired this week, which the save keeps.</summary>
    public IEnumerable<int> HiredSlots => _hired;

    /// <summary>The skill points the gang's fame lifted this week's band by (<see cref="Heat.RecruitLift"/>),
    /// kept within the top skill. The save keeps it, so a reload rolls the same pool.</summary>
    public int SkillLift { get; private set; }

    /// <summary>The week's whole pool by slot, the hired included, as the save writes their files.</summary>
    internal IReadOnlyList<CrewMember> Slots => _slots;

    /// <summary>Rolls the week's pool, replacing what was left. Pure in the seed, the week and
    /// <paramref name="lift"/>, which shifts the recruit band whole, so every draw keeps its value.</summary>
    public void Restock(ulong careerSeed, int week, CareerTunes tunes, int lift = 0)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        _slots.Clear();
        _hired.Clear();
        SkillLift = Math.Clamp(lift, 0, Math.Max(0, CrewMember.MaxSkill - tunes.RecruitSkill.Max));
        var band = (tunes.RecruitSkill.Min + SkillLift, tunes.RecruitSkill.Max + SkillLift);
        for (int slot = 0; slot < tunes.Crew.RecruitPoolSize; slot++)
        {
            // Two streams, so the role and trait draws never share an index with CrewMember.Roll's.
            var pick = CareerDice.For(careerSeed, "recruit-pick", week, slot);
            var role = pick.Unit(0) < tunes.Crew.RecruitPilotShare ? CrewRole.Pilot : GroundRoles[pick.Range(1, 0, GroundRoles.Length - 1)];
            var member = CrewMember.Roll(role, CareerDice.For(careerSeed, "recruits", week, slot), band, tunes, taken: _slots.Select(m => m.Name).ToList());
            if (member.IsPilot)
            {
                for (int t = 0; t < Traits.Length; t++)
                {
                    if (pick.Unit(2 + t) < tunes.Crew.RecruitTraitChance && TraitCount(member.Traits) < tunes.Crew.RecruitMaxTraits)
                    {
                        member.Traits |= Traits[t];
                    }
                }

                if (member.Traits.HasFlag(PilotTraits.Greedy))
                {
                    member.Wage = (int)Math.Round(member.Wage * tunes.Crew.GreedyWageFactor, MidpointRounding.AwayFromZero);
                }
            }

            _slots.Add(member);
        }
    }

    /// <summary>Takes <paramref name="candidate"/> out of the pool; false when it is not one of
    /// this week's candidates still on offer.</summary>
    public bool Take(CrewMember candidate)
    {
        int slot = _slots.IndexOf(candidate);
        return slot >= 0 && _hired.Add(slot);
    }

    /// <summary>Puts <paramref name="member"/> on offer in <paramref name="slot"/> in place of the hand rolled for it
    /// (<see cref="Casting"/>). A slot outside the pool is ignored.</summary>
    internal void Seat(int slot, CrewMember member)
    {
        if (slot >= 0 && slot < _slots.Count)
        {
            _slots[slot] = member;
        }
    }

    /// <summary>Marks saved slots hired; slots outside the pool are ignored.</summary>
    internal void RestoreHired(IEnumerable<int> slots)
    {
        foreach (int slot in slots.Where(s => s >= 0 && s < _slots.Count))
        {
            _hired.Add(slot);
        }
    }

    private static int TraitCount(PilotTraits traits) => Traits.Count(t => traits.HasFlag(t));
}

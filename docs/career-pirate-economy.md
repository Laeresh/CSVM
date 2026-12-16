# Career: a pirate economy (ideas)

Ideas for moving the career from mercenary work to piracy. Provisions, tips, treasure, warned targets, commissions by reputation, brokers, the letter of marque and militia service are built
([`career-mode.md`](career-mode.md)), and nothing else here is. The points under
[Decided](#decided) are settled, and everything else is a proposal. The
salvage points system and the economy simulation (`scripts/SimulateEconomy.ps1`) are in place and
are the tools to test each step.

## Decided

- Reputation alone sets a commission's danger. The region does not.
- Reputation does not decay for now.
- A travelling broker is not shown travelling. Each week it has a chance to stay in its port or turn
  up in another.
- A failed tip warns its target, which makes an ambush on the next tip more likely. It does not cost the broker's
  trust.
- During militia service the gang may still raid for tips, but not against the patron or its allies.
- Provisions are the first captured goods the gang can use. The other goods follow once that system
  has proven itself.
- A tip pays either cash at once or a treasure: a very valuable thing ($15,000 to $30,000) that takes no hold
  space and has to find a buyer through a broker. The captain sells it or keeps it for the collection.
- A career of lawful work only is possible but hard. Side jobs make it easier.

## The problem

The career plays like MechWarrior 5: Mercenaries. An employer pays a fee for nearly every job, the
negotiation is over that fee, and the region sets a job's danger. An air pirate should earn from what
the gang takes: cargo, treasure, captured hulls and ransoms. Paid work stays, but it is rarer and is
earned through reputation.

## What the game already has

Cargo raids and the crate hook, zeppelin captures sold or ransomed, the brig and its ransoms, the
broker and its deals, smuggling runs, recon, goods trading between ports, heat and the law, rival
gangs, standing with factions, the crew's shares, and the Privateer start with its letter of marque.
Most of the ideas below reuse these.

## Two kinds of work

- **Commissions** are paid work from a nation, a corporation, a militia or a broker. A port offers
  one or two at a time, and only from employers who know the gang.
- **Tips** are loot targets. They fill the rest of the board and are the main income early in a
  career.

### Tips

- A tip names what there is to take, not a fee: a rough cargo, the escort, when and where. For
  example, "a Broadway Bomber payroll zeppelin crosses Hollywood on day 9, two fighters escorting".
- Gossip tips are free and vague. A broker's tips cost money up front and are exact.
- Recon becomes scouting: a flight out first firms up a vague tip (the cargo, the escort's size)
  before the gang commits.
- Negotiation points move to tips: a bigger share for the tipster's cut, more detail, or a head start
  on rivals who bought the same tip.

## Reputation decides the commissions

All four rows are built, with the danger at 1 to 2, 2 to 3, 3 to 4 and 4 to 5 skulls. Honoured starts at 85 standing. Only nations
run story chains, and the special contracts of the trusted row are left.

The region no longer sets a job's danger. Each employer's opinion of the gang sets what it offers:

| Standing with the employer | Commissions offered |
|---|---|
| Unknown or neutral | Seldom. 1 to 2 skulls, small fees. |
| Liked | Regularly. Up to 3 skulls, the full fee. |
| Trusted | Up to 4 skulls, a better fee, the employer's special contracts. |
| Honoured | 5 skulls, the best pay, story chains. |

- Reputation alone sets the danger. The region sets who flies there and how rich its traffic is, so a
  tip in a wealthy region carries more loot and a heavier escort.
- A tip's danger shows as its escort ("two fighters", "a gunship and four fighters"), not as skulls
  from the region.
- Both kinds of work move standing. A commission met raises it with the employer. Raiding a
  faction's shipping lowers standing with that faction and raises it with its enemies, so the gang's
  piracy picks its friends.

## Brokers as factions of their own

Built, but for the last point. `career-mode.md` has what each broker trades.

- Each information broker is a faction with its own reputation, apart from the nations.
- Some brokers keep a seat in one port. Others move: each week a roll decides whether the broker stays
  or turns up in another port. Finding a trusted broker again is part of the game, and one that likes
  the gang could say where it goes next.
- A broker's reputation sets the quality of its tips and how far its chains go.
- A broker the gang crosses sells the gang's location to the law or a rival.

### Broker chains

Built: a job or two for a broker that likes the gang (recon, smuggling, rescue, patrol, bounty) leads to a **marked target**, a far richer
haul. `career-mode.md` has the rules. Left for later: a chain whose target waits at another port, and jobs and targets
written for each other, for example steal the ledger, learn the route, then hit the bank zeppelin.

## Where the money comes from

- **Cargo:** crates hooked or captured, sold by port. Each port pays its own price for each good, so
  where the gang fences matters, and goods trading has a purpose.
- **Treasure:** rare, named things kept aboard until a broker finds a buyer. A job of its own could be built round
  one: hook it before it falls into the sea.
- **Captures:** a zeppelin sold or ransomed, as today, now a main income.
- **Ransom:** liners, important passengers, rival aces taken alive.
- **Salvage:** as it is now, the bonus on top.
- **Commission fees:** rarer, earned through reputation.

### Fences

- Pirate ports' fences pay less but ask nothing.
- Lawful ports pay more, but the gang's heat counts against it there. No questions and the law's fee
  still apply when stolen goods are sold in a lawful port.

## New raid types

- **Payroll hit:** a fast courier plane with an escort. Down it over land and recover the strongbox,
  or it is lost at sea.
- **Liner boarding:** force a passenger zeppelin to surrender without wrecking it, so no rockets on
  the hull. Pays in ransoms and valuables.
- **Train robbery:** the train jobs exist. Stop the locomotive and hook the safe car.
- **Rival hideout raid:** hit a rival gang's base for its stash, a revenge loop through the rival
  system.
- **Toll run:** hold a pass or a shipping lane for some minutes and turn back or tax what comes
  through. The pay grows with the time held.
- **Protection:** a town or a company pays the gang weekly not to raid it, until a rival tests the
  gang.

## Who the gang flies for

The community's idea is a choice of jobs inside the career: mercenary, pirate, privateer, private
militia, national militia. The proposal is one agreement the gang can sign, not five classes. Pirate
and mercenary need no agreement, since they are the two kinds of work (tips and commissions) and the
gang can mix them freely.

| Agreement | Signed with | The gang owes | The gang gets |
|---|---|---|---|
| None | nobody | nothing | tips and commissions, every cost its own |
| Militia service | a nation or a company | a number of sorties a month | part of the upkeep |
| Letter of marque | a nation | leave that nation and its allies alone | bounties and prize money |

- The gang holds one agreement at a time. Ending it early costs standing with the patron.
- Private and national militia share the same rules. The patron makes the difference: a nation brings
  its enemies and its law, a company brings its rivals and its cargo to guard.

### Militia service

Built, with the rules in `career-mode.md`. It differs from the plan below in three points: an order pays its full fee, any
commission for the patron counts, and fuel and ammunition are no cheaper. The patron pays half of the bills.

- The gang flies, for example, two sorties every four weeks for the patron. The patron picks from its
  own contracts, at its standing tier's danger, so the gang gives up choice.
- In return the patron pays part of the weekly wages and zeppelin upkeep, and supplies fuel and
  ammunition cheaper in its ports. Service sorties pay a small fee or none.
- The patron's share stays well below the full bill, otherwise lawful work becomes the easy career.
- A missed sortie stops that month's support and costs standing. A second one ends the agreement.

### Privateer

Built: a letter of marque from a nation makes hunting that nation's enemies lawful and paid. `career-mode.md` has the rules. A
liked gang gets one, not only an honoured one. Two points differ from the plan below: an enemy nation's anger shows in its
standing alone, as heat is one number for the whole gang, and trust raises only the bounty. Better hunting grounds and named targets are left.

- **Bounty:** the nation pays for each enemy plane downed and each enemy hull taken or sunk.
- **Prize money:** captured cargo and hulls go to the nation's prize court, which pays a share in its
  ports. That pays less than a pirate fence but draws no heat with the patron.
- Heat rises with the enemy nation only, so its hunters come. The patron's ports stay safe.
- The letter is lost if standing with the patron falls, for example by attacking its allies.
- The privateer climbs the same reputation ladder: more trust brings better hunting grounds, richer
  commissions and named targets.

## Money sinks

### What the simulation shows

Wages, upkeep, fuel and the debt are nearly the same amount for every simulated gang, whatever it
earns. Over a year they take this share of a thrifty gang's income, with every negotiation point on
the fee:

| Gang | Wages, upkeep, fuel and debt |
|---|---|
| Weak | 47 % |
| Average | 18 % |
| Strong | 10 % |

A new flat bill would therefore finish off the weak gang and go unnoticed by the strong one. New sinks
should grow with what the gang owns and earns, and the player should be able to act on them.

### The sinks

| Sink | Today | Proposal |
|---|---|---|
| Debt | $25,000 at 2 % a week, the early pressure | Keep. Later, offer new loans for a module or a plane, so debt is also a tool. |
| Ammunition | Bought into the hold, slug is free | Keep. It already costs a free-spending gang more than any other bill. |
| Wages | Flat, or shares of the take under the Articles | Wages rise with skill and the gang's fame, so a famous crew is dear. |
| Broker tips | One-off deals | Priced as a part of the expected haul, so the price grows with the target. |
| Plane maintenance | Repairs only | A weekly cost for each plane by its airframe's price, so a full hangar is a choice and spare hulls get sold. |
| Zeppelin upkeep | $500 a week plus $150 for each module level | The base comes from the zeppelin's class: 2 % of its price a week keeps the starting Echo at $500 and puts the largest hull at $5,000. It waits for the zeppelin classes and their shipyard. |
| Fuel and lifting gas | Fuel for each travel day | Fuel grows with the engines and the planes aboard. Gas is used up only when cells are hit. |
| Provisions | About $25 a week for each of the crew | Keep. It is a reason to hold cargo, not a real cost. |
| Mooring | None | A weekly fee by the port's wealth, dearer for a gang with heat, free at an owned haven. |

### Supplies: buy them or capture them

The hold already knows ten goods, and all of them can only be sold. Letting the gang use them makes
every captured crate a choice between cash and supplies. Grain and cattle come first, as provisions:

| Goods | Use aboard |
|---|---|
| Grain, cattle | Provisions for the crew |
| Liquor | Raises morale |
| Medicine | Shorter recovery for the wounded |
| Fuel, coal | Travel days |
| Helium | Refills damaged gas cells |
| Machine parts | Cheaper plane maintenance and repairs |
| Munitions | Ammunition for the hold |

## Risk and the shape of a career

- With no fee, a failed raid earns nothing. Its costs must stay readable: ammunition, repairs, fuel
  and the crew's shares of the take.
- Heat is the real price of a big haul: hunters, closed ports and dearer fences.
- Early: mostly tips and small commissions, an uneven and risky income.
- Middle: steady commissions from two or three employers who like the gang, tips on the side.
- Late: rich commissions or a letter of marque, and big hauls from broker chains.

## A possible order

1. Built: tips with a stated haul, treasure, and fees only on commissions.
2. Built: reputation setting commissions in place of the region's threat floors.
3. Built: brokers as factions, one in every port and three travelling, with their own reputation.
4. The payroll hit and liner boarding.
5. Built: broker chains with marked targets.
6. Built: the letter of marque's bounty and prize court.
7. Built: militia service.
8. Plane maintenance and the other sinks, each tested alone. The other usable goods
   follow if provisions work.
9. Protection money and toll runs.

## Testing with the simulation

`SimulateEconomy.ps1` plays the game's own tips, treasures and buyers. `-Plan` lays what is not built yet over them
(plane maintenance, fame in the wages) and lets the gang court an employer (`EconomyPlan` in `CSVM.Tests`).

Cash less debt after a year, for thrifty gangs (20 careers each), and the share of weak gangs that go under:

| Economy | Weak | Average | Strong | Weak gangs lost |
|---|---|---|---|---|
| Commissions only, a fee on every job | $17,000 | $388,000 | $800,000 | 35 % |
| Tips whose haul is worth half a fee | -$9,000 | $328,000 | $870,000 | 65 % |
| Tips whose haul is worth three quarters of a fee | $14,000 | $402,000 | $911,000 | 45 % |
| Tips whose haul is worth one fee | $15,000 | $483,000 | $1,025,000 | 40 % |
| Tips whose haul is worth 1.5 fees | $75,000 | $570,000 | $1,274,000 | 10 % |
| The same, with warned targets and commissions by reputation | $48,000 | $320,000 | $947,000 | 5 % |
| The same, with brokers | $32,000 | $449,000 | $1,014,000 | 20 % |
| **As built**, with broker chains | $34,000 | $431,000 | $1,111,000 | 20 % |
| As built, working toward a letter of marque | $45,000 | $452,000 | $1,042,000 | 25 % |
| As built, working toward militia service | $50,000 | $394,000 | $898,000 | 25 % |
| As built, from a Privateer start | $135,000 | $512,000 | $964,000 | 0 % |
| Brokers without chains, taking every commission first | $47,000 | $407,000 | $883,000 | 25 % |

- **A haul of one fee is enough.** The loot jobs also bring crates, hulls to sell and captives to ransom. A strong gang
  sells about $450,000 of zeppelins a year and ransoms $180,000 of captives.
- **Treasure is a real but not a dominant income.** It brings a weak gang $27,000 a year, an average one $97,000 and a
  strong one $191,000.
- **Average and strong gangs earn more than on commissions alone.** The sinks have to take from the top.
- **Warned targets hardly touch the money.** With an ambush counted as one more skull, the cash of an average or
  strong gang moves by under 4 %, up or down, which is within chance.
- **Commissions by reputation help weak gangs most.** Their 1 and 2 skull jobs are safe income, so 5 % of the weak
  thrifty gangs went under where 45 % did, before brokers. The average gang ended on about a third less.
- **Brokers help the average gang most.** It buys 17 tips a year, fills 12 orders, and ends on 40 % more. At 15 % of the
  haul a tip is too cheap and the average gang passes $500,000. A broker likes it after about 27 weeks, and 55 % are
  trusted by one within the year.
- **Broker chains are a treat, not an income.** An average gang flies six chain jobs and under three marked targets a
  year, since a broker likes it only after about 27 weeks. A weak gang hardly sees one.
- **A letter of marque is a choice, not a raise.** A thrifty gang that takes nations' commissions first and sails where it is
  liked signs one in 50 to 85 % of careers, after 30 to 36 weeks. An average or strong one ends within 7 % of a raider. Doubling the
  bounty adds $18,000 to $221,000 a year to a Privateer start.
- **An agreement leads to the honoured tier.** From a Privateer start 50 to 70 % of average and strong gangs get there, after
  28 to 39 weeks, but for 10 % of average thrifty ones. Of those in militia service
  25 % of strong thrifty ones do. Raiders and gangs after a letter do not, and at most 15 % of them are trusted anywhere.
- **Militia service suits a weak gang.** It ends $18,000 ahead of a raider. An average or strong one ends 12 to 19 % behind,
  mostly because it flies commissions instead of tips.
- **A Privateer start is the safe start.** No debt and open ports are worth about $90,000 to a weak gang, far more than its bounties.
- **A stranger must be able to sell treasure.** With buyers only from brokers that like the gang, weak gangs sat on
  treasure for 30 weeks and more of them went under.
- **Courting an employer pays off within the year.** Every average thrifty gang that puts commissions first is
  liked, after about 21 weeks, and 35 % are trusted, after about 42. They end on $407,000. A strong gang earns $883,000
  that way against $1,014,000 from raiding.
- **Fame in the wages is the strongest new sink.** At 1 % a point it costs $16,000 a year for a weak gang
  and $35,000 for a strong one. Weak gangs become famous too, so it should start above a fame the weak do
  not reach.
- **Plane maintenance at 1 % of a plane's value a week** costs $8,000 to $20,000 a year.
- **Captured grain and cattle nearly feed a pirate**, who pays $200 to $600 a year for food. A mercenary
  pays $3,000 to $10,000.

Still to answer:

- Whether heat stops a strong gang from running away with the economy.
- Whether the sinks take a similar share of a weak and a strong gang's income.

## Open questions

- How many commissions a port offers at each tier.
- Whether a company may hire the gang as militia in a nation that hunts it.
- Whether several brokers should bid for one treasure at once. Today the one that pays the most brings the offer.

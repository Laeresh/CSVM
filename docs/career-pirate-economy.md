# Career: a pirate economy (ideas)

Ideas for moving the career from mercenary work to piracy. Nothing here is built. The points under
[Decided](#decided) are settled, and everything else is a proposal. The
salvage points system and the economy simulation (`scripts/SimulateEconomy.ps1`) are in place and
are the tools to test each step.

## Decided

- Reputation alone sets a commission's danger. The region does not.
- Reputation does not decay for now.
- A travelling broker is not shown travelling. Each week it has a chance to stay in its port or turn
  up in another.
- A failed tip warns its target: the next attempt meets an extra escort or a higher chance of an
  ambush. It does not cost the broker's trust.
- During militia service the gang may still raid for tips, but not against the patron or its allies.
- Provisions are the first captured goods the gang can use. The other goods follow once that system
  has proven itself.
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

The region no longer sets a job's danger. Each employer's opinion of the gang sets what it offers:

| Standing with the employer | Commissions offered |
|---|---|
| Unknown or neutral | Seldom. 1 to 2 skulls, small fees. |
| Liked | Regularly. Up to 3 skulls, the full fee. |
| Trusted | Up to 4 skulls, a better fee, the employer's special contracts. |
| Honoured | 5 skulls, the best pay, story chains, a letter of marque. |

- Reputation alone sets the danger. The region sets who flies there and how rich its traffic is, so a
  tip in a wealthy region carries more loot and a heavier escort.
- A tip's danger shows as its escort ("two fighters", "a gunship and four fighters"), not as skulls
  from the region.
- Both kinds of work move standing. A commission met raises it with the employer. Raiding a
  faction's shipping lowers standing with that faction and raises it with its enemies, so the gang's
  piracy picks its friends.

## Brokers as factions of their own

- Each information broker is a faction with its own reputation, apart from the nations.
- Some brokers keep a seat in one port. Others move: each week a roll decides whether the broker stays
  or turns up in another port. Finding a trusted broker again is part of the game, and one that likes
  the gang could say where it goes next.
- A broker's reputation sets the quality of its tips and how far its chains go.
- A broker the gang crosses sells the gang's location to the law or a rival.

### Broker chains

- A job for a broker (recon, a courier run, a smuggling delivery, getting someone out) pays little or
  nothing. It unlocks a **marked target**: a richer haul only the gang knows about.
- A chain runs two or three steps, for example steal the ledger, learn the route, then hit the bank
  zeppelin. Each step pays a little, and the last one pays big.

## Where the money comes from

- **Cargo:** crates hooked or captured, sold by port. Each port pays its own price for each good, so
  where the gang fences matters, and goods trading has a purpose.
- **Treasure:** small, valuable crates (bullion, bonds, jewels) on payroll and bank zeppelins and
  armoured transports. Board the hull after it surrenders, or hook the crate before it falls into the
  sea.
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

- The gang flies, for example, two sorties every four weeks for the patron. The patron picks from its
  own contracts, at its standing tier's danger, so the gang gives up choice.
- In return the patron pays part of the weekly wages and zeppelin upkeep, and supplies fuel and
  ammunition cheaper in its ports. Service sorties pay a small fee or none.
- The patron's share stays well below the full bill, otherwise lawful work becomes the easy career.
- A missed sortie stops that month's support and costs standing. A second one ends the agreement.

### Privateer

A letter of marque from a nation makes hunting that nation's enemies lawful and paid.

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
| Zeppelin upkeep | $500 a week plus $150 for each module level | Steeper at the upper module levels. |
| Fuel and lifting gas | Fuel for each travel day | Fuel grows with the engines and the planes aboard. Gas is used up only when cells are hit. |
| Provisions | None | One stock for food and water, see below. |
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

- Provisions are one stock, with a weekly use by crew size. Food and water apart would double the
  bookkeeping for the same decision.
- In port, missing provisions are bought at payday at the port's price, so a forgetful player is not
  punished. On a trip the gang lives from the hold.
- Short rations lower morale each week. They never kill anyone.
- A port that grows grain sells it cheap, so provisioning gives another reason to pick a port.

## Risk and the shape of a career

- With no fee, a failed raid earns nothing. Its costs must stay readable: ammunition, repairs, fuel
  and the crew's shares of the take.
- Heat is the real price of a big haul: hunters, closed ports and dearer fences.
- Early: mostly tips and small commissions, an uneven and risky income.
- Middle: steady commissions from two or three employers who like the gang, tips on the side.
- Late: rich commissions or a letter of marque, and big hauls from broker chains.

## A possible order

1. Tips with a stated haul, cargo sold by port, and fees only on commissions. This turns cargo raids
   and captures into the main income and reuses most of what exists.
2. Reputation tiers setting commissions in place of the region's threat floors.
3. Brokers as factions, seated or travelling, with their own reputation.
4. Treasure crates, the payroll hit and liner boarding.
5. Broker chains with marked targets.
6. The letter of marque's bounty and prize money.
7. Militia service.
8. Provisions, then plane maintenance and the other sinks, each tested alone. The other usable goods
   follow if provisions work.
9. Protection money and toll runs.

## Testing with the simulation

The simulated gang needs to learn each step before it can judge it: taking tips, fencing cargo by
port, choosing employers to court, and, for a privateer, which nation to serve. The questions to answer:

- How many weeks a gang needs to reach each reputation tier.
- Whether a weak gang lives on tips before commissions come.
- Whether a privateer's prize money and bounties keep up with a pirate's fence.
- Whether heat stops a strong gang from running away with the economy.
- Whether a gang doing only lawful work survives, and how many side jobs make it comfortable.
- Whether the sinks take a similar share of a weak and a strong gang's income.

## Open questions

- How a broker's tips are priced, and how much of a haul the tipster's cut takes.
- How many commissions a port offers at each tier.
- How long a warned target stays warned.
- How many sorties militia service asks for, and how much of the bill the patron pays.
- Whether a company may hire the gang as militia in a nation that hunts it.
- How many provisions a crew member uses in a week, and how many a crate of grain or cattle holds.

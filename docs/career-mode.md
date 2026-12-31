# Career mode: a pirate air gang on a zeppelin (design concept)

This page is a design concept for an open-ended career mode, in the spirit of a mercenary-company
career: the player runs a pirate air gang from a zeppelin, flies procedurally generated contracts
for money, and spends that money keeping the zeppelin aloft, the crew paid and the planes flying.
No code implements it yet; it is planned as a new milestone after the story campaign. It is a remake-only feature (see "Remake-only rule" in
[`CONTEXT.md`](../CONTEXT.md)): the original has no career mode, so nothing here is a decode, and
every number below is a starting tune for playtesting, not a measurement.

The career is a separate mode beside the story campaign. It reads the same worlds, aircraft,
weapons, AI and zeppelins from the player's own install, and it never edits a campaign profile.

## Contents

- [Pillars](#pillars)
- [The flight](#the-flight)
- [The fantasy](#the-fantasy)
- [The core loop](#the-core-loop)
- [The strategic map](#the-strategic-map)
- [Time and money](#time-and-money)
- [The zeppelin](#the-zeppelin)
- [The crew](#the-crew)
- [The hangar: aircraft, parts and condition](#the-hangar-aircraft-parts-and-condition)
- [Contracts](#contracts)
- [Procedural mission generation](#procedural-mission-generation)
- [Salvage and prizes](#salvage-and-prizes)
- [Standing, heat and the law](#standing-heat-and-the-law)
- [Rival gangs and named aces](#rival-gangs-and-named-aces)
- [Between missions: events](#between-missions-events)
- [Legends: the story campaign on the career's timeline](#legends-the-story-campaign-on-the-careers-timeline)
- [Failure and how a career ends](#failure-and-how-a-career-ends)
- [Career options](#career-options)
- [Co-op](#co-op)
- [Generated worlds (exploratory)](#generated-worlds-exploratory)
- [Screens](#screens)
- [What CSVM already has, and what is new](#what-csvm-already-has-and-what-is-new)
- [Data model sketch](#data-model-sketch)
- [Economy tunes](#economy-tunes)
- [Roadmap](#roadmap)
- [Decisions](#decisions)
- [Open questions](#open-questions)

## Pillars

1. **Every sortie has a cost.** Ammunition, rockets, fuel, repairs and a wounded pilot's absence
   are all paid for. A won fight can still lose money, and the player learns to fly economically.
2. **The zeppelin is home.** It is the hub screen, the thing the player upgrades, and the thing
   enemies come to burn. Losing it ends the career.
3. **The crew are people.** Wingmen have names, skills, wages, grudges and a share of the loot.
   They improve, get hurt, quit, and occasionally mutiny.
4. **The sky remembers.** Standing with each power, heat with the law and rival gangs carry from
   contract to contract, so the generated missions form a story the player authored by choice.
5. **Short sessions, long arcs.** One contract is one sortie of 5 to 15 minutes. A career runs
   for dozens of hours across all five regions.
6. **The captain always flies.** Every sortie is flown by the player as the flight's leader. There
   is no auto-resolve and no sending the gang out alone; a contract the captain cannot fly (wounded,
   no plane) waits or expires.

## The flight

A sortie's player side is **at most four planes**: the captain plus up to three wingmen. Each
wingman seat is filled either by an AI pilot from the gang's roster or by a co-op human (see
[Co-op](#co-op)), in any mix: solo with three AI, host plus one human and two AI, up to four
humans. The cap holds for every job type, base defence included, and is what the opposition budget,
the AI and the frame budget are sized against. A co-op guest left without a wingman seat is the one
exception: it flies a seat added past them (see [Co-op](#co-op)). The gang can own more pilots and planes than four;
the flight check chooses which four go up. The captain always flies seat 1. Each wingman seat names
a plane and a pilot; only a fit pilot can be seated, each in one seat, and a seat with no pilot stays
empty, its plane at home. The check opens on the last sortie's seats while their planes can fly: the
plane the captain last flew on seat 1, then the planes the wingmen flew in their seat order, then
every other fit plane in hangar order. Each plane keeps the pilot who last flew it while they are
fit, then the best remaining fit pilots by the sum of their skills fill the rest.

### Wingman orders

The captain gives orders to the whole flight, not to single wingmen. The controls are four bindable
flight actions: on the keyboard `U`, `I`, `O` and `P`, on a pad the held respawn button (Y, which
only a crashed pilot uses) plus a d-pad direction pressed while Y is held; a direction already held
when Y goes down gives no order ([controls.md](controls.md)).

While Y is held, the captain's HUD shows a d-pad glyph in the lower left, right of the left dial
column: ATTACK up, COVER down, ROCKETS left, ENGAGE right, as the pad binds them. An order's label
flashes for a second when given, then glows while it stands. Attack my target, Cover and Engage
at will replace one another, and COVER glows from the start; ROCKETS glows beside them while Use
rockets stands, and a second Use rockets withdraws it, its label flashing on both presses. While a direction is held with Y, its arm lights brighter than the
standing order's glow. A keyboard order shows the glyph for two seconds. Holding Y shows which
order stands. The orders post no HUD message.

| Order | AI wingmen |
|---|---|
| Attack my target | Switch to the captain's current target, held while it lives; then the normal ranking |
| Cover | Fly escort on the captain and engage whatever attacks them, straying no further than their Talker allows |
| Engage at will | Pick targets by the normal target ranking and leave the formation to chase them |
| Use rockets | Shorten their wait between rocket salvos, spending ordnance faster; the targeting order stands. Given again, it returns them to their normal wait |

Every AI wingman obeys every order after a reaction delay that shrinks with its hidden Talker, from
several seconds at 0 to a fraction of one at 9. Talker also sets how far a Cover wingman
strays from the captain to fight. A Hothead ignores Cover and stays on its current order. A
wingman starts a sortie on Cover, the formation escort; a Hothead starts on Engage at will.

A freed wingman's only leash is its distance from the captain: the AI's own return range from
where a chase began does not apply to it, so a far target is chased through rather than broken off
halfway. Against a ground target the distance is measured over the ground, so a wingman may dive on
a target under a captain flying high. The 20 s chase on a ground target starts counting only once
the wingman is inside its 900 m gun range, so the approach does not use it up. Supply dumps stand on
the enemy team like a mission's own structures, so an Engage at will wingman picks them as well as
the flak.

A wingman whose engine carries nitrous fires it to close on a target it chases from beyond 1000 m,
and asks for its plane's top speed while the boost runs. It lets go inside 500 m, when the target
turns its nose on it, when the chase ends, or when the tank runs dry, then waits 20 s before it may
do so again. A wingman held on the formation station never fires it, and neither does one heading
straight at a target that points back. A rival's pilot in a nitrous build closes the same way.
Campaign and Instant Action AI keep the original's rule and fire nitro only to evade.

### Shot down: the relaunch

Every **human** in the flight (the captain and each co-op guest) has **one relaunch per sortie**.
A relaunch needs the gang's zeppelin on the sortie's map (see [Launch and
recovery](#the-zeppelin)) and a spare plane aboard: a fit plane in the hangar that is not already
flying. The pilot launches from the trapeze in that plane, and its damage and spent stock count
like any other plane's. AI wingmen never relaunch.

The captain's relaunch is offered on the HUD over the crash camera for 10 seconds. The respawn
button opens a short list of the spare planes, headed "Select a plane or fail the mission" with 10
seconds of its own and footed "One relaunch per sortie"; up and down (the arrow keys, the stick
pushed past half its travel, or the pad's d-pad) choose one, and the respawn button, Fire Guns or Fire Rockets
(the pad's A) picks it. The HUD names the picked plane while it is built, then it launches from the
Pandora, the hangar doors and CM01's ride and drop playing as at the start. A respawn button held
through the crash opens nothing until it is let go. The relaunched plane flies slug in its guns and the rockets it keeps on each pylon,
where the hold still covers a full rack after the planes that took off. The injury roll is made at
the down: a badly hurt captain is offered no relaunch, and the injury applies after the sortie,
the worse roll standing for a captain shot down in both planes.

A captain with no relaunch left (already used, no zeppelin on the map, no spare plane, or badly
hurt), or one who lets the offer run out, ends the sortie when shot down, the HUD naming the reason
for a refused relaunch (NO RELAUNCH: THE CAPTAIN IS BADLY HURT, for one): the surviving wingmen
withdraw, taking no more damage and rolling no injury, the contract pays only for objectives
already met, and the captain's injury roll applies.

### The end of a sortie

A sortie ends when every objective is met or the captain is down. The HUD reads MISSION COMPLETED
when the primary was met, MISSION FAILED when it was not, and the captain flies on for Instant
Action's three-second hold before the menu: a won sortie keeps the stick and loses only the
discrete commands, a lost one holds the seat whole. The screen fades to black over the hold's last
half second. The result is settled at the ending, so nothing in the hold (a collision, a crash, a
hit, a kill) changes the pay, the plane reports or the injuries.

Leaving through the pause menu ends the sortie at once and pays for every objective met so far, the
primary and each secondary. A quit before the primary is met is a failed sortie that pays nothing.

## The fantasy

The player inherits a tired cargo zeppelin, two worn fighters, a mechanic who drinks and a debt to
a moneylender who expects weekly payments. Every nation, corporation and militia in the
fractured skies needs pilots who ask no questions. The gang takes their money, picks fights with
their rivals and slowly becomes either a feared pirate fleet, a respected privateer company, or a
wreck at the bottom of the Pacific.

Working title: **Free Skies**.

## The core loop

```
            +------------------------------------------------+
            |                                                |
            v                                                |
   Zeppelin bridge (hub) --> Strategic map: travel to a port |
            |                     (days pass, upkeep paid)   |
            v                                                |
   Contract board --> Negotiate terms --> Flight check       |
                                          (pilots, planes,   |
                                           loadouts)         |
                                              |              |
                                              v              |
                                     Sortie (generated)      |
                                              |              |
                                              v              |
   Debrief --> Salvage --> Repair, refit, hire, upgrade -----+
```

A day is the unit of time. Travel, repair, recovery and refits each cost days, and every week the
ledger pays wages, upkeep and the debt. The calendar moves only when the player asks for days: a
day's wait, a skip to the next event, a sortie or travel. Repairs, refits and recoveries run over
those days, so a grounded plane is mended while the others fly.

**Skip to the next event.** The skip plaque on the Chart and the Timeline passes the days, one at a time through the
normal day, to the first of: a plane leaving the work queue, the hurt captain fit again, or payday (which also restocks every port's shelf, market and recruits). Its label
names the event and the days, for example "SKIP TO PAYDAY (3 DAYS)".

## The strategic map

The map is a new illustrated map of the broken-up continent, drawn by the remake (not the
original's briefing art), with ports as pins and the rivals' last known positions marked. It is
drawn from the nation polygons committed in `CSVM/data/career_nations.json`, which
`scripts/ConvertCareerNations.ps1` converts from the "Borders & Affiliations" folder of the fan
atlas "An Atlas of Shattered States" (`Crimson Skies Timeline.kmz`, a local file that stays out of
the repo); the file's header names the atlas. Each nation is a named list of lat/long rings, so the
career can colour, outline and label it at runtime (standing, heat, a rival's territory). The
Chart's sheet is painted from them by `scripts/PaintCareerChart.py` as a printed political map,
the nations' names on it, over Natural Earth's public-domain coasts and relief, in a plain
latitude/longitude window. The Chart is one
sheet from 179 W to 57 W and 9 N to 55 N, Hawaii in its true place, a degree of longitude drawn three
quarters as long as one of latitude, true near 41 N. The map's
playable regions are the five the
original's worlds cover, each a cluster of **ports**, listed from easiest to hardest:

| Region | Worlds it draws on | Character |
|---|---|---|
| Hawaii | `C3` | Island chains, open sea, naval patrols. The easiest region. |
| Northwest | `C1`, `C1B`, `C1C` | Forests, rivers, rail and logging towns, frequent fog and rain. |
| Hollywood | `C2`, `C2B` | Studios, rich cargo, rich targets, a heavy police presence. |
| Colorado | `C4` | Canyons and mountain rail lines, smuggling country, rival gangs. |
| Manhattan | `C5` | Towers, docks, the highest payouts and the heaviest defences. |

A **port** is a place the zeppelin can moor: a city airfield, a hidden pirate haven, a militia
base or a floating market. Each port has:

- a contract board, whose size and quality depend on the port's type and the gang's standing with
  the port's owner;
- a market, with its own stock of airframes, guns, rockets and armour, refreshed weekly;
- a broker of its own, and in some weeks one travelling through. They sell tips, buy the parts they
  seek, find buyers for treasure, sell a few deals under the market price for a few days and find a
  named part for a markup some days later; a radio operator hears of the deals
  at other ports within the radio's reach;
- a pub where pilots and crew can be hired;
- prices for fuel and repairs, and a **law level** that decides how much heat is tolerated before
  the port closes to the gang.

The ports are data (`CSVM/data/career_ports.json`). A port flies an original chapter's world, one
port per world, or a generated world (later also a designed one) over a chapter it borrows. Barstow,
in the Hollywood region, is the first of the second kind: its board offers only contracts over the
generated Mojave desert, and Hollywood's and Catalina's add one about every sixth offer. Waimea, on
Kauai in the Hawaii region, is the second: its board offers only contracts over the generated
islands (never a coastal variant, since the islands lay an archipelago), and Kapuai's adds one about
every sixth offer, so a new career's first board often shows one. Amarillo, in the Texas Panhandle
and the Colorado region (the nearest region on the map), is the third: its board offers only
contracts over the generated plains (never coastal, since the plains are landlocked), and Sky
Haven's adds one about every sixth offer. It stands in the Republic of Texas, a lawful nation of
the factions table: its law's fee, closure and hunts act there as at any lawful port, and its plains
contracts hire Texas as the home nation. Amarillo sells grain, cattle and helium cheap and pays dear for
machine parts; Sky Haven, the zeppelin haven next door, pays dear for helium, Manhattan for cattle
and Kapuai for grain. Bluefield, in the Pocahontas coalfield and the Manhattan region, is the fourth:
its board offers only contracts over the generated ridge-and-valley country, and Manhattan's adds one
about every sixth offer. It stands in the Confederation of Dixie, a lawful nation of the factions
table whose rival is the Empire State. Bluefield sells coal and liquor cheap and pays dear for medicine
and machine parts; Manhattan, the coal-burning city of the region, pays dear for coal.

The player **chooses the starting region** when the career begins. Each region has a **threat
floor**, the lowest threat rating its tips offer, so a later start region is a harder career,
shown as a difficulty label on the choice, and not a richer start.

### Positions on the map

Every pin on the map (a port, a mission, a generated world) is a latitude and longitude in data,
not a point drawn on the map. The nation polygons are lat/long too, so pins and borders go through
the same projection. The map
and its positions arrive with the zeppelin and travel (roadmap phase 3); the Legends missions take
their pins with Legends (phase 6).

The Legends missions sit on these positions:

| Missions | Place | Position |
|---|---|---|
| CM01-05 | Kapuai Islands (fictional, open ocean south-west of Hawaii) | 12.95 N, 160.43 W |
| CM06 | Astoria, above the clouds at the Columbia mouth (C1C's port) | 46.19 N, 123.83 W |
| CM07-10 | Neah Bay (one map; chosen over Boeing Field because it is on the water) | 48.37 N, 124.62 W |
| CM11-13 | Hollywood | 34.14 N, 118.26 W |
| CM14 | Off Catalina, the open water of the Gemini fight (C2B's port) | 33.34 N, 118.33 W |
| CM15 | Mojave Desert (a point in the desert) | 35.0 N, 117.0 W |
| CM16-19 | Sky Haven | 37.84 N, 107.91 W |
| CM20 | Over the People's Collective, in the clouds | 41.69 N, 101.66 W |
| CM21-24 | Manhattan | 40.77 N, 74.01 W |

Kapuai, Sky Haven, Manhattan, Hollywood and the act route come from the fan atlas's story
placemarks, which are not committed; the other positions are the user's. The atlas puts the Kapuai
Islands at sea, about 0.1 degree south of the Kingdom of Hawaii's polygon, so the map draws them or
their pin sits on empty water, and a port there names its nation explicitly.

### Nations as polygons

The nation polygons are data the career reads, not only artwork. They show the nations on the map,
and they decide who a gang deals with: a port or a mission position resolves to the nation polygon
it lies in (`CareerNations.NationAt`), and that nation is the port's employer or the mission's
opponent. The file keeps the atlas's North American, Central American and Caribbean nations and the
Kingdom of Hawaii, under the atlas's own names, each ring simplified to about 5 km.

### Travel

Travel between two ports in a region costs 1 to 2 days. Travel between regions costs 3 to 6 days
and fuel in proportion. While travelling, a road event can fire (an ambush, a storm, a distress
call, a merchant zeppelin worth boarding).

## Time and money

**The ledger** is the whole economy in one place. Each line is either per sortie, per day or per
week:

| Line | When | Size |
|---|---|---|
| Contract payment | per sortie | the negotiated fee plus bonuses |
| A tip's haul | per sortie | its cash and bonuses, under sales |
| Salvage sales | per sortie | what the player chose to sell |
| Treasure | when a buyer is found | 80 to 125 % of its worth, if the captain sells |
| Ammunition and rockets | when bought | stock bought into the hold at market price |
| Planes and parts | when bought or sold | stock-fitted planes, guns and engines at the catalogue price, sold at 40 %, a plane less its repair quote |
| Repairs | per day of work | per armour unit restored, per destroyed part replaced |
| Fuel | per travel day | scales with the zeppelin's engines and hull size |
| Wages | weekly | each crew member's wage |
| Zeppelin upkeep | weekly | by the class's price and the modules' levels |
| Plane upkeep | weekly | each plane aboard, flown or not, by its price |
| Provisions | weekly in port | the rations the hold lacks, at the port's grain price |
| Mooring fee | weekly | per port, waived at an owned haven |
| Debt payment | weekly | the moneylender's instalment, with interest |

Money is the original's dollar figure, so the hangar's prices stay meaningful: a Warhawk airframe
costs $2,423 and a .50 Barret wing gun $410 (see [`org/hangar.md`](org/hangar.md)). The career's
payouts are set against those prices (see [Economy tunes](#economy-tunes)).

**Provisions are cargo.** Each of the crew, the captain too, eats one ration a week at the payday. A crate of
grain holds 4 rations and one of cattle 10, about $25 a ration. The crew eats the hold's grain first, then its
cattle, and an opened crate's rest keeps. In port what lacks is bought as a bill. Under way it cannot be, and
everyone loses 8 morale. A trip passes at most one payday, every port stocks 4 crates of grain, and the Chart's
tag of a port shows the rations against the crew when the trip would run short. Bought or captured food takes
room in the cargo hold.

**Ammunition is stock.** Rounds and rockets are bought into the hold, the flight check loads them
from the hold, and the debrief returns what was not fired. Slug is never bought: every gun carries it without limit.
Specialist ammunition (armour-piercing, magnesium, dum-dum) and every rocket type are limited by
each market's weekly stock and cost more, so a player hoarding seekers for a bounty fight is
making a real choice, and a market can run out.

**A plane keeps its rockets.** The rocket picked for each pylon stays on the plane through seat
changes on the flight check and from one sortie to the next. Each sortie loads it again from the
hold as a full rack. When the hold cannot fill the rack, the pylon keeps its rocket, shown greyed,
and flies empty; it is never reset to none, and the player can still pick none or another rocket.

## The zeppelin

The zeppelin is the gang's base, its hangar and its last line of defence. It is built from
**modules**, each with three levels. Upgrading costs money and days in a port with a shipyard.

| Module | What it does | Levels |
|---|---|---|
| Hangar deck | Number of aircraft carried | 3 / 5 / 8 |
| Machine shop | Repair speed and the part quality the crew can fit | basic / skilled / master |
| Crew quarters | Number of crew aboard, and morale while aboard | 6 / 10 / 16 |
| Gun deck | The rate of fire of the zeppelin's turrets in a base defence | from the decoded turrets |
| Gas cells | Each gas bag's hp in a base defence | x1 / x1.75 (survives one torpedo) / x1.75 and self-sealing |
| Engines | Travel speed and fuel cost | |
| Radio room | A contract's negotiation points, and with a radio operator aboard the most hidden items (ambush, bonus objectives) the board reveals | 2 / 3 / 4 points; reveals none / one / all |
| Cargo hold | How many crates of cargo can be carried before selling | 4 / 8 / 14 crates |
| Brig | Holds captured pilots for ransom (see [Salvage and prizes](#salvage-and-prizes)) | 2 / 4 / 8 captives |

**The ship is called the Pandora** until the player gives it another name, at any port and free. A
press opens the name box on the Zeppelin tab's heading line to typing, a second press or leaving the
box keeps what stands in it, and Back restores the name it had. The save keeps it as
`zeppelin.name`, a save without one reads as the Pandora, and a change of class keeps it. An emptied
box is the Pandora again. A name is at most 20 characters (`ShipNames.MaxLength`), letters and digits
of any script, blanks, and `-`, `'`, `.` and `&`. `ShipNames.Clean` strips the rest and a leading
"The" wherever a name is typed, loaded or received. In flight the way home's marker reads the name,
"Night Heron Docking Hook".
**The hull is a zeppelin class.** A career starts on Echo, and the save keeps the class beside the
module levels (`zeppelin.class`); a save without one, or naming a class the game no longer ships,
reads as Echo. The class scales three module rows against Echo, rounded half away from zero:
the hangar deck by its plane reserve, the cargo hold by its lift, and the engines' travel days by
Echo's speed over its own. Echo keeps the table above at every level. The row under the Zeppelin tab's
table names the hull; picking it lists what the port's shipyard sells that week on the right page: three
classes (`TravelTunes.ShipyardClasses`), drawn from the port's seed and the week among those with a
plane reserve and never the gang's own. They are priced by size class
(`TravelTunes.ZeppelinClassPrices`), and buying one replaces the hull. A port without a shipyard
lists none.
The list ends on Strafe wires, priced at `TravelTunes.ZeppelinWiresPrice` ($10,000, a first value),
which a shipyard strings around the hull at once and which stay through a change of class. The save
keeps them as `zeppelin.wires`, written only once bought; a save without it has none. A menu sortie
carries them to the moored hull and to a co-op guest (`CareerSortieSpec.ZeppelinWires`); the hull
stands with them where its model holds wire nodes ([zeppelin-classes.md](formats/zeppelin-classes.md#strafe-wires)).
The row under it names the hull's livery; picking it lists the Fortune Hunters' and every faction's
of `career_factions.json` on the right page, and a press paints the hull in it, free and at any
port. A livery brings its faction's kind of pattern mask, its colours and its logo. The save keeps
it as the faction's id (`zeppelin.livery`, `gang` for the Fortune Hunters); a save without one, or
naming a faction the table lacks, reads as the Fortune Hunters'. Where the class lists more than one
paint job for the livery's owner kind, the worn row names the one the hull wears and a press on it
steps to the next; the save keeps the pick as `zeppelin.paint`, a new livery clears it, and a sortie
carries it to the moored hull and to a co-op guest (`CareerSortieSpec.ZeppelinPaint`). Without a
pick the hull wears its owner's paint job, else its kind's first
([zeppelin-classes.md](formats/zeppelin-classes.md#shape), "Which paint job a hull wears").

**The hull's logo** is a choice of its own, free and at any port. The Logo row at the hull row's end
shows the worn one; picking it lists the livery's own, the fifty stock decals and the pictures of
`Mods/Decals` on the right page. A stock decal or a picture is the gang's own mark, so it stays
through a change of class and of livery, and the livery's own is worn again only when it is picked.
The save keeps a stock decal as `zeppelin.logo` and a picture as `zeppelin.logoPicture`; a save with
neither wears the livery's. A picture's 256 texels span 16 m on the smallest class's flank and 36 m on
the largest's (6 and 14 cm each): lettering a tenth of the picture high reads from 30 m on both, with
soft edges on the largest, and from 300 m the logo's shapes and figures read.

| Class | Size | Price | Hangar deck | Cargo hold | Trip days |
|---|---|---|---|---|---|
| Echo | Small | start | 3 / 5 / 8 | 4 / 8 / 14 | x1 / x0.85 / x0.7 |
| Ridgerunner | Small | $40,000 | 6 / 10 / 16 | 3 / 7 / 12 | x1 / x0.85 / x0.7 |
| San Jacinto | Average | $80,000 | 6 / 10 / 16 | 8 / 16 / 28 | x1.12 / x0.95 / x0.78 |
| Sealth | Average | $80,000 | 6 / 10 / 16 | 5 / 10 / 18 | x1.26 / x1.07 / x0.88 |
| Chicago, Stonewall | Large | $150,000 | 16 / 27 / 43 | 7 / 14 / 24 | x1.89 / x1.61 / x1.32 |
| Kyritz | Large | $150,000 | 6 / 10 / 16 | 8 / 17 / 29 | x1.26 / x1.07 / x0.88 |
| Paladin | Large | $150,000 | 18 / 30 / 48 | 7 / 15 / 26 | x1.19 / x1.01 / x0.83 |
| River | Large | $150,000 | 6 / 10 / 16 | 8 / 15 / 26 | x1.27 / x1.08 / x0.89 |
| Zephir | Large | $150,000 | 18 / 30 / 48 | 8 / 17 / 29 | x1.09 / x0.92 / x0.76 |
| Zodiac | Large | $150,000 | 18 / 30 / 48 | 8 / 16 / 28 | x1.10 / x0.94 / x0.77 |
| Imperial | Extra Large | $250,000 | 24 / 40 / 64 | 12 / 24 / 42 | x1.26 / x1.07 / x0.88 |
| Legacy | Extra Large | $250,000 | 24 / 40 / 64 | 12 / 24 / 42 | x1.89 / x1.61 / x1.32 |

A sortie flown from the menu moors the save's class in the Pandora's place, at the mooring record's
seat, on its route and in the save's livery, under the node `gang_<class>`. The launch hangs
the captain on the class's deployed trapeze for two seconds with no film and drops it. Once the
objectives are met, the trapeze stands out for the hookup and takes a gang plane on its approach, which
ends the sortie on the hook with no ferry. Wingmen drop from the class's first hangar bay, one after
another ([Launch and recovery](#the-zeppelin)). Every class the gang can own has a bay. A class with none, as
Hercules, which only `--career-own-zep=` moors, flies its wingmen from the flight's start. The `--career-seed=`
launches name no class and moor the Pandora, whose launch and hookup films play as below.

**The zeppelin can be attacked.** A base-defence sortie happens when a rival gang or a law fleet
catches the gang at a port with high heat, or as a road event. The player defends their own hull
with whatever pilots are fit, while the gun deck fights with the crew assigned to it. The fight
uses the zeppelin systems CSVM already flies (`TurretController`, `ZeppelinDamage`,
`ZeppelinMotion`), with the player's hull on team id `1`. Gas cells lost in the fight must be
repaired before the zeppelin can travel at full speed.

As built in phase 3, the only trigger is a travel ambush. The skip plaque reads FIGHT THE
RAIDERS and opens the briefing for the defence, a contract of no fee at the destination's
threat floor. The gang's zeppelin holds at the mooring with its turrets awake and its broadside stowed,
and the flight launches from it. Two raider waves, bought as a contract's opposition and
carrying torpedoes, come in from opposite sides, the second once half the first is down. A raider,
here and on a client defence or an escort, goes for the defended hull as a Zeppelin vs Zeppelin bot
does: it turns on a gang plane on its tail, else torpedoes a gas bag while a torpedo is ready, else
guns the hull's turrets and engines. Three raiders at most go for one gas bag, turret or plane, so a
larger wave spreads over the hull. On a client defence or an escort a raider with a torpedo
ready presses its run on a gas bag past any plane on its tail, so drawing the raiders off does not keep
the client's hull safe; left alone, a threat 3 raid brings C3's escorted `cargozep1` down in about two
minutes. Every
raider down wins: salvage from the attackers, no pay, no ferry fee. The hull falling, or the
captain down with no relaunch, loses: the raiders plunder a quarter of the cash and the gas cells
are wrecked. A win that cost a gas bag wrecks the cells too. ABANDON on the defence concedes it.
An ambush on a trip to or from a Hawaii port (a crossing) is the same two waves met on the way, over
the open sea of C1C or C2B drawn by its seed, with no zeppelin on the map: the flight starts in the
air, every raider down wins it, the captain down loses it, and the wrecks sink, so it leaves no salvage.
An ambush on a trip into a region whose ports fly a generated biome (the Hollywood region's desert,
the Colorado region's plains, the Manhattan region's ridge-and-valley) is met on the way in the same
way, over a generated world of that biome drawn by its seed. The Northwest, with no biome, keeps the
ambush at the mooring.
A trip's raiders strike at 7.5 % into a threat floor 1 region plus 2.5 % per floor point, plus 5 % for
each pirate gang that dislikes or hates the gang, less the navigator's cut. After their ambush, no
trip's raiders strike for 14 days. The law's hunters on a trip into the hunted region roll apart from
both (#502).
An ambushed trip is held half way (#501). The Chart's zeppelin stops there, the moored note
reads "Under way to" the destination, and FIGHT THE RAIDERS flies the fight. While the trip is held
the gang is between ports: the MARKET and AIRCRAFT tabs are closed, the board and the recruits are
empty, the shipyard refuses, and neither WAIT A DAY nor TRAVEL goes. After the fight, won, lost or
conceded, the skip plaque reads CONTINUE TRAVEL, and the zeppelin glides on and moors. The trip's fuel,
days and mooring were settled at departure as an unheld trip's, so CONTINUE TRAVEL changes nothing but
the hold, and the rail's day counts only the days to the strike until it lands. A save keeps the held
trip's port of departure, days and fuel (`heldFrom`, `heldDays`, `heldFuel`).

**Launch and recovery.** The zeppelin is on the sortie's map **only for jobs near its mooring**.
Then the flight launches from the trapeze, can relaunch from it (see [Shot down: the
relaunch](#shot-down-the-relaunch)) and recovers onto the hook. The launch plays as a mission's
opening film does, letterboxed on its own camera with the plane hanging by its hook, and any key
skips it, dropping the plane at once; nothing fires until the drop. The wingmen drop from the cargo bay
one after another: the first at the start, each later one at least 4 s after the last, the period of five
of the original's nine campaign hulls
([enemy-generators.md](formats/mission-entities/enemy-generators.md#the-generator-cycle)). Until its drop
a wingman is out of play, not drawn and not targeted. A drop also waits while a plane hangs on the
trapeze or a person's plane flies within 150 m of the bay. That hold is a remake-only rule: a class hull's
captain passes under the hangar bay after leaving the trapeze, and the Pandora lets its captain go
straight below the bay. At 125 m/s a plane covers the 150 m while a wingman falls 50 m. Once the objectives are met the
way home marks the docking hook, and the auto-land key docks from inside its sphere. A
pause-menu Restart, even during a crash, puts the sortie back as it was launched. A job far from the mooring starts
in the air at the area's edge, with no zeppelin and so no relaunch; moving the zeppelin closer
first costs travel days. Landing a damaged plane on the hook is a small skill test
that saves the cost of a ferry flight.

**The gang's paint.** Paint is per plane, edited on the refit's paint sheet with the paint system the
hangar already has ([`formats/paint.md`](formats/paint.md)). The sheet's APPLY TO GANG copies the
plane's pattern, colours and shades onto every plane the gang owns, so a flight reads as one gang in
the air; each plane keeps its own decals, and a plane whose airframe cannot wear the pattern takes
the colours alone. No gang livery is stored: a bought plane arrives in stock paint and a salvaged
one in its enemy's paint, until the gang paints it. Rival gangs wear paint of their own, so a third
party in a sortie is told apart at a glance.

**The player's own decals.** The paint sheet's nose, tail and wing boxes list the fifty stock decals
and then the pictures of `Mods/Decals`, as the hangar of Instant Action does. The save holds each
picture itself, once however many planes and hulls wear it: `pictures` at its root maps the SHA-256
of a picture's deflated pixels to those bytes, and a plane's `customDecals` and the hull's
`logoPicture` name the key. A file removed from the folder therefore changes nothing. A save is
untrusted: a text's length is checked before it is decoded, a picture must inflate to exactly
256x256 RGBA8, and at most 256 different ones are read. One that fails leaves the stock decal, never a
refused career. The save's version is unchanged, so a build that does not know the pictures opens the
career with stock decals and the livery's logo. Its next save drops the pictures, and the
`.json.bak` keeps the file before it.

## The crew

### Pilots

The captain is the player's own pilot. The other pilots are wingmen in the flight roster, flown by the AI pilot. Each pilot is rated on the
tabletop game's six pilot stats, 0 to 9, each setting the original AI's stat of the same name:

| Stat | Crew page | Effect in flight |
|---|---|---|
| Constitution | Const | The chance to bail out when downed |
| QuickDraw | Draw | How oblique a shot the pilot takes, and so how many rounds and rockets it spends |
| DeadEye | Eye | Aim error |
| SteadyHand | Hand | The chance to hold its attack when hit rather than break off |
| NaturalTouch | Touch | Which manoeuvres the pilot can fly |
| SixthSense | Sense | The chance to follow a target that evades rather than be stunned, and slightly stronger control inputs |

The original AI's other three stats are hidden: DareDevil (how readily it breaks into a manoeuvre),
StunRecovery (recovering from a hit) and Talker (how often it speaks, and how quickly it answers an
order and how close a Cover escort holds). Each pilot rolls them once when they join, in 3 to 7, and
keeps them for life; the crew page never shows them and nothing trains them. A wingman's stats take
no difficulty shift, as the original's own side never does.

**The captain's stats.** The captain has the same six stats, and no hidden ones, traits or wage. Each
starts at 1. The first four answers of the interview on the captain page give two points each, and the
player places four more, so a captain starts with 18 and with no stat above 6. RANDOM places them too.
They are settled when the career starts, and EDIT changes the name, the picture and the answers but
never a stat. The captain then gains experience and levels as a pilot does and spends the points in
their file, where each stat says what it does for the plane the player flies. A captain made before
there were stats, or never made, has 1 in each until the first edit, which also pays the experience of
every sortie and kill flown so far. A co-op guest sees the captain's stats and raises none of them.

**Stats in the player's hands.** A stat of the captain also improves the plane the player flies, and a co-op
guest flies with the stats of the wingman whose seat they take. An AI wingman and every enemy fly as the
first table says. A 0 is the plane as it is, and each point adds a ninth of the full effect:

| Stat | For the plane a player flies | At 9 |
|---|---|---|
| Constitution | Nitro lasts longer, a crash injures less often, a sonic burst's wash ends sooner | 30 % longer, 30 % fewer, half as long |
| QuickDraw | Guns and rockets fire faster, and so empty sooner | 15 % faster |
| DeadEye | Rounds scatter less, a flash burst's blinding ends sooner | half the scatter, half as long |
| SteadyHand | A hit shakes the plane less, the aim assist settles faster | half the shake, 50 % faster |
| NaturalTouch | Stronger roll, pitch and rudder, a little more top speed | 10 % more torque, 5 % faster |
| SixthSense | A chance to dodge a hit: a gun round does nothing, a rocket or blast half its damage | 20 % |

From 5 points, SixthSense also shows the armour (AP) and hull (HP) of a red target under its name on the
marker, in steps of 50, 25, 10, 5 and 1 percent at 5 to 9, rounded up, a "~" before a rough figure. A
target with no health figure, such as a gun emplacement, shows none. A wingman's Constitution already
decides the bail-out, so it eases no injury for a guest. Traits are not felt. The game option Pilot Stats
turns all of it off, and the host's word holds for every guest.

Pilots gain experience per sortie and per kill. Each level reached gives two stat points, which the
player spends on the crew page one point at a time on the stats of their choice, each level dearer
than the last. Ground crew keep the skill they were hired at. A career saved with the four grouped
skills loads with gunnery as QuickDraw and DeadEye, airmanship as SteadyHand and NaturalTouch, and
nerve as Constitution and SixthSense. Its hidden stats are the ones its four skills gave the AI
(airmanship as DareDevil, nerve as StunRecovery, teamwork as Talker), so the AI flies it on the
stats those skills set, and its banked experience counts toward its first level without buying one. A crew pilot
who defects keeps his six stats and hidden three on the rival's roster, and takes them back if
recruited from the brig. Each pilot also rolls one or two
**traits**: *Gunslinger* (DeadEye and QuickDraw two points higher, up to 9: better aim, more ammunition spent), *Careful* (repairs on their plane
cost less), *Greedy* (wants a bigger share), *Loyal* (never joins a mutiny), *Hothead* (ignores
"Cover"), *Ace of another gang* (comes with a rival's grudge attached).

**Injury and death.** A pilot whose plane crashes rolls against the plane's state and whether they
bailed out. Outcomes are unhurt, wounded (out for days), badly hurt (out for weeks, possibly a
lasting penalty) or killed. A pilot who bails over enemy territory may be captured, which creates
a rescue contract. Whether a pilot bailed is decided once, at the down: a wingman rolls its
constitution chance, the same fact its death cry speaks, and the captain bails whenever shot down
in the air and never when flown into the ground, as the player's eject is authored. The plane's
state is the share of its armour lost in the sortie: half or more counts as shot to pieces, which
worsens the odds. The captain never dies: a killed roll is badly hurt instead. While the captain
is out no contract can be flown (one can still be taken), and the Chart counts the days to fit;
the calendar does not skip ahead. A badly hurt pilot may lose a point of one skill. Wages run
while anyone is out. A surgeon shortens each recovery by skill when the injury is rolled.

### Ground and zeppelin crew

| Role | Effect |
|---|---|
| Mechanic | Repair days and repair cost. A master mechanic can fit rare parts. |
| Gunner | Crews the zeppelin's gun deck in a base-defence sortie, skill decides accuracy |
| Navigator | Travel days, and the chance of avoiding a road ambush |
| Quartermaster | Market prices, both buying and selling |
| Radio operator | Reveals a contract's hidden ambush and bonus objectives, up to the radio room's level |
| Surgeon | Recovery time for wounded pilots |

### Wages, shares and the Articles

At the start of a career, and again at any port, the captain sets the gang's **Articles**: how
the crew is paid.

- **Wages**: a fixed weekly wage per crew member. Predictable, and the crew do not care how rich a
  contract is.
- **Shares**: no wage, but a percentage of every contract payment and salvage sale is split among
  the crew. Each payday the crew weighs what it was paid over the last four weeks against its asking wages. Under 70 %
  costs every member 8 morale, and over 130 % adds 3. The crew page shows the figure.
- **Mixed**: a lower wage plus a smaller share.

**Morale** sits between 0 and 100 for each crew member. It rises with pay, victories, rest and a
well-kept zeppelin, and falls with unpaid wages, wingmen shot down and (more) killed, failed or
dropped contracts, long travel and contracts that break a crew member's own code (some pilots refuse
to strike civilian targets). The crew page names what moved each member's morale last. Low morale lowers
skills in flight; very low morale means the crew member leaves at the next port. When enough of
the crew are angry at once, a **mutiny** event fires, which the captain can talk down, pay off or
fight (a sortie against the deserters stealing two planes).

**Traitors.** Every crew member carries a very small chance of being a traitor in a rival's or the
law's pay, rising as their morale falls. A traitor pilot turns on the flight mid-sortie and flies
as an enemy; a traitor among the ground crew sabotages a plane or tips off an ambush. A traitor
pilot always gives themselves away first with a **radio warning**, a suspicious line on the
mission radio a few seconds before they break formation, so an alert captain can turn first. A
good radio operator can catch the signs before the sortie.

## The hangar: aircraft, parts and condition

**Each plane is an instance**, not a type. It has an airframe, an engine, guns per slot, pylons,
armour per zone and a paint scheme, exactly the record the custom-plane hangar already edits
(`CustomPlaneDef`), plus career state:

- **Condition per armour zone** (nose, tail, left wing, right wing), carried from the sortie: a
  plane that came home with its left wing shredded starts the next sortie that way unless it is
  repaired. The four zone values already exist in the saved-plane record.
- **Damaged parts**: a gun or an engine that took a hit is marked damaged and must be replaced or
  repaired.
- **History**: the pilots who flew it, its kills, the sorties it survived, kept as flavour. A plane
  with a long history earns a name the player can paint on it. There is no airframe wear.

**Parts are stock.** Guns (counted by the barrel, a twin mount being two) and engines are bought
into the hold and fitted in the hangar, rockets loaded from it; removing a part returns it to the
hold. An engine is one of six ids in one of three sizes, the catalogue's three engine bases, and
fits only an airframe of its size. Armour and hardpoints are bought at the catalogue price when fitted. Buying a new plane gives
the type's stock fit in stock paint, as a found plane comes: the stock guns and hardpoints, the
middle engine and the stock armour, charged as the airframe plus those parts. Some of the week's
planes are on offer used instead: the stock fit with one or two of the engine, a gun, an armour zone
or the hardpoints swapped for another part the hangar would fit within the airframe's capacity, and
worn anywhere from nearly new to grounded (armour lost, the engine or guns damaged). A used plane is
priced as a sale prices wear, its value as fitted at the port's buy price less the hangar's repair
quote, but never under a quarter of a new one's price, and is bought exactly as shown. Its fit and wear
roll on a dice stream of their own, and it stays on offer until that port's restock. A plane sells whole
with everything fitted: its catalogue value as built at the sell rate, less the hangar's repair
quote for it, so worn armour and damaged parts cost exactly what mending them would. A wreck whose
quote passes that value sells for nothing, which still frees its place on the deck. Stripping
parts into the hold is the hangar's work, never a sale's.

**REFIT on the Hangar tab opens the refit**: the plane's blueprint on the table and the mechanic's
work order on a clipboard, with every slot's fit, change, hours and cost, the weight against the
capacity and a name box that renames the plane. A slot's row lifts the sheet to its list. The airframe
is locked. The Engine list holds the plane's own engine, none, and each engine in the hold that fits; the gun list per
slot holds its own gun, none, and each calibre single or twinned the hold has the barrels for. A
part taken off goes back to the hold, damaged or whole as it was. A turret slot takes a hold gun at
no charge, the mount coming with the airframe. Each armour press and hardpoint added is charged to
the ledger at the catalogue price, and one taken off refunds nothing; armour never comes off below a
zone's damaged units; the armour and hardpoint presses press the wings' armour together and each
wing's hardpoints apart. The paint sheet steps the pattern, colours and decals, with APPLY TO GANG. A
pick the cash cannot cover, or one that would leave the plane over its weight capacity, is refused and
changes nothing, its reason named in red. Every pick saves at once. BOOK THE WORK returns to the
spread keeping the visit's picks; SCRAP IT and Back return to it with the career put back as it stood
when the refit opened, cash, hold and every plane's paint included.

**A refit takes time.** BOOK THE WORK keeps the visit's parts fitted and its money spent, and
the work to fit them grounds the plane until done. Each change has fixed work hours ("Economy
tunes", Refit): a swap takes one and a half times a fit into an empty slot, a part taken off half,
and paint nothing. The hours join the plane's place in the work queue, after any repair queued
there. SCRAP IT and Back undo the hours with the rest of the visit.

**Repairs and refits share one work queue.** Every repair and refit is a work order in the queue
the player orders on the Hangar tab (queue a plane or, with QUEUE ALL, every worn one; move a plane
up or to the front; drop it), worked in that order. A worn plane the cash cannot repair, while
another can fly, names that beside its QUEUE. A repair splits
into fixes (the engine, each damaged armour zone, each damaged gun), each costing work hours. Each
day's hours go down the queue, so several small fixes finish in one day. With a fit mechanic aboard
the hours are the mechanics', faster in port for its better facilities (one and a half times, twice
at a shipyard port) and at their own pace on a trip; each fix is charged when done at less than the
yard's price. Without one the port's crew works the queue at a fixed pace while moored, each fix
charged when done at the yard's price, and nothing is done on a trip. A queued plane cannot fly
until its last fix is done or it leaves the queue. A plane queued for a refit alone keeps its
damage until a repair is queued too; dropping the repair keeps the refit queued. A sale takes a
plane out of the queue. A plane whose last pilot is Careful repairs for less either way.

**Markets have stock and availability.** The airframe table already carries an availability
value per airframe, which sets how often a market offers it. A port's region and owner skew the
stock (Hollywood has the fast fighters, Colorado has heavy turret planes and black-market
ordnance), and high standing with the owner unlocks the better shelf.

## Contracts

A **contract** is one job from one employer. The board shows the employer, the job type, the
region and port, the **threat rating** (one to five skulls), the base fee and the days until the
offer expires.

### Employers

| Employer | Offers | Standing effect |
|---|---|---|
| Nations | Patrols, escorts, strikes on smugglers and pirates | Legal work, lowers heat |
| Corporations | Cargo escort, competitor sabotage, recovery of stolen goods | Neutral |
| Militias | Raids on other militias, base defence | Raises one militia, lowers its enemy |
| Underworld brokers | Smuggling, heists, kidnappings, prize captures | Raises heat, pays best |
| Rival gangs | Temporary truces, shared heists that may be betrayals | Changes the rival's attitude |

### Tips and commissions

An offer is either a **commission**, paid work with a fee, or a **tip**, a target worth robbing. The employer's
standing sets the share of its offers that are commissions: none while it is hated or disliked, 25 % neutral, 35 %
liked, 45 % trusted, 60 % honoured. All other offers are tips. An air race, a unique contract, an event's sortie and a
wingman's rescue are never tips.

A commission is as dangerous as its employer trusts the gang to be, whatever the region: 1 to 2 skulls from a neutral
employer, 2 to 3 from one that likes it and 3 to 4 from one that trusts it, which also pays 15 % more.
An honouring one, from 85 standing, hires for 4 to 5 skulls and pays 30 % more. A tip's danger
is its region's, up to 5 skulls. THE JOB names the most skulls a friendly employer hires for.

- A tip names a job with something to take: a cargo raid, a zeppelin assault, a strike, a smuggling run or a train
  attack. An offer that rolled another job takes one of these that its world can fly.
- It pays no fee. A met primary brings its **haul**, which is worth one fee of the job at its skulls. A strike's haul lies in
  its targets: each one destroyed, flak aside, is an equal share, and the HUD says how much is taken. A strike left early
  pays what was taken; the captain shot down loses it. Every other job pays all or nothing. The crates, the
  captured hull and the captives come on top. The secondaries and the bonus objectives pay a share of the haul.
- It comes from a person, not a faction: a dock worker, a barman, a released prisoner. A tip bought from a broker or got
  from a chain names the broker or the patron.
- One enemy of the target, which the offer does not name, may hear of a met tip. It gains 0 to 5 standing, the lower of
  two rolls, so mostly 0 to 2; the debrief names it when it gains. A failed or abandoned tip costs none. The target
  loses its 6 from any met job. A tip has no employer, so it hides no double-cross and brings no support flight.
- Only Salvage and No questions can be negotiated, since nobody pays a fee or the costs.

A failed tip **warns its target** for 4 weeks. While it stands warned, a tip on it has a 70 % chance of an ambush by
the target's planes, against 20 % otherwise. The board and the briefing say so with no radio aboard, and the debrief
says until when. Bringing home a tip on that target ends the warning. An abandoned tip warns nobody, and paid work on
the target is not affected.

A tip on a hull or a train may carry a **treasure** instead of cash, from 2 % of them at one skull to 25 % at five. It is a
named thing worth $15,000 to $30,000. It takes no room in the cargo hold and is listed on the Hangar page's TREASURE leaf, beside the hold's, with those the captain refused to sell as the collection. It can
only be sold through a broker. On an arrival and on a payday there is an even chance that a broker in port
has found a buyer for one of them, and an event asks whether to sell it or keep it for the collection. A
treasure that was kept is not asked for again for 8 weeks. Every number is a provisional tune.

### Brokers

Every port has a broker of its own, and three more travel. Each week a traveller has an even chance to move on to
another port, never one where another traveller is. Each broker is a faction with its own reputation, shown on the
Standing page once met. All they trade is on the MARKET tab's BROKER filter.

| The broker | A port's own | Travelling |
|---|---|---|
| Dislikes the gang | trades nothing | trades nothing |
| Neutral | one tip a week with a quarter more haul, two orders for parts, treasure buyers at 60 % of the usual offer, searches | two tips a week with half more haul, orders, deals, treasure buyers at 69 %, searches |
| Likes it | also deals, and treasure buyers at the full offer | deals 10 points cheaper, treasure buyers at 115 % |
| Trusts it | its tip has half more haul | its tips have twice the haul, and it says where it is next week |

- **Tips** cost a quarter of what their haul is worth. A bought tip goes on the port's contract board until it expires.
- **Orders:** each broker seeks one to three guns of one calibre and one engine a week, and pays 80 % of the catalogue
  price for them, where the port pays 40 %. Damaged parts count, at half that.
- **Trust** grows by 3 for a filled order, a treasure sold, a bought tip brought home and a broker's commission
  completed. A failed commission costs the port's own broker's trust; a failed tip costs none.
- **Chains:** a broker that likes the gang has an even chance each week to put a job on the port's contract board: a
  recon, a smuggling run, a rescue, a patrol or a hit on an ace (a bounty), each as likely where the port's world
  flies it. It pays half the usual fee. Each job completed puts the next one up, against the same faction, and the last step is a **marked target**: a tip with twice the usual haul
  and treasure chance for every step of the chain. A broker that likes the gang runs two steps, one that trusts it
  three. Each step brings the broker's trust. A nation that honours the gang runs one of three steps in its own ports,
  against one of its enemies or rivals. Its jobs are of 4 and 5 skulls at its full fee, and each step brings its standing 3. A job failed, abandoned or left to expire ends the chain. Rivals never
  take a step.
- The Chart names a travelling broker at its port only for a gang it trusts.

Every number is a provisional tune.

### The letter of marque

A nation that likes the gang offers it a letter of marque, as an event on arriving in one of its ports or on a payday there.
A declined offer comes again after 8 weeks, and a press on the nation's row on the Standing page asks for it at once. The
gang holds one agreement at a time, a letter or militia service (below), and a Privateer start holds its region's nation's.

- **Enemies** are the nation's enemies and rival nations in `career_factions.json`, the pirate gangs among them.
- **Bounty:** $100 for each enemy plane the gang shoots down, $150 from a nation that trusts it and $200 from one that honours it, whoever the job is for and
  whether or not it succeeds. A met zeppelin assault that does not capture the hull pays ten planes' bounty.
- **Prize court:** it keeps a quarter of a tip's haul and of a captured zeppelin's price when the target is an enemy. Crates,
  treasure, salvage and ransoms of captives stay the gang's.
- **Heat:** an attack on an enemy draws none, but broker's, pirate's and smuggling work still does. The nation's ports charge
  no law fee and never close.
- **The end:** a job against the nation ends the letter and costs 30 standing past the usual loss. Giving it back, from the
  Standing page, costs 15. A nation that comes to dislike the gang takes it back.

The contract board names the bounty and the court's share on a job the letter covers, and says which job ends it. Every
number is a provisional tune.

### Militia service

A company, a security company or a militia that likes the gang hires it as militia from any port, and a nation does in its
own ports, as the other answer to its letter's offer. It is offered and asked for as a letter is.

- **Pay:** half of the weekly wages and zeppelin upkeep, on each payday before the bills.
- **Orders:** each week the patron puts an order on the board of the port the gang is in: a patrol, an escort, a client
  or ground defence, a recon or a bounty, against a pirate gang it counts as an enemy where it has one. An order is as
  dangerous as the patron's other commissions and pays the same, but brings 3 standing.
- **Quota:** two commissions a term, orders or any other paid work for the patron. A term is four weeks, the first one three
  to four, and ends on a payday. The Chart counts it.
- **A short term** costs 10 standing and stops the pay for the next one. A second in a row ends the service.
- **The end:** as with a letter, a job against the patron costs 30 standing, and leaving costs 15.

Every number is a provisional tune.

### Job types

| Job | Sortie | Built on |
|---|---|---|
| **Cargo raid** | Raid a cargo zeppelin flying its record's route on the enemy team, with an escort on a ring about its start: C3's `cargozep1`, and on every other world a Cargo class ([Hulls in job slots](#hulls-in-job-slots)) on the route of the hull that world offers: C2's `cargozep2`, C5's `cargozep3`, else `multiplayer1zep` (C4's cargo hulls are friendly). Kill its engines, or its escort and half its engines, until it strikes its colours. The cargo zeppelin has eight engines that can die, four turrets and five gas bags, of which three must survive; Chicago has sixteen engines, no turret and four gas bags; Liberty twelve engines, eighteen turrets and three gas bags, of which two must survive. Then board it from astern under its crane hook (see [Salvage and prizes](#salvage-and-prizes)): the boarding is the one primary and takes its crates (two plus one per contract skull, each of a goods kind drawn alone) and its crew as captives, never the hull. Bringing it down takes nothing and fails the raid. Pays the fee band; the hull costs 10,000 of the opposition budget, and its escort is never fewer than the contract's skulls plus one | the zeppelin assault's template and B13's boarding |
| **Zeppelin assault** | Bring down a warship on Instant Action's `multiplayer1zep` record, which every world's `IA1` authors with three cannons a side: that hull itself or a warship class ([Hulls in job slots](#hulls-in-job-slots)), flying its record's route on the enemy team with an escort on a ring about its start; the reserve stands in for its hangar's launches. Its gun ports open once a gang plane is within its `cannon_fire_range` (3,000 m): the broadside runs out, so its cannons can be shot, and holds its fire, since a broadside fires at zeppelins alone. Its turrets are awake from the start. The hull is marked as Instant Action labels it ("Enemy Zeppelin", "Disable Engines"). Every cannon down is a secondary; the hull down on its gas bags (torpedoes only) or the hull boarded at its crane hook, or at its cargo bay where it has none, once it strikes its colours (every engine dead, any gun, or its escort down with half its engines; see [Salvage and prizes](#salvage-and-prizes)) is the primary and wins it. Pays the fee band times 1.4; the hull costs 10,000 of the opposition budget, and its escort is never fewer than the contract's skulls plus one | `zeppelin_run`'s target, the decoded zeppelin systems |
| **Prize capture** | Cripple a target zeppelin or transport and board it by ladder; the prize is towed home and sold or kept | the ladder switch |
| **Escort** | Keep a client's zeppelin alive as it flies its record's route on the player's team, against the client defence's two raider waves on torpedoes. The hull is picked as the client defence's is, flying its record's route. Won when the hull is still flying 4 minutes in, or once every raider of both waves is down; lost unpaid when it falls at half its gas bags down, rounded up, or the captain is down with no relaunch. Pays the fee band times 1.3. No train: C1's and C4's trains run on an authored track animation the career does not drive | the client defence's raid and hull rule, the hull flying its own net |
| **Strike** | Destroy listed ground targets: depots, flak, bridges, a rail yard | mission targets and destructibles |
| **Patrol** | Fly a route of waypoints and deal with whatever is there | AI nets, enemy generators |
| **Bounty** | Find and kill the contract's rolled ace, who leads an escort bought from the budget the ace leaves along a patrol route; the ace is the primary, the escort a secondary. Pays the fee band times 1.1 | the career's enemy spawn with the ace's skills, name, militia paint and the `Ace` flag |
| **Smuggling run** | Pass three or four checkpoints in order to the drop, the last a pirate base where one stands free on the world (the plains), inside a clock of the route at 60 m/s plus 60 s, under a ceiling 120 m over the ground under the plane the whole way. Every plane a person flies is watched, a co-op guest's included, and no AI wingman's. The first 15 s after a plane's launch are not watched, and the HUD warns of the ceiling at the drop. After that, more than 3 s over it in a row, under a red HUD warning, raises an alert; the plane must drop back under before it can raise another. The whole threat budget is a patrol held back until the first alert, which then hunts the plane that raised it; there is no flak and no first wave. Each alert cuts the fee by a fifth, never below two fifths of it. Every checkpoint is a primary, and reaching the drop in time wins it; downing the patrol is not asked. Lost unpaid when the clock runs out or the captain is down with no relaunch. A tenth of a broker's offers become smuggling runs on a dice stream of their own, on every world with a target model. Pays the fee band times 1.45, and a won run draws 5 heat over a broker's 10 | the recon's checkpoints, ceiling and marker, the reserve wave held on a trigger of its own |
| **Recon** | Pass two to four checkpoints in order, each a zone within 400 m of its middle on the ground plane and under a ceiling 150 m over the ground there, then fly 2 km clear of the last. The checkpoints stand on the world's landmarks and settlements, else its ground, spaced and reached as a multi-site strike's sites and flown nearest first from the launch. The threat budget buys flak at the checkpoints and fighters asleep in nets, one net 1.5 to 2 km off each checkpoint on the side away from the route, each plane circling its spawn point. A net wakes once a gang plane comes within 1 km of its middle, 500 m for a plane under the checkpoint ceiling over its ground, and the HUD reads SPOTTED!. A woken fighter more than 3 km from its net breaks off, flies back to it asleep and can wake again. Flown low along the route, a recon can be passed unseen. The checkpoint marker stands on the ground at its middle, its ceiling unchanged. Every figure is a provisional tune. Every checkpoint and the leaving are primaries; downing the enemy is not asked. Lost unpaid when the captain is down with no relaunch. A tenth of the board's offers become recons on a dice stream of their own, on every world with a target model (C1, C2, C3, C4, C5 and the generated biomes'). Pays the fee band, as a patrol | the waypoint patrol's route and marker, the strike's site spacing and flak, the CTF defender's tether as the nets' leash |
| **Rescue** | Reach a downed pilot's site and hold it against a client defence's two raider waves while a pickup plane lands, waits 20 s on the ground and leaves. The site is a generated world's pad, or on a chapter's world a land candidate the suites measured, whose ground holds a landing run on one of 24 headings: a level, clear 60 m rollout centred on it, a flare leg under the glide, an approach that clears the ground by 30 m tapering to the flare from a start at most 400 m up, and a take-off run with room to climb. A world with no such site offers no rescue. The pickup (the gang's starter airframe, on the gang's team) waits inert until the site is reached, comes in 5 s later from 600 m out on the run's heading, and is driven by the generator take-off run's path follower at 35 m/s: down to a flare 8 m over touchdown, onto the ground, rolled out at taxi speed to the stop, then off down the run's final leg, where it accelerates and climbs and is handed to its pilot holding a course away. Won when the pickup is 1.2 km clear of the site, lost when it or the captain is shot down, or when no pickup can come (its plane does not spawn or the built ground holds no run). The board converts 4 % of its offers on a stream of their own at 1.3 times the fee band. A wingman who bails out of a crashed plane on a board contract over a world offering rescues is down behind the lines and off the roster. One in five of them (a roll of their own, keyed by the contract and the wingman) gets a rescue of no fee over that contract's world, posted on the moored board for 4 days, which no rival takes; the rest leave the crew, the debrief reading "lost". Won, he returns; lost, abandoned, expired or still unflown 7 days after he went down, he leaves the crew and his rescue is withdrawn | `PathFollower`, the career's raid waves |
| **Train defence** | Keep a client's train (a locomotive and five cars of our rolling stock, on the player's team) running its route on a generated world's rail against two raider waves on their stock fit, the second once half the first is down; the raiders go for its nearest car. Won as it reaches the end of its run, four to eight minutes on (a longer route starts the train under way, that far before its end), or with every raider down; lost with its locomotive. Offered only at a port whose biome has a train world (`TrainWorlds`), and flown over one of them | `Train`, the generated rail and rolling stock |
| **Train attack** | Stop an enemy train (the coal train with two gun cars, on the enemy team) on its run over a generated world's rail. It runs under a zeppelin assault's escort ring and reserve, the escort topped up to the threat plus one. A four-barrel car behind the locomotive and a big flak car ahead of the caboose fire on the captain. Won as its locomotive dies, lost as the train reaches the end of its run, four to eight minutes on. Destroying the other cars pays nothing. Offered as the train defence is | `Train`, the generated rail and rolling stock, the flak battery |
| **Base defence** | Defend the gang's own zeppelin against two raider waves after an ambush on a trip (no fee) | the career's two waves, the second at half the first down; raiders on torpedoes |
| **Client defence** | Defend a client's zeppelin, held at its record's position on the player's team, against two raider waves, the second once half the first is down, raiders on torpedoes. The client's hull stands on the world's friendly or cargo record (C3 `cargozep1`, C4 `cargozep2`, C5 `workersvoyagezep`), else on `multiplayer1zep`'s, and is a Cargo or Passenger class or that world's own hull ([Hulls in job slots](#hulls-in-job-slots)), in the employer's colours. Won with every raider down, paying the fee band times 1.3; lost unpaid when the client's hull falls, at half its gas bags down rounded up (3 of 5, 5 of 9 on C5) whatever its record's own threshold, or the captain is down with no relaunch. The gang's cash and gas cells are untouched | phase 3's base defence with the client's hull in place of the gang's |
| **Ground defence** | Defend a client's ground site against two raider waves on their stock fit (HE rockets and guns), the second once half the first is down. The site is a strike's cluster drawn within 800 m: two to five supply dumps on the player's team, with the flak a strike would buy at that threat (C1, C3 and C4 ship a gun) as the client's own, free to the raid. The gang's rounds never damage the site. The raiders rank their own targets with the site's buildings favoured and stay on them while the gang is in reach. Won with every raider down; lost unpaid when more than half its dumps fall (2 of 2, 2 of 3, 3 of 4, 3 of 5), or the captain is down with no relaunch. Offered where a strike is (C1, C2, C3, C4, C5), never with an ambush. Pays the fee band times 1.3 | the strike's cluster and placer on the player's team, the client defence's raid |
| **Air race wager** | The whole wing flies a shipped Stunt Race course against three rival bots of the threat's skill (threat 1 and 2 novices, 3 and 4 veterans, 5 aces) in a 5-minute window: the captain in its own plane, each co-op guest in the wingman's seat it took, and each other wingman as a bot of the rivals' skill in its plane's airframe. The flight check takes the stake before the launch, in $500 steps from $500 up to the cash on hand, never over $5,000. The purse pays by the best place any wing member holds with a finished run at the race's end: first four times the stake, second twice, third the stake back. The captain's crash or quit before the race's end ends it at once and loses the stake, since no place is final until the end. A guest who disconnects keeps its finished run on the board, and it counts for the wing. Under Ironman a quit stays the saved launch's failure. A tenth of the offers at a port of C1, C1B, C2, C3, C4 or C5, or of a biome some course was laid over, become air races on a dice stream of their own, each the world owner's, with no fee, target or terms. The course is drawn by the contract's seed from the world's shipped courses (C3 has two), and a biome port's from the courses over its biome's worlds (`GeneratedRaceCourses`), flown at a rolled time ([Time of day](#time-of-day)). A race moves no standing, heat, flier or plane damage, and dropping one costs no standing. Its Restart is a career sortie's, offered only under second chances, and its best times are not kept in the stunt scores. `--career-job=air-race` ([cli.md](cli.md)) flies the same race from the command line, for the fresh gang, over any chapter or generated world with a course. It has no stake and no debrief, so the captain's crash does not end it: the plane respawns and races on. On a co-op host the host settles the race, each guest's run reaching it through the network race | the stunt race, its course runner and bots |
| **Duel** | An honour challenge: the captain alone against the contract's rolled ace, 2 km apart head-on, guns only (each co-op guest flies beside the captain against an ace of its own, see [Co-op](#co-op); the AI wingmen stay aboard and the captain's rockets on their racks); no relaunch, and losing pays nothing. Pays the fee band times 1.2 | Instant Action's `dogfight_ace` as the precedent, the career's enemy spawn as the single bot |
| **Exhibition** | A unique contract's stunt show: fly the world's `IA1` danger zones in any order, all of them one primary, while the studio's two camera autogyros fly alongside on the gang's team and the preset's waves try to spoil it. The fee and 3 fame are paid by the share of zones flown, a met primary or not. A zone counts once one person has flown through both its gates; the gang's people share the zones flown, an AI wingman flies none, and a down drops a half-flown zone but no flown one. Offered only as a unique contract, a stunt preset's or a scenario's | Instant Action's `stunt_flying` zones, the camera plane's escort |

### Jobs about a set piece

A generated world may hold a dam, a cargo harbour, a militia fort or its biome's ruin
([`generated-biomes.md`](generated-biomes.md)), at most one of each. At a biome port, three in ten paid strikes,
ground defences, recons and patrols are about one (`ContractTunes.SetPieceChance`, provisional). A tip never is. The offer then flies a world known to
hold it (`SetPieceWorlds`), and its story, briefing and markers name it. It is still the same job at the same fee.

| Piece | Strike and ground defence | Recon and patrol |
|---|---|---|
| Dam | the powerhouse, the transformer yard and the pylons; the wall cannot be destroyed | the first checkpoint, or the loop the patrol flies |
| Harbour | the steamers and the oil tanks | the same |
| Fort | the magazine and the barracks | the same |
| Ruin (mission, temple, grain town or ironworks) | never | the same |

The piece's own buildings are the targets, so nothing else is placed but the flak a strike or a defence buys. A fort has
eight guns of its own, which stand in for that flak at its price. They fight for whoever holds the fort: against the gang
on a strike, against the raiders on a ground defence. On every other job, over the same world, they stay silent, and no
building of a piece is a target.

### Hulls in job slots

A cargo raid's transport, an escort's and a client defence's client, and a zeppelin assault's target
fly the chapter record the job borrows, its route, pose and team. The hull on it is a zeppelin class
([zeppelin-classes.md](formats/zeppelin-classes.md)) picked by `HullChoice`, or the world's own hull.
A raid takes the Cargo role, an escort and a client defence Cargo or Passenger (Luxury Passenger
counts), an assault the warship of its threat band: threat 1 Patrol, 2 Frigate, 3 Destroyer, 4 and 5
Battleship. A role with no class takes the nearest warship role that has one, the heavier first. The
contract seed draws among the role's classes on its own dice stream, preferring a class whose
journal nation is the slot owner's (the employer for a client, the target for an enemy hull). The
world's own hull is one more candidate at a class's weight where the slot has one: a client on a
world's own record and every assault target. C3's cargo raid always keeps `cargozep1`. With no class
the slot keeps the borrowed hull. A scenario's zeppelin `type` names the class outright. A class
hull is painted in the owner's colours and boards at its crane hook; its hangar bays launch nothing
in a job. The bands and the fallback are provisional tunes.

**Every contract's hull has a name of its own** (`ShipNames`), rolled from the contract's seed on the
`ship-name` dice stream, so a replay and every machine of a co-op sortie name it alike and no other
draw moves. The pool is the slot owner's in `CSVM/data/career_ship_names.json`: a nation's, or the
faction kind's (corporations, security companies, militias, pirate gangs), 24 names each, written for
the remake. A client and an enemy that share a pool never share a name. A scenario's `name` on the
zeppelin beats the roll, so a story can use one ship again. The board's story, the briefing, the
HUD's lines in flight, a prize's marker, its rows on the debrief and the Zeppelin tab, and its sale in
the ledger all name the ship. The class stays where the class is what matters: the shipyard's list
and the Hull row. A recorded voice line names no ship, nor does its subtitle.

A story names the ship once, through the pool's `{ship}` slot ("the {ship}"): the client's or the
enemy's hull on a contract about one, the merchant's in an event, and the gang's own ship in a base
defence, an ambush or the bounty hunters' raid. With no names file it reads "the zeppelin", as the
HUD's lines do. An ambush at sea is fought without the zeppelin, and some of its stories name none.

### Traffic

A sortie's world carries one or two extra zeppelins (`Traffic`, `CareerDirector.TrafficHulls`) on
the catalogue's zeppelin routes that no slot and no mooring flies, one route each. The contract seed
picks the count, the routes, the classes and the colours on its own dice stream. A hull is a civil
class (Cargo, Passenger or Luxury Passenger), or a warship one time in four. Three in four wear the
nation of the port the contract is offered at, on that nation's classes where it has any; the rest
wear another nation's or a corporation's colours. Both shares are provisional tunes. A traffic hull
is a complete class hull on the shared runtimes, named `traffic<index>_<class>`, and flies on the
neutral team: nobody targets it and it targets nobody. The first damage a player's round deals it
moves that hull, its pools and its turrets to the enemy team, wakes its turrets and engages its broadside for the rest
of the flight; the other traffic stays neutral. Its hangar bays launch nothing. Shooting traffic
costs no reputation and raises no bounty. A co-op sortie carries no traffic, since the turn to
hostile is not sent to a guest, and a `--det` sortie carries it only with `--traffic`. Free flight
carries traffic the same way from the menu's Free Flight or with `--traffic` ([cli.md](cli.md)).
A campaign mission never does.

### Unique contracts

From 10 fame, the board of each original port offers its world's Instant Action Table of Contents
presets as unique contracts, marked with the preset's name, one at a time and last on the board,
until each is taken once. Taking one flies it, whatever comes of the sortie. The preset's type
picks the job: an ace's duel a duel against the rolled ace, a squadron a patrol, a zeppelin run a
zeppelin assault, a stunt preset an exhibition. The preset's waves are the enemies by aircraft, skill
and militia, each wave in its own militia's paint, the first wave at the start and every later one the
reserve, in once half the first is down. A unique flies as the preset sets it up: no rolled weather,
night, ambush, bonus or third party. The briefing names the preset and each wave, and a win costs
every wave's militia its standing. The threat is the waves' value in skulls, five for an ace's duel, and the fee is the middle of that
band times the job's factor and 1.5. A generated world's port offers none. Every number is a
provisional tune.

### Negotiation

Before accepting, the captain spends **negotiation points** across three terms. Every contract
offers 2 points, and the Radio room adds 1 per level above 1; a tip takes them on Salvage and No questions alone; standing with the employer adds more
in a later phase. The terms are fixed with the accepted contract, saved with it, and applied at the
debrief:

- **Fee**: each point adds a tenth of the base fee to the fee a met primary pays. The secondary
  objectives' bonus stays a share of the base fee.
- **Salvage**: each point adds 8, 10, 12, 18 or 24 salvage points by the contract's skulls
  (`NegotiatedSalvagePoints`) to the points the skulls give.
- **Expenses**: each point has the employer pay a quarter, up to all, of the sortie's costs: the
  rounds and rockets fired at their catalogue price, and the repair quote of the damage the sortie
  did to the gang's planes. The credit is a ledger line of its own, paid whether or not the
  primary was met. The contract page estimates it from the average cost of the latest five sorties.

- **No questions**, only on a contract that draws heat: each point cuts half of that heat.

Expenses and No questions take no point past all of the costs or the heat. Every rate is a tune.

A contract can also carry **bonus objectives** (no gasbag lost, finish under a time, capture
instead of destroy, a specific weapon kill) that pay extra and are revealed by a good radio room.
A duel's bonus is a gun hit rate above 70 % in place of the weapon kill. Each pays a fifth of the
base fee and only on a met primary: finish under a time reads the sortie's clock at the win, a
weapon kill needs the captain's own kill with guns or rockets, capture instead of destroy a
boarded zeppelin on an assault, and no gasbag lost a client's or an escorted hull that loses no
gas bag. An escort rolls no finish time, since its primary is one. A ground defence rolls neither no
gasbag lost nor capture instead of destroy. A
revealed bonus shows on the HUD as "BONUS: ..." from the start and again when met; a hidden one is
still tracked and paid, and the debrief names every bonus, met or missed, marking the hidden ones.
A contract flown in a rolled weather or a rolled night ([Time of day](#time-of-day)) adds that share to the fee it pays.

## Procedural mission generation

A generated sortie is a **mission spec**: an engine-free description of a world, a set of sites
and actors, objectives and modifiers, which the session builds the same way it builds Instant
Action from an `InstantActionDef`. The generator works in five steps.

1. **Pick the world and the area.** The contract's port decides the chapter world. The generator
   picks an area from that world's **site catalogue**: positions harvested once per chapter from
   data the remake already reads, such as AI patrol nets, landing approaches, spawn tables, danger
   zone ribbons, destructible ground objects and open water. Each site carries tags (`airfield`,
   `rail`, `canyon`, `city`, `open_sea`, `dock`) so a job type can ask for the sites it needs.
2. **Place the job's template.** Each job type is a template with roles: a cargo raid needs a
   route (an AI net leg or a rail line), a convoy group and an escort group; a strike needs two to
   five target sites and a flak ring. The template asks the site catalogue for sites with the
   right tags inside the chosen area.
3. **Budget the opposition.** The threat rating becomes an **opposition budget** in the same
   currency as the player's force. Every enemy plane is valued by its airframe, guns and its
   pilot's skill; every zeppelin and flak emplacement has a fixed value. The generator buys enemies
   until the budget is spent, picking from the employer's enemy's roster (a militia flies its own
   airframes and paint, see `MilitiaPaint`). Reinforcement waves come from the enemy generators
   with a delay and a trigger (an alarm raised, a time passed, the convoy's halfway point).
   Each co-op guest adds half the budget again, one guest one and a half times it and two guests
   twice it, on a generated contract that is no duel; a unique contract, a scenario and the campaign
   keep their authored spawns. The contract's threat, and with it the salvage points, stays the same.
   A unique contract or scenario, a Legends act and a co-op campaign mission instead multiply each
   enemy aircraft's armour and health by half again per guest, one and a half times for one guest
   and twice for two (`Difficulty.CoopGuestFactor`). A guest is every human seat past the first, a
   split-screen pane on either machine included. The scale needs a networked session: split-screen
   alone on one machine flies at 1.0, since each pilot already has half the screen. Friendly aircraft, zeppelins, trains, turrets and
   ground targets keep theirs.
4. **Roll the modifiers.** Weather, a hidden ambush, a third party arriving (a rival gang going for the same prize), a
   double-cross (the employer's own planes turn on the gang at the end, never in the captain's first three sorties). Each modifier changes the
   fee and the threat rating shown on the board, unless it is hidden; the radio room's level
   decides how many hidden modifiers the board reveals. The weather is one of the `weather.json`
   files the world's own missions ship (`CSVM/data/career_weather.json`), and the sortie flies that
   mission's fog, cloud band, wind and precipitation over the world's `IA1`. A chapter world keeps
   its own day or night (C1B and C5 are night). Over that mission sky a chapter contract also rolls a
   weather kind (clear 35, as authored 20, medium 15, heavy 10, rain 13, storm 7, the world's `kinds`
   in the same file); a sky that authors its own precipitation or a nearer fog rolls none, which is
   every sky of C1C and C2B (rain) and C4 (snow and rain), and the board names both. A contract over a generated world rolls no chapter
   weather and rolls its time of day instead ([Time of day](#time-of-day)). An ambush is one skull's worth
   of planes on top of the budget, waiting above where the flight started; it comes in once half the
   first wave is down ("AMBUSH!"), and the sortie is not over until it is down. A revealed one is
   called on the radio at the start. A duel, an escort and a base, client or ground defence never carry one.
5. **Write the objectives.** The template's objectives become entries the existing objective and
   HUD message systems already show: primary (must be done for payment), secondary (paid extra),
   and the hidden bonus objectives.

### Time of day

A contract over a generated world flies at dawn, day, dusk or night, under one of its biome's own skies
([`generated-biomes.md`](generated-biomes.md), "A biome's sky"). `ContractModifiers.SkyOf` rolls the time from the
contract's seed on the modifiers stream at `ContractTunes.TimeChances` (day 40 %, dawn, dusk and night 20 % each), then
one of the biome's skies of that time on a draw of its own. Nothing is saved: every page, the session and a co-op guest
compute the same time from the seed. The board's terms line names a dawn, dusk or night, and the briefing lists it
among the known threats. A rolled night pays the weather's fee share (15 %, `WeatherFeeShare`) and adds its skull
(`WeatherThreatShift`); dawn and dusk pay as day. A night the sortie does not fly, under a `--sky=` override, pays
nothing extra.

- **Air races** over a generated world roll their time the same way, named on the board, and pay their purse alone, with
  no share or skull at night.
- **Scenarios** fly the time their author set (`world.time`), which the board and briefing name; an authored night pays
  no share and adds no skull, since the author set the fee with it.
- **Event sorties** (a pilot duel, a mutiny) roll no time and fly the biome's day.
- **La Push (C1B) and Manhattan (C5)** are night worlds and stay so; their night line, fee and threat are the
  world's own, with no share or skull.

On a career night, a generated world's night sky or C1B or C5, every pilot, turret and flak gun of either side notices a
target at 60 % of its range (`SortieTunes.NightSight`, `CareerDirector.SightOf`); dawn and dusk keep the full ranges.
The career's pilots (enemies, rebels, third parties and wingmen) notice at 6000 m of their 10000 m, a pilot on its
airframe's own 2000 m (an allied third party, the camera escort) at 1200 m, a scenario flight with no written engage
range at 1200 m of 2000 m, and every turret and flak gun at 60 % of its detection range. Distances that are not
noticing a target stay as they are: activation and return ranges, the escort, cover and scenario leashes, a recon
net's wake distance and leash, the zeppelin broadside's firing range, a smuggling run's ceiling and the career's
staging distances. A career air race, the campaign, Instant Action and multiplayer keep the original's ranges.

### Weather

A contract over a generated world also rolls a weather kind, laid over the sky of its time: clear, light cloud, cloudy,
overcast, then rain or a storm over Appalachia and the islands, or a sandstorm over the plains and the desert.
`ContractModifiers.OverlayOf` rolls it from the contract's seed on a draw of its own, at the weights the biome's
profile lists ([`generated-biomes.md`](generated-biomes.md), "A biome's weather"). Nothing is saved: every page, the
session and a co-op guest compute the same kind from the seed. A contract over a chapter rolls its kind over its mission
sky ([Procedural mission generation](#procedural-mission-generation), step 4).

- **The board** names the kind in the terms line, ahead of the time ("...; storm; Night"). It stands in for the chapter weather's own label ("clear, bright"), which shows only with no kind to name.
  The briefing lists rain, a storm and a sandstorm among the known threats as "Weather: storm", and no other weather.
  Light cloud and a chapter's sky as authored are named by nothing.
- **The fee** takes a share for flying in it: rain 5 % of the base fee, a storm and a sandstorm 10 %
  (`ContractTunes.RainFeeShare`, `StormFeeShare`, `SandstormFeeShare`). It adds to a rolled night's 15 %, so a stormy
  night pays 25 % more. No kind adds a skull, and a cloud cover pays nothing. A kind the sortie does not fly, under a
  `--weather=` override, pays nothing extra.
- **Air races** roll every kind their world lists, a storm and a sandstorm included, named on the board. They pay
  their purse alone, and their pilots keep their full sight.
- **Scenarios** fly the weather their author set (`world.weather`). The board names it and it pays its share, as a
  rolled kind does.
- **Event sorties** (a pilot duel, a mutiny) and unique contracts roll no kind.

A career sortie's rain, storm or sandstorm cuts the same notice ranges to 80 %, 60 % or 50 % (`SortieTunes.RainSight`,
`StormSight`, `SandstormSight`) while the watcher or the target is inside the weather: below the cloud layer's top in
rain or a storm (on a chapter, the top of its `CLOUD_COVER` band, or every height where it authors none), below
the dust layer's top in a sandstorm. Above it both see at full range. The share multiplies with
night's, but the two leave no less than 40 % (`SortieTunes.MinSight`), so a night storm or sandstorm notices at 40 %. It follows the kind that flies, rolled or named with
`--weather=`, on the same sorties as night's share; a cloud cover cuts nothing.

### Added ground targets

A generated sortie may place **new objects into the original's worlds**: depots, fuel tanks, flak
emplacements, radio masts, parked aircraft, rail cars, moored boats, a crashed plane to rescue. The
career is remake-only, so this is always allowed in a career sortie, and it never changes what a
campaign or Instant Action mission shows.

- **The models come from the install.** A placed object is a model the original already ships
  (mission entities, destructibles, turrets, vehicles), with its own damage and destroy
  choreography. The repo still ships no assets; a template names models, it does not carry them.
- **Placement is checked against the built world.** A site offers a footprint; the placer samples
  the ground through the world query, refuses slopes above a limit, keeps a clearance from every
  original node and from the AI nets' flight volumes, and snaps the object to the ground height.
  A failed placement drops that object and the generator picks another site; it never floats or
  buries one.
- **Placed groups are prefabs.** A "fuel depot" is a small authored layout (tanks, a hut, two flak
  guns, a fence) in remake data, placed as one unit, so a generated target looks built on purpose.
  Each prefab carries its own tags, footprint and value for the opposition budget.
- **The catalogue learns from placements.** A site where prefabs fit reliably is marked so, which
  keeps the generator from retrying sites that fail every time.

**Determinism.** The spec is generated from a seed stored with the contract, so a contract shows
the same mission whenever it is flown and a reported bug can be replayed with `--career-seed=`.
The generator is engine-free and unit-tested: given a site catalogue and a seed, it returns a
spec, and the tests assert on the spec, not on pixels.

**Difficulty scaling.** A region's threat floor sets the easiest tips and races it offers, and a commission's
danger comes from its employer's standing. Above that, the
opposition budget for a given threat rating grows slowly with the gang's fame, not with the
player's force. A rich gang is not punished for being rich; it is
offered richer and harder contracts, and can still take easy ones for little money.

## Salvage and prizes

After the sortie, every enemy plane brought down over ground the gang controls at the end becomes
a **wreck** with a salvage value. Wrecks over the sea or deep in enemy ground are lost. The
salvage screen lists the pool: munitions (unfired rockets and packages of rounds) first, guns by
calibre and engines now and then, and a whole airframe from about one wreck in four. The sortie
records each enemy down as the plane carried it: airframe, guns, engine, unfired rockets, whether
the ground under the down point is land, whether its pilot bailed and whether the gang downed it.

The captain trades **salvage points** for the items, and the employer takes the rest. An item takes
one point per $100 of its catalogue value, rounded up (`SalvagePointValue`): a bare airframe 19 to 68,
an engine 9 to 35, a gun barrel 3 to 6. A contract gives 5, 10, 15, 25 or 35 points by its skulls
(`SalvageBasePoints`), so below four skulls no airframe is in reach without negotiated points. Points
not spent are lost. A taken item goes into the hold, or is sold at once at a discount.

Phase 2 builds the pool from the kills alone: a won sortie's enemies the gang downed over land each
yield their guns, engine, unfired rockets and a package of rounds for the first gun, and about one
in four a bare airframe in the enemy's paint (`SalvageAirframeChance`, 25 %); no armour and no cargo.
A gun or engine is ruined at 85 % (`SalvageRuinChance`), a rack of rockets or the rounds at 30 %
(`SalvageMunitionsRuinChance`), so munitions are most of the pool. The AI flies slug, which the
market never sells, so a wreck's rounds are a specialist kind rolled as the shelf stocks them. Only rockets the market stocks are loot:
a weapon only the AI carries, such as the incendiary `wep_04`, fits no pylon and is left in the wreck. The debrief's salvage sheet follows its report, and a pool left unpicked at a quit waits there
when the gang is opened again.

**Prizes** are the pirate's real fortune. A transport or a zeppelin whose crew surrenders (its
engines dead or its escort destroyed) can be boarded by ladder. A captured transport carries
cargo to sell. A captured zeppelin can be sold for a fortune, ransomed back to its owner, or kept
as the gang's hull. Only a zeppelin class with a hangar deck can be kept, as the class it is. An original mission hull cannot. A kept hull
has the old one's module levels and starts with wrecked gas cells. The old hull sells for half its class's price, and the
owner loses 20 standing and the law adds 50 heat, enough to bring the bounty hunters out. Captured pilots go into the brig and can be ransomed, recruited
or released, each with a standing and heat consequence.

Phase 4 carries the prizes in the career's state. A crate holds one of ten goods (fuel, munitions,
machine parts, liquor, medicine, valuables, grain, cattle, helium, coal), each with a base price, and a
captured hull's crates are drawn over all of them. The cargo hold stows crates
up to its level's cap, the dearest first, and a crate that does not fit is sold at once at the
debrief for half its base price. Crates sell at any port, and each port pays 1.3 of the base for the kinds
it wants and 0.8 for those it has plenty of. A port's market also sells its cheap goods by the crate, at the same 0.8 of the base the port pays for them (less the quartermaster's cut and with the owner's standing, never under what the port pays), from 1 to 4 crates of each a week, restocked on payday. Every port sells 4 crates of grain too. A bought crate takes cargo hold space and sells at any port by that port's price, so a run from a cheap port to a dear one pays 0.5 of the base a crate. A captured zeppelin is sold for $15,000 per contract skull or ransomed to
its owner for 60 % of that. Each captured transport has a 5 % chance that its cargo is a fitted
plane, a stock airframe in its stock fit at stock armour. It joins the hangar deck; with the deck
full the captain sells it or sells one of the gang's planes to make room. A found plane or a
zeppelin waiting for the captain's call is kept through a quit, and no contract is accepted until
it is settled. A prize's captives go to the brig, its captain (a pilot) before its crew, up to the
brig's level's cap; the rest are released at the debrief. Any port pays a captive's ransom, $500
per contract skull for crew and $2,000 for a pilot, and a full brig never blocks a contract.

Boarding needs no ladder: the original's ladder switch only lifts a passenger aboard the player's
own plane. Until it strikes, the prize is marked for the captain with "Disable Engines" under its
ship's name alone, which holds the marker to the width of the campaign's own labels. A prize whose engines are all dead, or whose
escort is all shot down and half of whose engines are dead, strikes its colours: it stops on its
route, its broadside and guns fall silent, the HUD says so, and the gang's rounds no longer hurt it.
An engine the hull's record gives no damage pool (every one of C2's `cargozep2` and C5's
`cargozep3`) cannot die and is not counted, so such a transport strikes on its escort alone and is
marked by its name with no action. The marker reads the built hull's pooled engines. The briefing, written before the world
is built, reads a table of the hulls that pool none, which the `career-raid-engines` suite checks
against every world's built raid transport, so the sortie page and the log match the marker.

The prize is boarded on the original's own docking approach, C4's `landings.zrd` row that starts
C4/M03's crane docking (`cg_initiate_hookup` on `cg_manual_hook`). It is the lower half of a cone
along the hull's axis, hung under the dock: its apex 32 m ahead of the dock, its mouth 64 m astern
with a 32 m radius. The plane must fly within 60 degrees of the hull's own attitude, roll included,
at 50 to 220 mph. It boards by catching the hull up from behind; a head-on pass never boards. The
dock is a cargo hull's side crane hook, else, on a hull with no crane such as `multiplayer1zep`, its
cargo bay, marked "Zeppelin Hangar", "Dock" once the hull strikes. A boarded zeppelin yields
its captain and two crew as captives and two crates of one goods kind. On a zeppelin assault the
boarding wins the sortie; bringing the hull down still wins it but takes no prize, and a hull that
struck but was never boarded by the sortie's end is paid as a kill with no prize. On a cargo raid
the boarding is the only win: it takes the transport's crates and crew and rolls the fitted-plane
find, but the hull is left behind; a transport brought down, or struck and never boarded, fails it.

A cargo transport is boarded on its side crane, as the gang docks on a cargo zeppelin in
C4/M03: the approach hangs under the crane's hook, about 85 m out from the hull, and a struck transport
shows that hook as an objective marker, selected for the captain and labelled as C4/M03 labels its
crane ("Cargo Crane", "Dock"); the way home's marker on the Pandora reads the campaign's "Pandora
Docking Hook", "Dock". Flying the approach hooks the plane on: C4/M03's docking film plays on
that world's crane as a letterboxed cutscene with no skip, on the film's own camera under the hull,
the plane's hook out (the plane hauled in on the hook, then let go along its nose with the hook
retracted), and the boarding counts once the crane lets go. A sortie that ends during the
film still counts it. A transport or a client's hull from a mission other than the world's Instant
Action one is posed by that mission's quiet-stage resets on every machine, a co-op guest's too. A
record its data deactivates (C3's cargozep1) is woken on every machine at the same point, and
every machine wakes its hulls' turrets, the gang's own in a base defence at its gunner's scatter and
its gun deck's rate. The host alone engages an assault's broadside and decides the job's fate, every
hull's damage and what a turret's round costs a plane.
Any part that mission's definitions only switch on in place of a healthy twin starts hidden, so
it shows no burnt panel or broken crane. C2's cargozep2 also hides the cargo pods its story mission
hangs under it, flying as a plain cargo zeppelin (provisional, the user's call).

The career owns the height of every hull a sortie flies along a route, on a chapter's world and a
generated one alike: the hull's keel stays at least `SortieTunes.HullClearance` (100 m) over the tallest ground, water or building under its route.
The rule only raises: the route and the hull's start rise together by what the keel lacks, and a
borrowed route already higher keeps its height. A held hull keeps its seat, the gang's own at its
mooring and a client defence's at its record.

## Standing, heat and the law

**Standing** is one number per power (each nation, corporation and militia), from -100 to 100. It
gates the contract board, market shelves and whether a port lets the zeppelin moor. Working for
one power usually costs standing with its enemies. Abandoning a taken contract costs standing with
its employer worth half of what flying it successfully would have gained (#504); a base defence or
an event sortie abandons without it.

**Nation against nation (#477).** Each nation of `career_factions.json` lists its rival nations
(`rivalNations`) apart from its enemies. A nation hiring the gang on a patrol, strike, zeppelin
assault, cargo raid, escort, client defence or ground defence aims it at one of those rivals at
`HeatTunes.RivalTargetChance` (0.3, provisional), drawn on a dice stream of its own so no other
roll moves. The sortie flies the rival's planes and livery where the rival has an Instant Action
group (the British, Russians and Germans); a map nation flies the unlocked airframes in a livery of
its own, its `paint` in `career_factions.json`. The employer's standing rises and the rival's falls
as for any target, and a nation target draws `HeatNationTarget`. The pairs are proposals for the user to
confirm: the Kingdom of Hawaii and the British, the Nation of Hollywood with Pacifica and with the
Republic of Texas, Texas and the Colorado Free State, the Empire State with the British and with
the Confederation of Dixie, and the British, Russians and Germans with each other.

**Heat** is how wanted the gang is, from 0 to 100, and decays by a few points a week while the
gang lies low. Heat rises with underworld work, attacks on civilian targets, captures, and being
seen. At thresholds:

| Heat | Consequence |
|---|---|
| 25 | Lawful ports charge a "fee" to look away |
| 50 | Bounty hunters appear as road events and as third parties in sorties |
| 75 | Lawful ports are closed; a law fleet hunts the zeppelin across a region |
| 100 | A named law ace and a navy zeppelin come for the gang in a scripted base-defence sortie |

**Fame** is separate from heat: it rises with every completed contract, every famous kill and
every prize, and it unlocks better employers and better pilots in the pub.
A gang can be famous and clean (a privateer company) or famous and wanted (a pirate fleet). The
debrief shows which way the gang's reputation is leaning, and some pilots will only join one kind.

## Rival gangs and named aces

The career generates three to five **rival gangs** at the start. Each has a name, colours, a home
region, a leader ace and two or three lieutenant aces. Rivals act on the strategic map in a simple
weekly simulation:

- they take contracts from the same boards, so a contract can vanish before the gang arrives;
- they grow stronger when left alone and weaker when beaten;
- they keep a **grudge** against the gang, which rises when the gang kills their pilots or steals
  their prizes and makes them appear in the gang's sorties as a third party;
- they ally with each other by strength and grudge (below);
- they can be made allies for a while, which a broker's contract may offer and later betray.

A **named ace** is a roster entry with a portrait, a voice line pool from the existing combat voice
chain, a signature plane and paint, and skills above any generated pilot. An ace who escapes a
fight remembers it and comes back better armed. Beating a rival leader ends that gang and pays a
large bounty; their surviving pilots may ask to join.

The pirate gangs are rivals from the start. A **security company or a nation** becomes a rival
when the gang's standing with it falls to hated: it names a leader and lieutenant aces in its own
planes and colours, starts at the grudge line so it flies after the gang in its home region (a
nation's is the region of its first port), and appears on STANDING's RIVALS. A map nation has no
Instant Action group, so its aces fly the planes of one stand-in militia that no pirate gang wears,
in the nation's own livery. It stops being a rival when its standing climbs back above hated; its
aces stay on the roster and fly for it again if it is hated again. A nation's law ace for the heat
hunt is never one of its rival aces.

**Strength and alliances.** A rival's strength is its fleet plus `HeatTunes.RivalStrengthPerAce`
for each living ace; a jailed ace no longer counts. Each of its planes the gang downs takes
`RivalStrengthPerDown` off the fleet at once, a won raid against it takes `RivalShrink` at the next
payday, and a week left alone gives `RivalGrowth` back. STANDING's RIVALS shows each gang's strength
and its ally. The pirate gangs ally and part at the weekly payday, a pair to an alliance, from week
`AllyFromWeek` on, so a fresh career opens with none. A gang under `AllyWeakBelow` allies with the
strongest unallied gang from `AllyStrongFrom` until both are strong or both weak. Two strong gangs
that each hold a grudge from `RivalGrudgeLine` ally against the gang until a grudge falls under the
line or either falls under the weak line. Every alliance formed or broken is kept as a dated record
in the save (the last `Rivals.NewsKept`) and is a fact of the Timeline on its own day. In a sortie
against a gang, its ally's planes join on the enemy side at `AllyJoinChance`, drawn on a key of their
own so a sortie against a gang with no ally is unchanged; a grudging rival that is the target's ally
flies as the ally, not on team 3. Every value is provisional.

**Factions as data.** A faction is a row of `CSVM/data/career_factions.json`. The code reads the
factions by kind, never by name, so a new pirate gang row is rolled as a rival, allies and flies in
its livery with no code change. A faction with no entry in `career_prose.json` is named in a story by
its table name.

## Between missions: events

Short text events fire on arrival at a port, during travel and at the weekly payday. Each offers
two or three choices with money, morale, standing or heat consequences, and some lead to a sortie.
Examples:

- A gas cell is leaking. Pay for repairs here at a high price, or limp to the next port at half
  speed and risk a storm.
- Two pilots are fighting over a card-game debt from the last port. Side with one, dock both a week's pay, or
  let them settle it in a duel (which the player flies).
- A stowaway is found in the cargo hold: a runaway mechanic from a rival gang, with their codebook.
- A merchant zeppelin signals distress. Help (fame, standing), rob it (money, heat) or ignore it.
- The moneylender's collectors are waiting at the mooring. Pay early for a discount, or fly off and
  owe interest and a grudge.
- A famous film studio wants to shoot the gang's next sortie from a camera plane: a bonus if the
  camera plane survives.

Events are data, not code: a list of entries with conditions, text and outcomes, so new ones are
added without touching the generator.

## Legends: the story campaign on the career's timeline

The original's 24 campaign missions sit on the career's calendar as five **Legends acts**, one per
act of the story, in the story's order: Hawaii, Northwest, Hollywood, Colorado, Manhattan.

- **Each act opens on a fixed date.** The acts are spaced so the gang has weeks of contract work
  between them, whatever its fame.
- **The gang is warned in advance.** The Chart shows the next act's region
  and the date the zeppelin must be there. Arriving in time starts the act; missing the date counts
  as skipping it.
- **An act is flown back to back.** Its missions come in their authored order, with only repair,
  refit and recovery days between them and no contracts. Contract work resumes when the act ends.
- **Acts are optional.** The player can skip an act. Skipping costs only what the act would have
  given (its pay, its unique salvage and its fame); later acts stay on the calendar.
- **The gang flies its own planes and pilots,** with their stored damage and stock, but only in
  the wingman seats the original mission authored, so the authored balance holds. Co-op guests
  join as extra planes beside those seats, as the campaign's co-op does.
- **Airframe swaps are rewards.** When an authored mission swaps the pilot into a new aeroplane,
  the gang keeps that plane after the mission, added to the hangar as a plane instance.

Legends reuse the campaign's mission data and objective scripts unchanged; the career adds the
calendar, the payment and the salvage around them. This gives the career a hand-authored spine
without writing new story missions, and gives players who finished the campaign a reason to fly it
again with a gang they built.

The acts and their missions are data (`CSVM/data/career_legends.json`), one act every six weeks from
the first day of week 4 (weeks 4, 10, 16, 22 and 28), its warning two weeks ahead; with the default
tunes every act day and warning falls on a payday. On an act's day the act starts if the zeppelin is
moored in its region and no other act runs; otherwise it is skipped, as is an act whose day passes on
a trip. An act opens before that day's payday, so the payday's event is held. While an act runs,
contracts, event sorties and trips out of its region are refused, paydays charge, and every event
and base defence raised (the collectors' included, which displace any other attack) is held until
the act ends, then comes due. A met mission moves the act to its next; a failed one leaves it
waiting after the sortie's days. Giving up ends the act, and later acts stay. A save from before the
calendar loads the default one, the acts whose day it has passed skipped.

Each mission in the data names its employer and its target, taken from its briefing (no employer
where the Fortune Hunters fly for themselves), its fee and its fame; each act names a bonus. A met
mission pays its fee, scaled by the economy as a board fee is, with the crew's shares charged on it;
the act's last mission adds the bonus. It adds its fame, raises the employer's standing and lowers
the target's as a met contract does, and draws no heat. Five missions add the campaign's named
reward plane with its own build when the original's objective for it was met: Jumping Jane (CM02),
Blue Streak (CM07), Red Hot Spender (CM13), Minx (CM17) and Accipiter Annie (CM19). The three swap
missions' planes are these same airframes, so each mission gives one plane. The original's cash
rewards do not pay. A failed mission pays nothing. A mission pays under the best board
fee at the threat of its act's place in the story (1 to 5), and the act's last, with the bonus, well over it. Every number is a provisional tune. The calendar is on; `HeatTunes.LegendsOn` set false switches it
off, so no act opens and the skip never stops for one, while the calendar is still saved.

## Failure and how a career ends

- **Bankruptcy.** When the ledger cannot pay the weekly bill, the shortfall is added to the
  debt. A gang with no plane fit to fly repairs on credit, and slug costs nothing, so a broke
  gang can always fly its way out.
- **The debt collectors.** A missed payment sends the moneylender's collectors after the
  zeppelin: a base-defence sortie against the collectors' fighters. If the zeppelin falls, the
  career ends. If the gang wins, the downed collectors leave salvage to sell or fit to the
  gang's own planes. This replaces seizure by a debt limit.
- **The zeppelin falls.** A base-defence sortie lost with the hull destroyed ends the career.
- **The captain dies.** With *Ironman* on, the player character's death ends the career. Without
  it, the captain is badly hurt and the gang must wait (and pay) for their recovery.
- **Retirement.** A career has no fixed end. A gang that beats every rival leader and survives the
  heat-100 hunt is offered a choice of endings, after which the career can continue.

## Career options

Set when a career starts, shown in the career's save slot:

| Option | Choices |
|---|---|
| Starting region | Any of the five; the region's threat floor sets the difficulty |
| Starting position | Debt-ridden (default), Privateer (a letter of marque, low heat, less money), Notorious (rich, already wanted) |
| Economy | Generous, Standard, Harsh (scales fees, prices and upkeep) |
| Pilot death | On (default), Off (always wounded) |
| Ironman | One save slot, saved on every state change, captain death ends the career |
| Second chances | On, Off |
| Assisted flight | The existing assisted-flight settings, unchanged |

The options are saved with the career and decide its tunes (`CareerTunes.For`); a save from before them loads
with the defaults, which play as a career did before the options. Each region's start port is data
(`regionStart` in `career_ports.json`): Kapuai, Neah Bay, Hollywood, Sky Haven and Manhattan. A start
elsewhere than Kapuai leaves Kapuai's board as a Kapuai start's, since every port keeps its own seed.
Debt-ridden starts with 6,000 in cash and 25,000 in debt; Privateer with 3,000, no debt, standing 40
with the starting region's nation, its letter of marque, and heat cooling twice as fast; Notorious with 40,000, no debt, heat
60 and standing -30 with every port's nation. Generous scales contract fees by 1.25 and prices, repairs,
upkeep, upgrades, fuel and the law's and ferry fees by 0.8; Harsh by 0.8 and 1.25. Wages, sales and
starting money are not scaled. With pilot death off every Killed roll is badly hurt instead, wingmen
included. Every number is a provisional tune.

Ironman turns second chances off, in the options themselves, so no career holds both. Without second
chances the pause menu offers no Restart in a career sortie (a `--career-seed=` sortie, which has no
save, keeps it). Under Ironman the launch is saved in the career before the sortie's world loads: each
seat's plane, flier and loads. A pause-menu quit counts as that saved failure, and a career opened with
a launch still saved (the game quit or crashed in flight) settles it the same way: no fee, the contract
lost, every load spent, the planes at their launch damage, nobody hurt. A world that fails to build
drops the saved launch, since nothing flew. Under Ironman with pilot death on a captain's Killed roll
stands: the career is finished with the captain killed, and the bridge and the debrief say so where they
name the collectors' end. The `.json.bak` copy still covers a broken write; nothing offers it as a
restore.

## Co-op

A co-op career is the career of one **seated profile**, the host's, flown with the existing
campaign co-op rules (see "Campaign co-op" in [`CONTEXT.md`](../CONTEXT.md)). One to three other
humans join as **guests** and take wingman seats, on team id `1`; any seat no human takes is
filled by an AI pilot from the gang's roster, so the flight is at most four planes (see
[The flight](#the-flight)), an authored scenario's added guest seats aside. A guest flies one of the gang's planes and never brings one from their
own career. Their kills, spent stock and damage count against the gang like an AI wingman's, but a
guest has no wage, no injury and no persistent skills, and spends from the ledger only where the host
allows it (below). Each guest has the same one relaunch as the captain.

The host opens and closes the network from its CO-OP page, reached by the Chart's CO-OP plaque; the
page lists the players. Between sorties a guest browses the host's career as it was last saved,
read-only. Only the host
travels. A save that carries a TRAVEL or CONTINUE TRAVEL glides the zeppelin on a guest's Chart that
shows, as the host's Chart glides it, to the same port and day, and the moored note tells of the trip's
days and fuel. The saved careers either side of it carry the trip (the fuel paid on the departure day
proves one), so no word of its own crosses. Any other save, another save of the gang at another port
included, lands the zeppelin moored, as does a guest on another page. The host's CO-OP page carries one switch per seated guest, `<CALLSIGN> ACTS`. The
switch belongs to the guest's connection and starts off. It holds between sorties and ends when the
guest leaves or the host closes the network, so a returning player is switched on again. It never
goes by callsign, since a guest types its own and could take a trusted one's. While a guest's switch is on, that
guest acts as the host does on the Hangar, Crew and Market tabs: each press goes to the host as a
request, the host applies it through
its own career's action, its refusals included, and saves, and the save reaches every guest. A REFIT
visit fits the guest's own copy, which holds still under the host's saves until the visit ends; BOOK
THE WORK sends the visit's picks as one request, which the host replays in order on that plane and
books, and one refused pick puts the host's career back as the visit found it. SCRAP IT sends
nothing, and so does a visit still open when the host opens a sortie or the guest leaves the tabs.
A guest never writes the career itself. The host drops every request from a guest whose
switch is off, and refuses one pressed on a save older than its career, whose plane, recruit or
captive may since have moved; the guest presses again on the newer save.

In a contract the host gives each guest an AI wingman's seat (the seats in order unless the host
picks). A guest left without one, because the gang has too few planes or fit pilots, still flies:
the host's launch adds a wingman seat for it after the flying ones, on a hangar spare the sortie
leaves aboard, else on the co-op loaner. A duel flies no AI wingman: its draft adds a seat per guest, the next fit plane and pilot
aboard, and the guest takes that pilot over. A guest left without a gang plane and pilot flies the
co-op loaner (`CareerSorties.LoanerSeat`), which needs no gang pilot. The generator mints one more
ace per guest, its own skills drawn in the ace range and its name from the same list, and stands it
head-on 2 km ahead of that guest's slot; every ace and human share one sky and anyone may shoot any
ace. The duel is won when every ace
is down and the way out is flown, and lost when every human is down; the captain's down alone ends
nothing while a guest flies. The fee and the one ace's fame stay the contract's, and each ace down
counts as a kill for its shooter (experience, debrief kills, salvage) like any enemy's. A pilot duel
event takes no guest. Before launch a guest may ask for another AI wingman's seat on its flight
check; the host's roster shows it there and the host can move it again (#482). A guest's plane pick
that names an AI wingman's plane swaps the two, as the host's pick does; the captain's plane and
another guest's stay refused. The guest flies that seat's plane with its build, loads and carried
damage from the seat's place in the formation, and the wingman stays home: neither machine spawns
that AI, and the wingman draws no wage, injury or skill from the sortie. A guest's machine flies one
seat.

In a Legends act a guest takes no seat of the act: the host's launch settles a hangar spare for each
guest, one the act seats nowhere, as the campaign's co-op settles its hangar. A guest left without
one flies a loaner, the campaign co-op's stock Devastator, unworn, on slug and no rockets. The loaner
never enters the hangar; its wear and loss are its lender's, so the sortie settles nothing on it.

A co-op sortie, contract or act, is lost to downed planes only when every human is down.

An authored scenario's contract seats its gang as the scenario authors it, its AI wingmen included,
and a guest takes none of those seats. The host's launch adds one wingman seat per guest after them,
on a hangar spare the sortie leaves aboard, else on the loaner; a spare a guest flies is no longer the
captain's for a relaunch. Every guest flies, however many wingmen the scenario authors: a seat added
past the flight check's four planes takes the next formation slot out along the same fan, so three
authored wingmen and three guests fly seven planes. A duel scenario seats its guests right after
the captain and meets each human with an ace of its own, as a duel contract does, its own named ace
replacing only the contract's; a wingman it authors stays aboard, as it did before co-op.

The planes', the hull's and the captain's own pictures reach the guests only where the host turns CUSTOM DECALS on, a
switch on its CO-OP page while the network is open. It starts off, as Allow Custom Decals does in the
Multiplayer Lobby, and ends when the host closes the network. The host sends each picture once to each
guest, ahead of the saved career, draft or launch that first names it, so a guest that joins later has
them before the logbook opens. Off, or where a guest has Hide Others' Decals on, that guest sees the
stock decal under each picture and the livery's logo, and one of the shipped photos for the captain. A guest's refit offers the stock decals alone, so no picture goes
from a guest to the host's career, and a picture the guest's machine does not show stays on the host's
plane unless the guest picks another decal there.

The host's launch spec is the sortie's whole input, so the host sends it to every guest before the
flight opens, and each guest generates the same mission, ground placement, hulls and AI spawn order
from it over its own install; nothing generated crosses the wire. The contract and its seed alone
would not do: the third parties read the gang's heat, fame and grudges, an ace its rivals, the
revealed bonuses its radio room, a mutiny its deserters, and the AI wingmen fly the gang's own
builds. The host's sortie decides everything, as in campaign co-op; a guest's flies its own seat,
its carried damage, broken parts and relaunch, and ends at the host's word.

A guest's relaunch picks from the same spares as the captain's, and a spare flies for one human
alone: the host grants a guest's pick when the spare is free and the captain is not choosing one,
and every machine rebuilds that seat in it. The host folds each guest's row into the sortie's
result with no pilot named: its kills as the host decided them, and its armour lost, parts hit,
crash and spent stock as the guest's own machine reports them, every half second and at its down.
The host's flight ending names the debrief on its door, which ends each guest's flight.

## Generated worlds (exploratory)

The five regions the original's worlds cover are a small part of the setting's broken-up North
America. Generated worlds would let the strategic map grow past them: each new region is a
**biome** standing for one stretch of that map, and its worlds are generated from a seed instead
of read from a chapter. Generated areas also mix into the five original regions as **separate
worlds** reached from the region's ports, beside its chapter worlds and never joined onto them,
so a familiar region offers new ground as well. This section is a direction to prototype, not a commitment; the career
works without it. The desert, island, Plains and ridge-and-valley biomes are built; [`generated-biomes.md`](generated-biomes.md) is how to add
another.

### Biomes

Each biome is a recipe: a terrain shape, a ground palette, vegetation sets, settlement style,
water, weather odds and the job types and powers it favours. The list is by geography; each
region on the strategic map is a nation of the atlas, and the biome is the one its ground
suggests: desert mesas for Arixo and the Navajo Territory, the Great Plains for the People's
Collective, Lakota Territory and the Republic of Texas, river delta and bayou for French Louisiana,
Great Lakes industry for the Industrial States of America, Appalachian ridges for the Appalachian
Territory, barrier islands for the Protectorate of the Outer Banks, alpine high country for Utah
and the Disputed Western Territories.

| Biome | Terrain | Settlements and targets | Favoured jobs |
|---|---|---|---|
| Desert mesas | flat basins cut by mesas, arroyos and slot canyons | adobe towns, mines, rail water stops | smuggling runs, rail raids, canyon duels |
| Great Plains | rolling grassland, river breaks, rare buttes | grain towns, oil derricks, long rail lines | convoy raids, escorts, patrols |
| River delta and bayou | flat wetland, braided channels, cypress swamp | stilt towns, riverboats, fuel barges | strikes, smuggling, boat convoys |
| Great Lakes industry | lake shore, flat farmland, dense factory cities | factories, steel mills, freighters, airship docks | strikes, zeppelin assaults, base defence |
| Appalachian ridges | parallel forested ridges and narrow valleys | mining towns, stills, rail tunnels | smuggling, recon, rescue |
| Atlantic barrier islands | sand islands, inlets, shallow sound | fishing harbours, lighthouses, pirate havens | prize captures, sea convoys |
| Northern lakes and pine | glacial lakes, pine forest, low hills | logging camps, seaplane bases | patrols, rescue, races |
| Alpine high country | peaks, passes, glaciers, high plateaus | passes with forts, observatories, cable cars | bounties, recon, duels |

### How a world is generated

1. **Terrain.** A heightfield from layered noise shaped by the biome's recipe, with a hydraulic
   erosion pass for valleys and a carve pass for the features the recipe names (a canyon, a river,
   a coastline). It is meshed into chunks at a resolution close to the original worlds', so it
   reads as the same game and stays inside the frame budget.
2. **Ground.** Ground textures are picked from the **install's own textures** by slope, height,
   moisture and biome, and blended per chunk. Nothing new is painted or shipped; a biome names the
   textures it uses.
3. **Water.** Sea and lakes use the wave ocean (`Ocean`, `SeaState`) with a shore mask baked from
   the generated ground, the same way it is baked for a chapter.
4. **Vegetation and towns.** The Rich vegetation scatter and the Enhanced city's buildings already
   stamp models onto ground by rule; a generated world drives them from the biome's sets instead
   of from a chapter's sidecar. Towns are laid along roads and rail by a small layout grammar
   (main street, rail yard, airfield, docks).
5. **Flight data.** The generator writes what a chapter's data would hold: AI patrol nets along
   valleys and roads, landing approaches for every airfield, spawn tables, and the **site
   catalogue** the mission generator reads. A generated world then feeds the same contract and
   mission pipeline as an original one. Its landmarks (a volcano, a grain town's elevator) carry
   patrol circuits, and the Plains' towns and pirate bases and the ridge-and-valley biome's coal
   towns, lumber camps and hideouts are strike and ground-defence sites beside the base pads: a
   struck pirate base's own tents, crates and derelict buildings are the targets, and a hideout,
   offered as a pirate base, stands its buildings for the enemy. A strike on a site with a landing
   strip launches its reserve from it when the first target falls: the planes appear lined up on the
   centre line, roll under the original's scripted take-off law (`PathFollower`, as a generator's
   surface launch) and lift off before the strip's end into the normal AI. Planes past the line-up
   (four on a 480 m strip) follow from the rear slot five seconds apart. The first wave starts in the air as on any
   strike. Over the ridge-and-valley biome the patrol nets run
   down the valleys and through the water gaps, below the crests
   ([`generated-biomes.md`](generated-biomes.md) "What a biome offers missions").
6. **Sky.** Each biome has a sky of its own for each time of day, through the existing weather and
   zone lighting ([`generated-biomes.md`](generated-biomes.md), "A biome's sky").

A world is a function of its seed and biome, so it is never saved, only regenerated, and a cache
keeps the built meshes between sorties in the same region.

### Risks to prototype first

- **The look.** The original's worlds are hand-painted; generated terrain under the same textures
  can read as noise. The first prototype is one biome (desert mesas suit low-detail ground best)
  judged at the controls beside a chapter world.
- **Collision and AI.** The AI's terrain avoidance and the ground contact were tuned on the
  original's meshes. Generated ground must give them the same kind of surface.
- **Build time.** Generation must fit inside a loading screen, or happen on travel days with the
  result cached.
- **Variety.** Eight recipes and a seed give many worlds that look alike. Hand-placed **landmarks**
  per region (a dam, a giant studio sign, a ruined fort), placed by the generator as prefabs, give
  each region a memory.

## Screens

The career's out-of-mission screens are remake-only screens of the Original presentation, behind a
CAREER door under JOIN BOARD on the main menu (`OriginalLogbookScreen`), drawn at 16:9 in the
chart-table design: the strategic chart lies on a table, a brass tab rail runs across the top with the
gang, the day and the cash, and each tab lays the gang's flight log open over the chart as a two-page
spread. A window that is not 16:9 shows the fixed 1067x600 space letterboxed. Every picture is the
project's own art; the one picture of the original game's is a chapter's sheet inside the sortie
chart's map window. The career's state and operations stay engine-free in `CareerFeature` and
`Session.Career`, and a screen only shows and edits them, so a later presentation can draw the same
career without touching its logic.

| Screen | Role |
|---|---|
| Roster | The saved gangs' logs standing on a shelf; a picked log lies open with its figures, what's next, OPEN and SCUTTLE, and the blank log names a new gang, whose captain is made on the page after it |
| Chart | The hub: the strategic map with a pin per port, a picked port's tag with its trip and TRAVEL, the standing orders, the coming events, the debt and each plane's state, heat and fame on two stopwatches, WAIT A DAY and the skip to the next event |
| Contracts | The port's offers with threat rating, fee and expiry, what the radio reveals, the negotiation's points and terms, ACCEPT, FLY and ABANDON |
| Hangar | The deck and the hold, the picked plane's condition and the shop queue's job tickets; REFIT lays the plane's blueprint on the table with the mechanic's work order, STRIP ALL strips it into the hold |
| Crew | Pilots and crew with their skills, morale and personnel files, the captain's with their newspaper article and EDIT, hire and fire, the Articles, and the brig's captives |
| Market | Ammunition and parts bought, and the hold's parts, rounds, rockets and cargo sold |
| Aircraft | Planes on offer, new at their stock fit or used and worn, the gang's planes sold whole, and the found planes taken as prizes |
| Zeppelin | Modules, upgrades and repairs of the hull, and the captured zeppelins |
| Standing | Every faction's standing and tier, the rival gangs and their aces |
| Ledger | The week's money in and out by kind, the cash, the debt and every entry |
| Timeline | This week and the next, each dated fact on its day, WAIT A DAY and the skip |
| Briefing | The sortie chart unrolled over the strategic chart, the objectives and known threats pinned on the sortie's map, and the typed orders |
| Flight check | A clipboard: the four seats with their pilot, plane and load, a pick sheet per cell, and the armourer's chit for a seat's ammunition, whose REARM buys from the moored shelf, at the Market tab's prices, the whole packages and racks every flying seat's kept loads lack in the hold, refused while raiders hold the trip |
| Debrief | The sortie chart stamped met or missed at each objective, the wrecks and the ambush pencilled, and the after-action report; a salvage sheet where the wreck pool is traded for salvage points |
| Event | One text event and its choices, as a message box over the Chart |

The tabs are rows the cursor walks, and LB and RB (Page Up and Page Down) step one tab either way,
wrapping round; on a sortie they step its screens.

## What CSVM already has, and what is new

| Need | Exists | Gap |
|---|---|---|
| Worlds, terrain, weather, time of day | chapter worlds, `Weather`, zone lighting | a per-chapter site catalogue |
| Added ground targets | mission entities, destructibles, turrets, the world query | a placer and the prefab layouts |
| Generated worlds | `EmptyStage`, Rich vegetation and city stamps, the wave ocean | everything in [Generated worlds](#generated-worlds-exploratory) |
| Building a session from a description | `InstantActionDef` and its producers | a mission spec rich enough for convoys, targets and waves |
| Enemy aircraft and their AI | `AiPilot`, target ranking, AI nets, enemy generators | AI skill parameters exposed per pilot |
| Wingmen | the flight check's crew slots, `AiEscort` | the four flight orders, three wingmen in formation |
| Relaunch | the respawn rule, zeppelin trapeze positions | one relaunch per human from a spare plane |
| Zeppelins | broadside, damage, motion, replicas | a player-side zeppelin as the base |
| Ladder boarding | the ladder switch, the airframe swap | boarding a prize instead of a plane |
| Planes and parts | `CustomPlaneDef`, the hangar, prices and weights | per-instance condition and a parts hold |
| Ammunition | `FireControl`'s draw-down, the ammo selection screen | loading from and returning to the hold's stock |
| Damage | armour and health per zone | carrying zone state out of the sortie |
| Objectives and HUD messages | objectives, mission targets, `HudMessages`, `MissionRadio` | objectives from a generated spec |
| Courses for runs | stunt danger zones, the course runner, stunt race bots | courses as smuggling routes and recon checkpoints |
| Out-of-mission flow | `CampaignFlow`, board pages | the career pages, the strategic map |
| Co-op | campaign co-op over the net session | ledger charging for guests |
| Saving | campaign profiles, `user://` stores | a career save |

## Data model sketch

Engine-free types, unit-tested on their own, in a `Career` namespace beside `Session`:

- `CareerState`: the whole save. Calendar day, ledger, zeppelin, crew, hangar, hold, standing
  per power, heat, fame, rivals, the open contracts per visited port, the Legends timeline (each
  act's date and outcome), the event log, the options.
- `Ledger`: entries by day with a category and an amount, the cash balance and the debt, and the
  weekly bill computed from the rest of the state.
- `Zeppelin`: modules and levels, hull and cell health, the port it is moored at or its travel
  order.
- `CrewMember`: role, name, skills, traits, wage or share, morale, injury and the days left on it,
  experience, level and stat points, a pilot's hidden stats, personnel file (photo and notes); pilots also hold their sortie, kill and crash history.
- `PlaneInstance`: the `CustomPlaneDef` record plus zone condition, damaged parts and history.
- `Contract`: employer, job type, seed, port, threat rating, fee, expiry, negotiated terms.
- `MissionSpec`: the generator's output, the one input the session needs to build a sortie.
- `SortieResult`: what the session reports back: objectives met, rounds and ordnance spent per
  plane, zone damage per plane, crashes and bail-outs, kills, the wreck pool, captured prizes.

The session reads a `MissionSpec` and writes a `SortieResult`, and nothing in flight reads
`CareerState`. That keeps the career logic out of the frame loop, lets a test run a hundred
simulated weeks in milliseconds, and lets `--career-seed=` fly one generated sortie from the
command line.

The save is JSON at `user://career/<name>.json`, versioned, with a backup written before each
overwrite. Every career writes after every state change; an Ironman career also writes its launch
before the sortie's world loads (see [Career options](#career-options)).

## Economy tunes

Starting tunes, to be balanced by simulation (a scripted gang taking random contracts for a
hundred weeks) and then at the controls.

| Item | Tune |
|---|---|
| Starting cash | $6,000 |
| Starting debt | $25,000, $1,000 a week, 2 % weekly interest on the remainder |
| Starting force | two worn stock Devastators, the captain, one wingman pilot with each skill 3 to 4, a mechanic of skill 3 to 4 |
| Contract fee, one skull | $1,500 to $2,500 |
| Contract fee, five skulls | $10,000 to $16,000 |
| Pilot wage | $150 to $900 a week by skill |
| Crew wage | $100 to $400 a week by skill, the same band for each role |
| Recruit pool | four candidates a week, each a pilot at even odds or else one of the six ground roles (mechanic, quartermaster, surgeon, gunner, navigator, radio operator) at even odds, each skill 1 to 7, a pilot with each of Gunslinger, Careful and Hothead at 20 % (two at most); no signing fee, firing is free |
| Experience | a pilot banks 10 per sortie flown (crashed or not) and 10 per kill; the captain and ground crew bank none |
| Level | levels 1 to 8 cost 30, 40, 60, 80, 110, 150, 200, 260 experience, each later one 260; each gives 2 stat points, spent one at a time on the stats of the player's choice; 9 is a stat's cap |
| Wingman stats | each tabletop stat sets its original stat; DareDevil, StunRecovery and Talker rolled once in 3 to 7; a Gunslinger's DeadEye and QuickDraw each +2, capped at 9 |
| Injury | wounded, badly hurt, killed: 20, 5, 1 % after bailing out, 35, 20, 10 % riding the plane down; a plane that lost half its armour or more 30, 10, 2 % and 30, 30, 25 %; out 3 to 7 days wounded, 14 to 28 badly hurt; a badly hurt pilot loses a skill point at 30 %; a surgeon cuts 5 % of the days per skill point |
| Zeppelin upkeep | 2 % of the class's shipyard price a week ($800 for the starting Echo), plus $150 per module level |
| Plane upkeep | 1 % of the plane's whole price a week, shown on the hangar and aircraft pages; the zeppelin page shows the total |
| Fuel | $200 per travel day, scaled by engine level |
| Repair | at the yard's price $5 per armour unit restored, half the part price for a damaged part; three armour units a work hour, three hours a gun, eight an engine; a Careful last pilot pays 80 % |
| Work queue | with a fit mechanic, 6 work hours a day at skill 0 to 15 at skill 9, the fit mechanics' hours summed, times the machine shop's factor, times 1.5 moored in port and 2 at a shipyard port; in-house fixes at 75 % of the yard's price. Without one the port's crew works 12 hours a day moored, at the yard's price, and none on a trip |
| Refit | an engine or gun into an empty slot takes its repair hours (8, 3), one replacing another 1.5 times that rounded up (12, 5), one taken off half rounded up (4, 2); armour on at three units an hour, off at half that; 2 hours a hardpoint added or taken off; paint none |
| Ferry fee | $50 a plane flown per skull of the contract's threat, on a near sortie that ends other than on the hook |
| Quartermaster | the best fit one takes 2 % off every buy and adds 2.5 % to every sale per skill point |
| Navigator | the best fit one cuts 5 % of a trip's days per skill point (rounded, at least one day) and 1 point off the ambush chance per skill point |
| Gunner | the best fit one's skill aims the zeppelin's turrets in a base defence: each gun's own scatter at skill 0, a tenth less per skill point; with none aboard they fire at skill 0 |
| Base defence | the gun deck makes the zeppelin's turrets fire 1.0 / 1.35 / 1.7 times as often, the gas cells multiply each gas bag's hp by 1.0 / 1.75 / 1.75 (a 120 hp bag survives one torpedo from level 2), and at level 3 a damaged bag that has not burst seals at 10 hp a second after 5 s without a hit; raiders carry torpedoes on every pylon; a loss loses 25 % of the cash |
| Radio operator | with none fit aboard the board reveals nothing; the best fit one at skill 5 or better reveals the radio room's none, one or all hidden items, one below 5 one fewer, never below none |
| Ammunition | slug unlimited and never bought, dum-dum twice and AP and magnesium three times the base price, rockets $40 to $250 each; sold in packages, one fill each: a twin gun's full load of rounds (2,800 a .30 to 1,200 a .70), one rack of rockets (1 to 6); a shelf stocks up to three of each |
| Market | three airframes a week, each drawn with weight 20 minus the catalogue's availability threshold (a Devastator nineteen times a Warhawk); each is new at even odds (`UsedPlaneShare`), sold in its type's stock fit at the airframe plus parts, or used, at its value less the repair quote and never under a quarter of the new price (`UsedPlaneFloor`); every plane, new or used, carries the trader's markup, a whole percent from 20 to 40 drawn per port per week (`PlaneMarkupMin`, `PlaneMarkupMax`); up to four guns of each calibre, four engines of a random size and id, all at the catalogue price |
| Selling | planes, guns, engines, specialist rounds and rockets at 40 % of the catalogue price, a damaged gun or engine at half that, a part-package pro rata, slug never; a broker pays 80 % for the parts it seeks (see [Brokers](#brokers)); a plane sells whole, at 40 % of its catalogue value as built less the hangar's repair quote for it, never below $0, and nothing goes to the hold |
| Broker's deals | a broker offers 2 to 4 deals for the week, a port's own once it likes the gang (`BrokerDeals`), each guns, an engine or rocket racks, or at 15 % a used plane (`BrokerDealPlaneChance`), whatever the port's shelf carries, at a whole 20 to 40 % under the market price (`BrokerDealDiscount`), open 3 to 6 days (`BrokerDealDays`) from an opening day of its own within the week; each sells once, on the MARKET tab's BROKER filter |
| Search request | the broker in port finds one gun, engine or rack of rockets, never a plane, at the market price plus 50 % (`BrokerSearchMarkup`), paid when placed; it reaches the hold 5 days later (`BrokerSearchDays`), in port or under way |
| Radio reports | with a fit radio operator aboard, the deals the ports' own brokers would sell the gang at other ports within 300 / 1,200 / 3,000 km by the radio room's level (`RadioDealReachKm`) plus 100 km per point of the operator's skill (`RadioDealReachPerSkillKm`), measured from the mooring, or under way from the port the zeppelin is heading to; none without one |
| Salvage | each gun and engine of a wreck ruined at 85 %, each munition at 30 %, an airframe left at 25 %; 5, 10, 15, 25 or 35 salvage points by skulls, one per $100 of an item's catalogue value; 40 % of the market price when sold at once; a part kept carries no mark and sells as a bought one |
| Rescue | 4 % of the board's offers (`RescueChance`) at 1.3 times the fee band (`RescueFeeFactor`); a wingman down behind the lines is offered one at 20 % (`RescueOfferChance`), posted 4 days (`RescueExpiryDays`), and leaves the crew 7 days after he went down (`RescueMaxDays`); the pickup's landing run is the `Rescue*` geometry tunes |
| Train defence | 5 % of a railed biome port's offers (`TrainDefenceChance`) at the client defence's 1.3 times the fee band; the train runs at 15 m/s (`Train.Speed`), at most 8 minutes (`TrainRunMostMinutes`), a route under 4 (`TrainRunLeastMinutes`) down to its 3 km shortest as it is |
| Train attack | 5 % of what a railed biome port's offers leave after the train defence (`TrainAttackChance`) at the fee band; its run as the train defence's; each gun car costs one flak battery's value (`FlakBatteryValue`) out of the budget |
| Pilot stats in flight | the effects at 9 (`FullPilotBonus`), SixthSense's marker steps by rating (`SixthSenseStatusSteps`); "Pilots" above |
| Air race | a tenth of the offers where the world has a course (`AirRaceChance`), three rival bots (`AirRaceRivals`) in a 5-minute window (`AirRaceMinutes`), a stake in $500 steps (`AirRaceStakeStep`) up to $5,000 (`AirRaceMaxStake`); first pays four times the stake, second twice, third the stake back (`AirRacePurses`) |
| Unique contracts | offered from 10 fame (`UniqueFameThreshold`), the fee the middle of the threat's band times the job's factor and 1.5 (`UniqueFeeFactor`); an exhibition brings 3 fame (`ExhibitionFame`) by the share of its zones flown; with no preset left an empty unique place draws a scenario on 0.25 of refreshes (`ScenarioOfferChance`) |
| Rival strength | a living ace adds 5 (`RivalStrengthPerAce`), each rival plane downed takes 2 off at once (`RivalStrengthPerDown`); from week 4 (`AllyFromWeek`) a gang under 50 (`AllyWeakBelow`) allies with one from 70 (`AllyStrongFrom`), and an ally's flight joins a sortie against its partner at 50 % (`AllyJoinChance`), 4 km beyond the centre (`AllyDistance`) |

The intended feel: the first two weeks are tight and every sortie matters, a well-run gang is
comfortable by the end of the first region, and the zeppelin upgrades are the long-term money
sink.

## Roadmap

Each phase ends in a playable state, so the design is tested at the controls before the next
phase builds on it.

1. **The loop on one world.** `CareerState`, the ledger and the calendar, and a contract board
   with two job types (patrol and strike) on one chapter, generated by seed, with added ground
   targets. Ammunition is stock in the hold, zone damage and damaged parts carry between sorties,
   the debrief bills repairs. One port, no travel, no crew skills.
2. **Wingmen and the market.** Pilots with skills mapped to the AI, hiring, wages, injury. The
   market and the parts hold, the hangar fitting from stock. Salvage. Paint per plane, with the
   hangar's paint screen copying one plane's scheme onto the gang.
3. **The zeppelin and travel.** The strategic map with all five regions, ports, travel days and
   fuel, zeppelin modules, launch and recovery, base defence.
4. **The full board.** The remaining job types, negotiation, modifiers, bonus objectives, prizes
   and the ladder boarding.
5. **The living sky.** Standing, heat and fame, rival gangs and named aces, events, the Articles
   and morale, mutiny and traitors, the debt collectors' attack on the zeppelin.
6. **Legends and co-op.** The Legends acts on the calendar, guests in the wingman seats with their
   relaunch, the career options (starting region included) and Ironman.
7. **Generated worlds (exploratory).** A single desert-mesa biome as a prototype outside the
   career, judged at the controls beside a chapter world. Only if it holds up: the generator's
   flight data and site catalogue, then new regions on the strategic map, one biome at a time.
8. **Polish.** The sortie ideas are built (PLAN-career-sorties): missions with several waypoints, the recon
   job (#471), the smuggling run (#472) and the rescue (#473) on those routes, ambushes over the region's own ground,
   a crate pickup hook with our own crate models (#464), a bomb weapon type, nation against
   nation contracts (#477) and time of day on generated worlds (#493). The other ideas are backlog
   issues, each planned when it is picked:
   - retirement and its endings (#487);
   - a 3D planning room (#490);
   - an economy retune, salvage value first, after the plan's jobs are in (#494).

The ground-target placer and the prefabs arrive in phase 1, since a strike contract needs them.
The four flight orders and the relaunch arrive with the wingmen and the zeppelin. No career sortie
is measured against the frame budget: the `career-worst-case` suite flies the heaviest sortie the
generator makes (the captain, three AI wingmen and a threat 5 strike) for twelve seconds past the launch
film as a smoke check, and multiplayer sessions with 15 bots and zeppelins are the budget evidence. The generator
places no enemy zeppelin.

## Decisions

The decisions each career phase settled before it was built, one table per phase, numbered as the
phase's plan numbered them. A citation elsewhere names its table ("career-loop decision 36"); a bare
number inside a table cites a row of the same table. Where a later row changes an earlier one, it
says so.

### career-loop (phase 1)

| # | Question | Decision |
|---|---|---|
| 1 | Where the career sits | **A new milestone**, since the campaign is complete and the project is polishing |
| 2 | First playable slice | **The loop on one world**: ledger, calendar, patrol and strike, added ground targets, persistent damage, ammunition stock, one port, no crew skills |
| 3 | Time model | **Days plus a weekly payday** |
| 4 | Damage carried between sorties | **Armour zones and damaged parts**; no airframe wear |
| 5 | Ammunition economy | **Stock in the hold**; slug unlimited and never bought (decision 42), specialist rounds and rockets limited by market stock |
| 6 | Captain shot down with no relaunch | **The sortie ends**; surviving wingmen withdraw, pay only for objectives met, injury roll. In phase 1 there is never a relaunch (no zeppelin on the map) |
| 7 | New ground targets in original worlds | **Allowed in a career sortie**, install models placed as prefabs, checked against the built world; never changes a campaign or Instant Action mission |
| 8 | Menu presentation | Superseded by decision 30: the repo has one presentation, the Original, and no modern one |
| 9 | Starting region | **Player chooses** later; each region has a threat floor. Phase 1 has one region only |
| 10 | The captain always flies | **Yes**; no auto-resolve |
| 11 | A bill cash cannot cover | **The shortfall becomes debt**; cash never goes negative, seizure is a later phase |
| 12 | Where the tunes live | **One C# class**, `CareerTunes`; a JSON override can come later |
| 13 | How repair works | **The whole plane in one action**: one quote in dollars and days |
| 14 | A damaged part in flight | **A damaged gun cannot fire; a damaged engine loses some top speed** |
| 15 | How gun ammunition is counted | **Rounds per calibre and kind**; specialist rounds sold per hundred; slug is not counted (decision 42) |
| 16 | The board's behaviour | **Five slots, daily refill**; offers last 3 to 7 days |
| 17 | Employers in phase 1 | **Kinds only** (nation, corporation, militia, broker); named employers arrive with standing |
| 18 | Save layout | **One file per career plus a backup**, `user://Careers/<name>.json` and `.json.bak` |
| 19 | Wingmen in phase 1 | **The sortie supports all three wingman seats; the starting gang fills one.** Instant Action already flies up to five wingmen (`InstantActionRuntime.FlownWingmen`), so three is in the engine's range. The other seats fill as the gang grows, once hiring and the market arrive in phase 2 |
| 20 | When the site catalogue is built | **At runtime** from the install, cached in memory; nothing derived from game data is committed |
| 21 | Terrain tags (sea, land, flat ground) | **Checked at placement** in the built world (B13), not stored in the catalogue |
| 22 | How an enemy is valued against the threat budget | **Its hangar price times a skill factor**: airframe, middle engine and stock armour at the decoded prices; flak batteries a fixed value |
| 23 | Reinforcements in phase 1 | **One reserve wave on a trigger**: a third of the air budget, released after a delay on a patrol and by the first destroyed target on a strike |
| 24 | A crashed gang plane | **Comes back a wreck**: every zone emptied, engine and mounted guns damaged, repaired at full cost; never lost |
| 25 | How a contract pays | **The fee, plus 25 % of it per secondary met**; an unmet primary pays nothing |
| 26 | The first economy tune | **Sorties take two days and fees are three quarters of the design's bands**, chosen against the simulated curve |
| 27 | A broke gang with no plane fit to fly | **Repairs on credit**: the moneylender pays the shortfall and adds it to the debt |
| 28 | A broke gang with no ammunition | **Slug costs nothing**: every gun carries it without limit (decision 42); specialist rounds and rockets still cost money |
| 29 | A missed payment, later phase | **The debt collectors attack the zeppelin**: lose and the career ends, win and their wrecks are salvage. Recorded in `career-mode.md`; not phase 1 |
| 30 | Where the career screens draw | **In the Original presentation, as remake-only screens on the scrapbook** like the join board, behind a CAREER door under JOIN BOARD on the main menu |
| 31 | How a gang is named | **The player types the name**, which is also the save file's name |
| 32 | The gang livery | **Phase 2**, picked through the hangar's paint screen; recorded in `career-mode.md` |
| 33 | The strategic map's art, phase 3 | Superseded by zeppelin-travel decision 3: the nation polygons are converted from the fan atlas's KMZ and committed in `CSVM/data/career_nations.json` |
| 34 | The career briefing, phase 1 | **The original briefing page over the chapter's map art**, with the generated text and the targets marked; no reveal script, since a generated sortie has none |
| 35 | The career debrief | **The original debrief spread** (title, objectives, kills, hit ratio) with the career's lines on the right page: fee, bonus, rounds and rockets used, damage per plane, the repair quote |
| 36 | A hold short of a specialist round | **A full load or nothing**: a gun carries a specialist round only when the hold covers its whole load, else a full load of slug; a rocket kind only for a full rack. Never a partial or mixed load |
| 37 | The game killed mid-sortie | **The flight is not counted**: the save is the one from before FLY, the contract stays taken and the player may fly it again |
| 38 | Restart in a career sortie | **Throws the attempt away**: the pause menu's Restart rebuilds the sortie from the same spec with nothing applied, like a killed game; Quit stays a failure |
| 39 | The debrief's Planes Downed | **The whole gang's kills**, where the original counts the player's alone |
| 40 | The debrief's fired stock | **One line per kind**, the rounds by calibre and kind and the rockets by type, in the port's words |
| 41 | The starting gang's planes | **Two stock Devastators**, each with the starting wear (`SortieTunes.StartingAirframes`) |
| 42 | Slug ammunition | **Unlimited and never bought**: every gun loads a full load of slug at the flight check; the port does not sell it and the hold does not count it |
| 43 | A gun pair's muzzle broken in one zone | **Silences that side only**: the pair fires on from its other zone at half rate; the gun comes home damaged either way, and falls silent once every one of its muzzles is broken |
| 44 | How a hit damages a part | **A chance that rises with the zone's lost structure**: every hit that reaches a zone's structure rolls each unbroken part there on its own (each gun muzzle and the engine), breaking it at the share of that zone's structure lost, `1 - health / max health`, so a zone with no structure left breaks every part it holds. The rolls are the owning machine's, seeded from the sortie's master per plane; damage carried into a sortie still silences whole guns |

### wingmen-market (phase 2)

| # | Question | Decision |
|---|---|---|
| 1 | Do the flight orders belong in phase 2 | **Yes, all four**, since Talker and Hothead need orders to act on |
| 2 | Pilot growth | **Experience, and the traits Gunslinger, Careful and Hothead**; Greedy, Loyal and Ace of another gang wait for phase 5 |
| 3 | Ground crew roles | **Mechanic, Quartermaster, Surgeon**; gunner and navigator in phase 3, radio operator in phase 4 |
| 4 | Pilot skills to the AI | Pilots are rated on the six tabletop stats, each setting the AI stat of its name; DareDevil, StunRecovery and Talker are rolled once per pilot, saved and hidden (see [Pilots](#pilots)) |
| 5 | Whether a damaged wingman runs home | **Original stats only**; a damaged wingman fights on, withdrawal comes with the relaunch in phase 3 |
| 6 | What decides "bailed" | **The voice dispatcher's Constitution roll** becomes the bail-out fact, carried on the down event into the result, so the cry matches the injury roll; capture waits for phase 4 |
| 7 | The captain's injury | **Rolls, never dies**: killed becomes badly hurt; while out, the calendar skips to recovery with wages, debt payments and interest charged |
| 8 | Hiring | **A weekly pool rolled from the seed**: pilots and the three roles, a fixed asking wage by skill and role (pilots $150 to $900, crew $100 to $400 a week), no signing fee, free firing; the wage bill is the sum of wages |
| 9 | Who spends experience | Sorties earn experience toward levels, and each level gives stat points the player spends on the crew page on the stats of their choice |
| 10 | Ground crew growth | **None**: ground crew keep the skill they were hired at |
| 11 | Which parts are hold stock | **Guns (by calibre, a twin counts as two) and engines**; armour presses and hardpoints are bought at the catalogue price when fitted |
| 12 | Where fitting happens | **`OriginalHangarScreen` in a career mode**: the airframe tab locked, engine and gun choices limited to the hold, a part taken off returns to it, armour and hardpoints charge the ledger |
| 13 | Paint | **Per plane**, with an "apply to the gang" action on the Paint tab that copies the scheme onto every gang plane |
| 14 | A new plane's paint | **Bought planes arrive in stock paint, salvaged ones in the enemy faction's paint** |
| 15 | What the market sells | **Bare airframes**, rolled weekly by the catalogue's availability at the catalogue airframe price, beside guns and engines |
| 16 | Selling | **Planes, guns, engines, specialist rounds and rockets sell at 40 %** of the catalogue price, a damaged part at half that; the 60 % broker waits for phase 3 |
| 17 | Which downs leave a wreck | **Enemies the gang downs over land, when the primary objective was met**; downs over water are lost |
| 18 | What a wreck yields | **Its guns, engine, unfired rockets and a package of rounds**, each with a chance to be ruined, munitions the likeliest, plus a whole airframe about one down in 20 (PLAN-career-logbook G84, the user's decision, in place of the decision 6 bail); no armour, no cargo |
| 19 | How much salvage | **Salvage points set by the contract's skulls and the negotiated terms** (tunes), each item costing its catalogue value in them; a taken item goes into the hold or sells at once at 40 %, on a salvage page after the debrief |
| 20 | A picked airframe | **Bare, in the enemy's paint, zones whole**; its engine and guns are separate picks |
| 21 | Order controls | **Four bindable actions**; on a pad, held Y plus a d-pad direction (Y is respawn, used only when crashed), on the keyboard four free keys; each order shows as a HUD message |
| 22 | How a pilot's stats weight an order | **Always obeyed, after a delay**; a Hothead ignores Cover. The hidden Talker sets the delay and how tight a Cover escort holds |
| 23 | The frame-budget proof | **No perf item**: a headless suite flies the seeded worst case once; the user's multiplayer sessions with 15 bots and zeppelins are the budget evidence; the roadmap's frame-budget line is struck |
| 24 | Version 1 saves | **Migrated**: the starting crew from the seed, an empty parts hold, each plane's paint kept; a unit test pins the upgrade |
| 25 | A gang without a role | **Phase 1's tunes apply** (repair cost and days, catalogue prices, a base recovery time); a hired member improves on them by skill; the starting gang has a mechanic |
| 26 | The mechanic's work | **An hour queue beside the yard**: each fix costs work hours, the mechanic has hours per day by skill and works the player's queue, a plane is fit once its last fix is done (several small fixes in one day), in-house repair costs less; the port yard keeps phase 1's whole-day repairs. Later the mechanic also works while travelling, away from port yards |
| 27 | Seating on the flight check | **The captain flies seat 1; each wingman seat picks a pilot and a plane**, defaulting to the fittest pilots in the last pairing; injured pilots cannot be seated; a seat with no pilot stays empty |
| 28 | The lasting penalty | **A chance to lose one skill point** when badly hurt; wages run while out; negative perks are a later idea |

### zeppelin-travel (phase 3)

| # | Question | Decision |
|---|---|---|
| 1 | Scope | **The roadmap's phase 3 plus phase 2's four deferrals**: the strategic map with five regions, ports, travel days and fuel, zeppelin modules, launch and recovery, base defence; the 60 % broker, gunner and navigator, the mechanic while travelling, the wingmen's withdrawal |
| 2 | Which worlds fly | **All eight**. The user: "We could use the instant action missions for them": the site harvest reads each chapter's instant action missions as well as its campaign missions, so the thin worlds (C1B, C1C, C2B) get sites, and the briefing loads a chapter through `IA1` instead of `M01` |
| 3 | The map's art | The user: "In tmp there is a kmz file with the nation's that we could use", then **commit the polygons**: a tool script converts the KMZ atlas's North American nation polygons (lat/long) into a committed, simplified data file whose header names the source; the user takes the provenance. Supersedes career-loop decision 33 (a trace of the Wikimedia PNG) |
| 4 | Ports | **One port per world**: eight; Northwest has three (C1, C1B, C1C), Hollywood two (C2, C2B), Hawaii, Colorado and Manhattan one each; a port's contracts fly its own world |
| 5 | Port state | **Every port remembers**: each port keeps its board, shelf and recruit pool in the save and restocks weekly whether or not the gang is moored there; stock bought out stays bought until that port's restock |
| 6 | A contract and travel | **Moored until flown**: TRAVEL is refused while a contract is accepted; fly it or abandon it first |
| 7 | Travel days | **From distance**: days = great-circle km between the ports / 800, rounded up, clamped to 1 to 6; fuel $200 a day times the engine level's factor; engine upgrades cut days |
| 8 | Difficulty by region | **The threat floor rises by region**: Hawaii 1, Northwest 1, Hollywood 2, Colorado 2, Manhattan 3, all up to 5; fees follow the skulls. Careers start in Hawaii, and a version 2 save moors there |
| 9 | The map page | **One page with a Hawaii inset**: the mainland projected from the polygons, nations filled and outlined, Hawaii in a corner box; port pins, a click shows days, fuel and threat floor, then TRAVEL; no pan or zoom |
| 10 | Modules | **Six now**: Hangar deck, Machine shop, Crew quarters, Gun deck, Gas cells, Engines; Radio room, Cargo hold and Brig come with phase 4 |
| 11 | Upgrades | **At shipyards, for days, upkeep on levels above 1**: every module starts at level 1; shipyards at Hollywood (C2), Sky Haven (C4) and Manhattan (C5); $8,000 to level 2, $20,000 to level 3, taking 5 and 10 days, during which the zeppelin cannot travel but the port's contracts still fly; upkeep adds $150 per level above 1, so a new career's bill is unchanged |
| 12 | Caps | **A hard cap on adding**: with the hangar deck full, buying an airframe or picking a salvage airframe is refused (selling one at once still works); with the quarters full, HIRE is refused; a save already over a cap keeps everything |
| 13 | The zeppelin on the sortie map | **Near the mooring only**: each port has a mooring point in its world, taken from the zeppelin positions its campaign and instant action missions author; a sortie whose objectives lie within about 6 km has the zeppelin, launches from it and can relaunch; farther sorties start in the air with no relaunch; the board shows which |
| 14 | Launch and recovery | **Trapeze drop, the hook ends it**: the captain starts on the trapeze and drops (CM19's launch hook reused), the wingmen launch from the cargo bay like AI fighters; once the objectives are met, hooking up through the approach cone ends the sortie with the hookup cutscene; ending it any other way charges a ferry fee per plane flown |
| 15 | Relaunch | **Pick the plane**: once downed with the zeppelin on the map, the relaunch unused and a fit spare plane aboard, the HUD offers the relaunch; the respawn button opens a short list of the fit spare planes and launches the pick from the trapeze; waiting about 10 s, or an injury roll of badly hurt, ends the sortie; the injury is applied after the sortie |
| 16 | What starts a base defence | **A travel ambush**: each trip rolls an ambush chance (about 15 %, rising with the destination's threat floor, cut by a navigator); a base-defence sortie on the destination's world, with no contract pay and salvage from the attackers |
| 17 | Losing a base defence | **Crippled, not lost**: a fallen hull, or the captain down with no relaunch, loses; the attackers plunder about 25 % of the cash; the gas cells are wrecked and the zeppelin travels at half speed until they are repaired at a shipyard or by the mechanic. The career-ending fall waits for phase 5's collectors and phase 6's Ironman |
| 18 | The gang's hull | **The Pandora**, the Fortune Hunters' zeppelin; where a world cannot load it, that world's own friendly or cargo zeppelin stands in |
| 19 | The broker | The user: "3. But only available by chance rolled by the weekly change": **any port can have a broker this week**, by a chance rolled at that port's weekly restock; the broker pays 60 % for salvage-marked parts in the hold; bought parts sell at 40 % everywhere |
| 20 | Gunner and navigator | **The best fit one counts**, as with the quartermaster: the gunner's skill sets the aim of the zeppelin's turrets in a base defence (with none aboard they fire at skill 0); the navigator cuts trip days by 5 % per skill point (rounded, never below 1) and the ambush chance by 1 point per skill point; both join the recruit pool on the ground-crew wage band |
| 21 | Wingmen when the captain is out | **The sortie ends at once, on partial pay**: the surviving wingmen count as withdrawn (no more damage, no injury roll), and the debrief pays the objectives met so far |
| 22 | The ambush fight | **Raider waves, won when all are down**: fighters drawn like a contract's opposition at the destination's threat floor, in two waves, the second arriving when the first is half gone; gas cells lost stay lost even in a win, and slow travel until repaired |
| 23 | The map's ground | **Natural Earth under the nations**: the public-domain Natural Earth raster (Cross-blended Hypsometric Tints with Shaded Relief, 1:10m) cropped to the mainland and a Hawaii box, scaled to about 2048 px wide and committed; the nations are drawn semi-transparent over it. The projection is open (see C21) |
| 24 | The thin worlds' ports | **A1's research stands**: C1B La Push, C1C Astoria, C2B Catalina; the design's Legends table follows (CM06 at Astoria, CM14 off Catalina, CM15 in the Mojave) |
| 25 | The zeppelin page | **The port's fourth page** (AMMUNITION, MARKET, SELL, ZEPPELIN), as C22 built it |
| 26 | Friendly fire on the Pandora | **Blocked**: the captain's and the wingmen's rounds do not hurt the gang's hull; raiders do |
| 27 | Repairs on a trip | The user: "So work orders are the same, but when im at port it repairs faster, because of better facilities." **One work queue**: the mechanic works it everywhere, his hours times 1.5 in port and 2 at a shipyard port; without a mechanic the port's crew works it at the fixed yard rate in port and nothing is done on a trip. The separate yard countdown goes |
| 28 | Crew odds and the quarters | **As A5 and A4 built them**: even odds over the five ground roles; the captain counts toward the quarters cap |
| 29 | The salvage mark | **As A6 built it**, the one-live-row sale page included |
| 30 | The ferry fee | The user: "$250 dollar is too steep ... Scale with threat but make that starting fee cheaper 50$ on level 1 and increase by 50$ per level": **$50 times the contract's threat, per plane flown**; the 120 s window home and the 400 m floor stand |
| 31 | The phase 3 tunes | **Start with the values as built** (travel, fuel, ambush, module factors, cell repair, broker, the 6 km near radius); retune after the at-the-controls batch |
| 32 | Gas cells against torpedoes | Gas bags take only torpedoes (`wep_14`, 200) and `wep_28`, and a bag has 120 hp, so x1.25 and x1.5 did nothing. **Level 2 is x1.75 (210 hp, survives one torpedo); level 3 is x1.75 and self-sealing**: a damaged bag that has not burst regains hp during the fight, so spaced attacks fail. The seal's rate and delay are B15's provisional call 11 |
| 33 | The night's provisional calls | **Accepted as starting values** (every "provisional, user to confirm" in phase 3's items), to retune after the at-the-controls batch |

### full-board (phase 4)

| # | Question | Decision |
|---|---|---|
| 1 | Job types | **The core six plus the duel**: cargo raid, zeppelin assault, prize capture, escort, bounty, base defence for a client, duel. The user: "+ duel (should be easy implementing fighting an ace). Air race wager i dont know if i want that instead of flying myself." Smuggling run, recon, rescue and the race wager wait for a later phase |
| 2 | Negotiation points | **Fixed plus the radio room**: every contract offers 2 points, the Radio room adds 1 per level above 1; phase 5 adds standing. Terms: Fee, Salvage, Expenses. "No questions" waits for phase 5's heat |
| 3 | Prizes | **Sell or ransom**: a captured transport's cargo goes to the Cargo hold and sells at a port; a captured zeppelin is sold or ransomed at the debrief. The user added: "a small chance (5%) that cargo is a fitted plane that gets added to the hangar or if the hangar is full player can choose to sell it or sell a plane that he already has." Keeping a zeppelin as a second hull is later |
| 4 | The Brig | **Ransom only**: the Brig module's level sets how many captives it holds; a captured prize's pilot is held and ransomed for money at a port. Recruit and release come with phase 5's standing |
| 5 | Modifiers | **Weather, night and a hidden ambush**: weather and time of day through the existing weather system, shown on the board; a hidden ambush wave the radio can reveal. A third party and the double-cross wait for phase 5 |
| 6 | Bonus objectives | **Hidden until the radio reveals them**: a contract may carry one or two (no gasbag lost, finish under a time, capture instead of destroy, a specific weapon kill); the Radio room at level 1 reveals none on the board, level 2 one, level 3 all. Hidden ones still pay and are named in the debrief |
| 7 | The radio operator | **The operator reveals, the room caps**: a ground role like gunner and navigator; the Radio room's level sets the most that can be revealed; with no operator aboard nothing is revealed, a skill 5 or better operator reaches the room's cap. Negotiation points come from the room alone |
| 8 | The Cargo hold | **A crate cap by level**: 4 / 8 / 14 crates at levels 1 / 2 / 3; a full hold refuses more crates at the debrief (sell at once at a discount instead), as the hangar deck refuses planes. Cargo sells at any port, and some ports pay more for some goods |
| 9 | Aces for bounty and duel | **A rolled ace per contract**: a name, a plane and paint, skills 7 to 9, kept only for that contract; phase 5 makes aces persistent rivals |
| 10 | Boarding (the ladder switch boards nothing) | **Surrender, then hook on**: a prize whose engines are dead or whose escort is down surrenders (stops, shows a marker); flying through its approach cone, as the hookup on the Pandora does, boards it: B13's hookup rows on hulls that author them, else a cone placed under the hull |
| 11 | Night (no time-of-day control) | The user: "Built in missions areas keep their day/night. The procedural mission can change time later": **no rolled night**; a world's own day or night stands (C1B and C5 night), and generated worlds may choose a time later |
| 12 | Cargo raid (no crate pickups, no transport planes) | **Raid a cargo zeppelin**: the convoy is a cargo zeppelin with an escort on a route; it surrenders like a prize and hooking on takes its crates, destroying it takes nothing. The user, for later: "I would add a similar animation to the ladder pickup with a hook on the plane to pickup crates from the ground" |
| 13 | Client defence's hull rule | **Lost at half the bags**: a client hull is lost when half its gas bags (rounded up) are down, on every world, instead of its record's `num_healthy_required` (C3's `cargozep1` needs all 5 of 5) |
| 14 | Ground defence | **Added to phase 4** (B19): defend a client's ground site (a depot or airfield cluster from the strike's placer and prefabs) against raider waves that bomb and strafe it, on worlds with a target model. The user asked whether CM02's Balmorals carry an AI bomb: the weapon table has a glidebomb (`wep_25`, "gb"); B19 checks CM02's loadouts and uses it for raider bombers if so |
| 15 | The duel's rules | **Guns only**, both planes, as the design's honour challenge; the user: "Bonus if >70% hit rate": a duel's bonus is a hit rate above 70 %, in place of the weapon-kill bonus |
| 16 | The night's provisional calls | **Accepted as starting values** (every "provisional, user to confirm" in A1 to C22, B15, B16), to retune after the at-the-controls batch |
| 17 | Ground defence's raider ordnance (no AI aircraft carries the glidebomb; CM02's bombs are scripted drops) | **Rockets now, bombs later**: B19's raiders fly their stock HE rockets and guns. The user: "i plan to later add new weapons where bombs could be a new type", so a bomb weapon type is a later item, not B19's |

### living-sky (phase 5)

| # | Question | Decision |
|---|---|---|
| 1 | Scope | **All of it, one plan**: the roadmap's phase 5 plus every phase 4 deferral that hangs on it |
| 2 | Who standing is held with (only four employer kinds exist) | **Factions as data.** The user: "the "militias" from instant actions are mixture of pirate gangs and security corporations. i think only the hollywood knights are a real militia. They fly in there liverys. Every mission has two faction the one we fly for and against. reputation los should should be not as string as reputation gain, so if we want we can keep a balance. As the crimson skies lore is extensive we want to later add more factions". Each contract names an employer and a target faction; standing per faction; a loss smaller than a gain |
| 3 | Where rivals come from | **The lore pirate gangs from the faction data**, each career rolling the active ones, their home regions and named aces, in their own liveries. The user: "Sacred Trust or Sacred Trust Incorporated is a security company not a pirate gang" |
| 4 | How a career ends | **The collectors' fall ends it**: losing the collectors' fight with the hull down ends the career, with a final debrief and the save readable as finished. Every other base defence still cripples; Ironman (phase 6) adds the captain's death |
| 5 | Heat thresholds | **All four**: 25 the fee, 50 bounty hunters on the road and in sorties, 75 lawful ports closed and a hunted region (a raised ambush chance on trips there, no map entity), 100 a persistent law ace and a navy zeppelin in a base defence |
| 6 | How a third party fights | **By whom it hunts.** The user: "Bounty hunters after me=> join enemies, Bounty hunters could hunt the enemy pirate gang, they join my team. Pirate hunters/a 3rd pirate gang that attack everyone are in team 3. That could give us a story element later where pirate gangs join alliances. And if we have very good standing with a faction they sometime send us support." Alliances are later |
| 7 | A traitor wingman's fate | **Down or gone**, with the user's change: "but plane comes back wrecked in the hangar not in the salvage pool". Shot down: the plane comes home wrecked to the hangar, the traitor dies or goes to the Brig on a bail-out. Alive at the end: they fly off with the plane, which is lost, and join the rival who paid them as a named ace with a grudge |
| 8 | Events | **About 15, a few with sorties**: the design's six plus about nine tied to phase 5's systems; fired on arrival, at payday and on a trip (held until the zeppelin moors). Event sorties reuse existing jobs |
| 9 | The double-cross | **A hostile pickup in flight**: a hidden modifier like the ambush, rolled more on broker work and low standing; once the primary is met the employer's own flight attacks; beating it pays the fee plus their salvage and drops the employer's standing; a good radio room can reveal it |
| 10 | An ace after a fight | **Downed is out, escaped returns**: downed is killed, or captured into the Brig on a bail-out roll; an ace alive at the end comes back later with a skill point or a better plane and a grudge; the rival promotes a replacement over a few weeks. The user's change: "but dont end the gang. They get a new leader but loose the grude": beating a leader gets the gang a new leader and resets its grudge |
| 11 | When the collectors come | **After a warning**: the first missed debt instalment is a warning event (pay now with a penalty, or not); a second missed instalment while the first is unpaid sends the collectors, a base defence at the mooring; winning clears the penalty and leaves their wrecks as salvage |
| 12 | What standing changes | **Board, negotiation points, shelves, mooring and support**, with the user's change: "faction with bad standing offer contracts too so we can back into good standing. but at worse conditions". A disliked faction never offers nothing, only worse terms |
| 13 | Where the new state shows | **One new Reputation page** from the ledger (heat, fame, standing per faction, the rivals with their grudge and aces); the Articles and morale on the crew page; events in the existing message box with two or three buttons |
| 14 | Who owns a port, whose law heat answers to | **The map's nations are factions** of kind nation: each owns its ports and is the law there (the heat fee, the closed ports) and offers lawful work. British, Russian and German stay foreign factions in their liveries; a map nation, which has no Instant Action livery, flies its own `paint` of `career_factions.json`. Heat stays one gang-wide number |
| 15 | Enemy airframes (the generator weighs its draw by the availability column, which `docs/org/hangar.md:106` decodes as the campaign unlock threshold, so the latest unlocks come most often: Warhawk 21 %, Hellhound 18 %, Firebrand 13.5 %; the user: "i see a lot of heavy planes") | **Each faction flies its own planes**: the target faction's enemies draw from its Instant Action group's aircraft list; a faction with no list (the map nations) draws from the airframes unlocked by the contract's threat. The user: "i want it on in phase 5" |
| 16 | Heat 75 with every port lawful (all eight ports belong to a nation, so closed lawful ports would refuse every trip and the hunted region could never be reached) | **Sky Haven is lawless**: the Colorado port answers to no nation, never charges the law's fee, never closes and never refuses a mooring, so a wanted gang can always run there to lie low; more lawless ports can come as data later |
| 17 | How many rivals (the design's three to five exceeds the four pirate gangs the data has) | **All four**: Black Hat, Black Swan, Medusa and Broadway Bomber are active in every career (`HeatTunes.RivalCount` 4). The user: "all four" |
| 18 | The debrief's "3 others -2" (a met contract lowered each of the employer's other enemies by 2, up to a dozen factions for a pirate employer) | **Drop the side effect**: a met contract moves the employer and the target only. The user: "Drop the side effect" |
| 19 | The relaunch refused a captain rolled badly hurt at the down, even one who bailed out (zeppelin-travel decision 15) | **Badly hurt is out**: the rule stands. The user: "Badly hurt = out" |
| 20 | Pirate hunters needed a gate decision 6 did not name (a flat chance put them on pinned seeds at heat 0) | **From fame 10**, as B11 built it. The user: "10 fame for pirate hunters is ok" |

### legends-coop (phase 6)

| # | Question | Decision |
|---|---|---|
| 1 | What phase 6 covers | **All four, one plan**: Legends acts, co-op guests, career options, Ironman. The smuggling run, recon, rescue and the air race wager are not part of the phase |
| 2 | How an act gets onto the calendar | **Fixed dates, 6 weeks apart**: act 1 opens in week 4, then weeks 10, 16, 22, 28; the warning shows 2 weeks ahead. Tunes |
| 3 | A failed Legends mission | **Retry after repair days**: the act waits on that mission; repair and rest cost days and money; a failure pays nothing; giving up skips the rest of the act |
| 4 | How an act pays | **A fee per mission, rising by act**: each mission met pays a fixed fee above the best board contract of the act's threat; fame per mission and a bonus at the act's end. Tunes |
| 5 | The British as a story side | **They are a faction**: `british`, a foreign nation. The user: "There are no red skulls. Do we have the British as faction?" |
| 6 | Legends and the living sky | **Standing moves, heat does not**: a met mission moves its story employer +10 and target -6 like a contract; no heat, no rivals. The user: "But on some missions the fortune hunters fly for themselves. So no employer faction for those missions" |
| 7 | Who flies a Legends mission | **Authored seats only**: the captain in any gang plane, plus one gang wingman (skills, plane, stored damage) where the mission authors the seat; eight missions are solo |
| 8 | Which story planes the gang keeps | **Both kinds**: the planes the story swaps the pilot into and the campaign's named reward planes join the hangar once their mission is met; nothing else gives them |
| 9 | The career's clock during an act | **Paydays run, the rest waits**: the weekly bill charges; events and attacks on the zeppelin are held until the act ends, then come due; travel is locked to the act's region |
| 10 | Guests in a Legends mission | **As campaign co-op does**: up to three guests join as extra planes; the gang's AI wingman keeps the authored seat; the campaign co-op code runs unchanged |
| 11 | A guest's plane | **The host assigns it**: in a contract a guest takes an AI wingman's seat and plane from the host's flight orders; in an act the host picks a hangar spare for each guest, and a guest left without one flies the campaign co-op's stock plane on loan. The guest may change the plane and its loads on its own flight check |
| 12 | The relaunch in a Legends mission | **No relaunch in acts**: the mission fails (decision 3) once every human is down, so a captain flying alone fails it by going down; a downed guest spectates. Contracts keep the relaunch for the captain and each guest |
| 13 | What a guest sees between sorties | **The co-op lobby** and a short result after a sortie. The user: "For now later they should have some way to interact with hangar, market, crew... Host decides if they may access that." The browsing and the host's per-guest switch are in [Co-op](#co-op) |
| 14 | Which options to build | **Starting region and position, economy, pilot death, second chances**, plus Ironman. The user: "Second chances should offer a restart dialog when a mission fails." |
| 15 | The starting positions | **Debt-ridden** as today (6,000 cash, 25,000 debt). **Privateer**: 3,000 cash, no debt, a letter of marque from the starting region's nation (standing 40 with it, heat decays twice as fast). **Notorious**: 40,000 cash, no debt, heat 60, standing -30 with every map nation. Tunes |
| 16 | A far start against the act dates | **Story order, fixed dates**: a far start travels early or skips act 1 |
| 17 | The economy setting | **A quarter either way**: Generous fees x1.25 and costs x0.8; Harsh fees x0.8 and costs x1.25; starting cash and debt are not scaled. Tunes |
| 18 | Quitting mid-sortie under Ironman | **A failed sortie**: the launch is saved; a quit or crash counts as failed: no fee, the contract lost, ammunition spent, planes keep their launch damage, no one hurt |
| 19 | The captain's death | **Pilot death governs everyone**: under Ironman a captain's Killed roll stands and ends the career with a final debrief; Pilot death Off spares everyone, the captain included; without Ironman the captain is never killed |
| 20 | Retirement | **Later**: retirement and its endings are #487 |
| 21 | Which sorties offer the restart | **Every sortie**: contracts, base defences (the collectors' fall included) and Legends missions. Second chances defaults On; Ironman forces it Off |

## Open questions

None at present.

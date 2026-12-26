# Making a career scenario

A scenario is one authored mission: a world, a job, the targets and markers on its chart, a
briefing, the enemy and friendly flights, the zeppelins and the gang's seats. CSVM has a built-in
editor for them. You lay the mission out on a chart, fly it as a test flight, and share it as one
file. In a career, a port's board offers it as a unique contract, and the career sets its pay from
the opposition it fields, never from the file.

## Opening the editor

The editor opens from the command line only. Start CSVM with `--scenario-editor`. The extra `--` on
its own is required. On Windows, from a terminal in the CSVM folder:

```
CSVM.exe -- --scenario-editor
```

On Linux or the Steam Deck:

```
./CSVM.x86_64 -- --scenario-editor
```

No career save is needed. To open one of your own scenarios straight on its order sheet, add its
id: `--scenario-editor=my-patrol`.

To fly a scenario file without the editor, `--scenario-flight=<file>` opens its flight check
directly, for a file anywhere on disk.

## The scenario list

The editor opens on the list, on the right-hand clipboard:

- **Yours** are the scenarios in your `Mods/Scenarios` folder.
- **Shipped** are the scenarios that come with CSVM. They open read-only: **Duplicate** one to make
  an editable copy.
- **Skipped** lists files that did not load, each with its reason.

**New** starts an empty scenario. **Import** copies a scenario file (`.json`, or a `.zip` holding
`scenario.json`) into your folder. With a scenario selected, **Open** shows its order sheet, **Fly**
goes to its flight check, **Export** writes one file to share, and **Remove** deletes your copy.
A player scenario installed as a zip also opens read-only.

Esc on the list quits the editor.

## The order sheet

The chart is on the left, the order sheet on the right.

**1. Name, world and job.** The name is what players see on the board. **World** is a chapter's
ground or a generated biome. A chapter with more than one chart has a **Chart** button that steps
through them. A generated world has a seed field and **Reroll**, and its map draws a moment after
the seed changes. A generated world also has **Time**: dawn, day, dusk or night. The scenario
flies at that time in a test flight, on a career board and for a co-op guest. A chapter flies its own sky and has no Time.
**Weather** lays clouds, rain or dust over the sky. A generated world offers the kinds its biome has:
clear, light cloud, cloudy and overcast everywhere, rain and storm in Appalachia and the islands,
sandstorm on the plains and in the desert. A chapter offers as authored, which flies the mission's
own sky, then clear, cloudy, overcast, rain and storm. Light cloud on a generated world and as
authored on a chapter change nothing. Changing the world keeps the weather when the new world has
it, and otherwise goes back to the new world's default. A co-op guest flies the same weather, as
long as it holds the same scenario file. A storm flashes lightning. A sandstorm is a layer of dust
near the ground with clear air over it. Inside rain, a storm or a sandstorm every pilot and gun notices
a target from less far. On a career board the scenario's line names its weather, and rain pays 5 % and a storm
or sandstorm 10 % on top of the fee. **Job** is what the
gang is hired to do.

**2. Briefing.** The text the captain reads before the sortie, as you write it.

**3. Hostile flights.** Each line is one flight: its wave, count, plane, skill and patrol. Click it
to open the flight's page, where its fields stand one a line under **Identity** (militia, plane,
count, wave), **Pilots** (skill, ace) and **Patrol**; **< Orders** or Esc goes back. A militia
only flies the planes it flies in the original game. Skill is a tier (Rookie, Regular, Veteran,
Ace) or **Stats**, which shows nine ratings, each 0 to 9 or **own** (the airframe's own value).
Tick **Ace** on a flight to make its lead plane the mission's named ace, and give the ace a name.
The patrol pick sets what the flight flies before it engages: **ring** (a plane circles its wave's
entry, or a later wave with no entry flies in and circles the centre, at its **Ring** radius, 800 m unless
changed), **no patrol** (it flies at the
action), or a world net by its chart label (**N1**, **N2**, ...). With the pick open, the net under the pointer is drawn on the chart in yellow, whether or not **Show nets** is on. A flight with a patrol shows **engage**
(how close the gang must come to a plane, or to its patrol, before it attacks, 2000 m unless changed, 1200 m when the scenario flies at night) and **leash**
(how far from its patrol it chases before it turns back, 3000 m unless changed).
**+ Flight** adds a flight and **X** beside its line removes it.

**4. Waves.** Wave 1 is in the air at the start. Waves 2 to 20 wait, and **Later waves join when**
sets what brings each one in: a delay, a target destroyed, half the wave before down, or an alert.
Such a wave counts from the wave before it, and always joins once that wave is all down.
Each later wave has its own **Wave N joins when** row: **as later waves** follows the row above, or
pick the mission start, a delay after the start, half or all of a named wave down, a target
destroyed, or an alert. Waves whose triggers come true together join together.

**5. Zeppelins.** **Zeppelin aloft** puts an enemy hull in the air. The friendly side can have one
too, and the gang's own zeppelin can be present.

**6. Gang seats.** The captain plus up to three wingmen. Each seat is **player's pick**, or a fixed
plane. A fixed plane is a loan for that sortie: it costs the gang nothing if it is damaged or lost.
**+ Wingman seat** adds a seat. A duel has no wingmen and no friendly flights.

**7. Friendly flights.** Allied planes that fly with the gang from the start, in their militia's
paint. They do not lower the pay.

## Markers on the chart

**Generator places** lets the game place everything, as it does for a generated contract. **Placed
on the chart** lets you place it yourself with the marker tools under the chart. Only the tools the
job uses are shown:

| Marker | Used by |
|---|---|
| Player start | every job |
| Enemy entry | every job except a duel |
| Target | strike |
| Building to defend | ground defence |
| Waypoint | patrol |
| Checkpoint | recon and smuggling |
| Drop | smuggling, flown as the last checkpoint |
| Enemy zeppelin | where the enemy hull starts |

Pick a tool, then click the chart to place a marker. Drag a marker to move it, and right-click it
(or **Strike off**) to remove it. There is one start, one drop, and one entry per wave; placing
another moves the one you have. An entry's pin shows its wave, for example **E2**.

A picked marker shows its fields under the chart: its X and Z, a type for a target (supply dump or
flak battery), a heading and height for a start or entry, and the wave an entry brings in. An empty
heading faces the action, and an empty height lets the game choose.

**Show nets** draws the world's nets on the chart, faded, edged with a dark rim and labelled as the
patrol pick names them. A net a flight patrols, and each ringed flight's ring about its wave's entry, are drawn in red,
with its engage range and leash around them: the patrol ring solid, the engage range dashed and the
leash dotted, each labelled at its top. While a flight's ring, engage or leash field has the pointer
or the keyboard, its circle is drawn in yellow, whether or not **Show nets** is on. A net's circles bound the whole net.
A later wave with no entry marker rings the enemy zeppelin where the scenario places it, else the middle of
the markers the job reads (targets, waypoints, checkpoints) when the scenario is placed on the chart. A wave 1
with no entry marker, and a later wave whose centre the generator picks, show no ring.

Targets need ground a building fits on. When it does not, the game moves the target to the nearest
spot that fits, up to 1 km away, and drops it if there is none. Open ground is not always buildable,
so check where the targets stand in a test flight. On a chapter, a height is flown exactly as
written, so a low start can sit inside a hill.

## Problems and saving

Anything the game would refuse shows in red at the top of the sheet, for example "Wingman seats: a
duel has no wingmen". **Save** and **Fly** stay greyed until the list is empty.

**Save** writes your scenario to `Mods/Scenarios/<id>/scenario.json` in the data root (a command
line run can name another mods folder with `--mods=<folder>`). The id comes from the name. Leaving
the sheet with unsaved changes asks first. Esc on the sheet returns to the list.

## Test flights

**Fly** opens the flight check: one row per seat. A fixed plane reads "loaned". An open seat takes
any stock plane or installed plane mod. **Launch** flies the scenario as a test flight: no fee,
no damage, no losses, no standing, and nothing is saved. Leaving the flight returns to the editor
as you left it.

## In a career

A port's board offers a scenario once that world's own Instant Action contracts are taken, if the
career's fame is high enough. A chapter scenario goes to that chapter's port. A generated-world
scenario goes to the port of its biome: Barstow for the desert, Waimea for the islands, Amarillo
for the plains, Bluefield for Appalachia. A board holds one unique contract at a time. While its place is empty, each day
there is a chance the board rolls one of the port's scenarios not yet flown (shipped and yours alike),
so the order differs from career to career. Each scenario is flown once per career. Changing a scenario's file withdraws an
offer not yet taken. The board and the briefing name a dawn, dusk or night scenario's time. Unlike a
rolled night, a scenario's night pays nothing extra and adds no skull.

In a co-op career the scenario's seats stay as you authored them. Each guest flies an extra wingman
seat beside them, in a spare gang plane or, with none left, a loaned stock Devastator, so a one-seat
duel or recon flies with every player. A scenario with every wingman seat authored still launches in
co-op: its guests fly further out in the formation.

## Sharing a scenario

A scenario is one file. **Export** writes it, and the other player uses **Import**, or puts it in
their own `Mods/Scenarios/<id>/` folder as `scenario.json`. The file holds only references to
worlds, planes and militias, never game files. A scenario that names a plane mod needs that mod
installed. Files are plain JSON; `docs/formats/scenarios.md` in the repository describes every
field, and `CSVM\data\scenarios` holds the shipped scenarios as examples.

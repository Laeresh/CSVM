# Adding your own people

You can put your own people into the career: pilots and ground crew to hire, rival aces to fight and
captives to take. Each is a few lines in a text file, with a picture beside it if you like.

## A first person

Make the folder `Mods/People` in CSVM's data folder, beside `Mods/Planes` if you have that. Give your
people a folder of their own in it, a pack, and put a file with any name ending in `.json` there:

```
Mods/People/my_people/
  jack.json
  jack.png
```

```json
{
  "name": "Jack 'Hawk' Harker",
  "job": "Pilot",
  "stats": { "DeadEye": 6 },
  "traits": ["Careful"],
  "bio": "Flew the night mail over the Rockies until the company folded.",
  "image": "jack.png",
  "appears": ["ace"],
  "gang": "black-hat"
}
```

To see the person's file at once, without playing a career until they turn up:

```
CSVM.exe -- "--person=my_people/Jack 'Hawk' Harker"
```

That opens a throwaway career on the Crew page. Your own careers are not touched.

A file may also hold a list of people, `[ { ... }, { ... } ]`, and files may lie directly in
`Mods/People`, where a person's id for `--person=` is the name alone. Zip files are not read.

## The keys

Only `name` and `job` are needed. The game fills whatever you leave out, as it does for anyone else.

| Key | What it is |
|---|---|
| `name` | up to 40 letters; one name once per pack |
| `job` | `Pilot`, `Mechanic`, `Gunner`, `Navigator`, `Surgeon` or `RadioOperator` |
| `stats` | whole numbers from 0 to 9. A pilot has `Constitution`, `QuickDraw`, `DeadEye`, `SteadyHand`, `NaturalTouch` and `SixthSense`, and three the game never shows: `DareDevil`, `StunRecovery` and `Talker`. Everyone else has the one stat `Skill` |
| `traits` | a pilot's, from `Gunslinger`, `Careful`, `Hothead`, `Greedy`, `Loyal` and `RivalAce` (left a gang, which holds a grudge); `[]` for none |
| `bio` | the text on the personnel file. About 170 letters fill the box; a longer text is written smaller, and past about 250 letters it is cut with three dots |
| `image` | a PNG or JPG in the same folder |
| `keepColours` | `true` keeps the picture's own colours instead of the brown of the other photos. Both get the white paper edge |
| `appears` | where they may turn up: `recruit`, `ace`, `captive`, or several of them. Only a pilot can be an ace. Without it, anywhere their job allows |
| `gang` | the only gang an ace flies for: `black-hat`, `black-swan`, `medusa` or `broadway-bomber`. The game picks the ace's plane |

A person's weekly wage follows from their stats and cannot be set. A key that starts with `_` is a note for
yourself.

The photo box is upright, about 5 wide to 6 high. A wider picture loses its sides and a taller one its
foot, so keep the face in the upper middle. A phone picture that shows lying on its side has to be turned
and saved again in a picture editor.

## In the career

- Each place among a port's recruits, each new rival ace and each captive has about a one in four chance to be
  one of your people, as long as one fits who has not been in that career yet.
- Everyone turns up once per career. Someone who died, was fired or left does not come back. A recruit you
  did not hire may be on offer again.
- A career already running takes new people from its next recruits, captives and new aces on.
- The save keeps the name, job, stats and biography from the day they turned up. Changing or deleting your file
  later changes nobody who is already there. Only the picture is read from the folder, and one of the game's own
  photos stands in when it is gone.
- In co-op, the other players see your picture only if they have the same pack, and one of the game's own photos
  otherwise. They see the name, the stats and the biography either way.

## Your own captain

The gang's captain is made in the game, not in a file. Put a PNG or JPG for them straight into
`Mods/Captains`, and it is on offer among the captain's pictures. It is cropped and toned as above. The
career keeps a copy of the one you pick, so you can delete the file afterwards.

In co-op the others see it where the host has CUSTOM DECALS on and they do not hide others' decals. Everybody else
sees one of the game's own photos.

## When something is wrong

A person without a name or with an unknown job is left out, and so is a file that is not valid JSON. Any
other mistake is put right: a stat of 14 becomes 9, an unknown trait is dropped, and a missing picture is
replaced by one of the game's own photos. The log names the file and the reason in each case (search it for
`person`).

Use only pictures you have the rights to, and nobody's likeness without their consent.

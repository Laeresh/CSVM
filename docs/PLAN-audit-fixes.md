# Audit fixes: hostile guests, bad downloads, player data

**ACTIVE PLAN** (written 2026-12-07). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan carries the findings of a whole-repo quality audit. The audit read the master server in
full, and two audit agents read `CSVM/src/Net` and the persistence and mod/pack loading code. It
assumed this load: one player per PC; in multiplayer one host plus a handful of guests over the
internet, any of whom may be hostile because the public games list admits strangers; mods and packs
are files from strangers; the master server serves many clients on one small VPS. None of the items
come from a `backlog` issue, so there is no issue to re-verify. The audit's own provenance is
recorded per item: A1, A2, A7, B11, B12 and C21 were read in the code by the session that wrote this
plan; the rest are traced by an audit agent to a path and line and were not re-read.

Out of scope: flight, AI, rendering, career rules, scripts and the test suites, which the audit
checked only by repo-wide searches; the UPnP/IGD router XML parsers and the unopened Net files
(`NetSeats`, loopback transports, most message files); Godot's own `.glb`/`.png` parsers fed by
mods; trusting the shooter's hit and damage values, which `SessionNet.cs:1068` keeps by design. Two
game instances on one profile (last writer wins) needs a design decision and is not an item here.

## Milestone goal

- One hostile guest cannot freeze, slowly crash, flood or rig a host's game.
- A broken or half-copied mod, pack or plane file is skipped with a log line; it never stops the
  game from starting or breaks a flight.
- A player's saved data survives a malformed file, a locked file and a power cut.
- The duplicated helpers the audit found are merged into one each.

**No new anti-cheat layer.** Each fix is a guard, a catch filter or a range check at the place the
audit named; hit and damage trust stays as designed.

## Ground rules

- **Original-game data drives everything.** Read the reader/compiled JSON before writing a handler;
  never guess a value. Inventing content is the mistake this project makes most often.
- **Evidence is a lead to verify, not a finding to implement.** Confirm every claim against the
  data/code before building on it; **a correct disproof that lands no code is a success here**, not a
  failure. Mark each item's Evidence with its confidence (traced-to-code / direction-sound-magnitude-
  TUNE / lead-only).
- **`PROJECT_CONTEXT.md` + the module's entry in `docs/architecture/<Namespace>.md` (plus its index
  bullet in `docs/architecture.md`) / `docs/formats/` are updated in the same turn** as each landed
  item; a landed item gets its record in the landing commit's message and its issue is **closed**. New decodes land with their `docs/formats/` page.
- **Read `docs/verification.md` before measuring anything**, the instruments here mislead; cite the
  rule that bites per item.
- **Verify against a full 8-chapter `--freecam --chapter=<X>` regression** (zero errors, same
  mesh/node counts unless the change is meant to add coverage) plus a targeted capture at the
  location the report came from.
- **Read the module's entry in `docs/architecture/<Namespace>.md` (found through the index in
  `docs/architecture.md`) before modifying it,** then the comments on the members you touch; dead
  ends are in the landing commits (`git log --grep=<ID>`), so search those before re-chasing one.

## Checklist

Statuses: ☐ open · ◐ in progress · ☑ done · ❌ closed/disproven. **Keep this in sync as items land.**

### Wave A, hostile guests and the master server

1. ☑ A1 Host ignores host-authored lobby words from guests (flight freeze, unbounded persist table)
2. ☑ A2 Host scores a death only once per life
3. ☑ A3 Lobby chat names come from the host's roster, not the guest
4. ☑ A4 An unreadable claimed packet is dropped, not relayed
5. ☑ A5 Unlinked WebRTC joins stop holding guest slots
6. ☑ A6 One seat-owner check (`RequireSeatOwner`) replaces the inline copies
7. ☑ A7 Master server counts an IPv6 client by its /64

### Wave B, bad files from strangers

11. ❌ B11 Out-of-range JSON numbers skip the mod or subtitle pack instead of crashing launch
12. ☑ B12 A locked or unreadable HD pack zip is skipped
13. ☑ B13 Plane-mod overrides are range-checked before they reach the flight model
14. ☑ B14 A custom plane file whose root is not an object is skipped

### Wave C, player data

21. ☑ C21 A malformed stunt-score file is set aside, not overwritten
22. ☑ C22 A failed career or profile save warns instead of escaping
23. ☑ C23 `AtomicFile` flushes to disk before the rename
24. ☑ C24 The scrapbook snapshot is replaced in one move

### Wave D, lean

31. ☑ D31 Mod hash opens each zip once
32. ☑ D32 One `ReadInt`, one BOM-tolerant JSON parse
33. ☑ D33 `XrCockpitTuner` writes through `AtomicFile`
34. ☑ D34 One bounded drop-oldest queue for held packets

## Dependency and parallelism notes

Waves are independent of each other. Inside a wave:

- A1 should land before A6 and D34: all three touch `NetLobby.cs` (D34 at `:806/845/871`).
- A5 and D34 both edit `WebRtcTransport.cs`; D34 also edits `EnetTransport.cs`. Do not run A5 and D34
  in parallel worktrees.
- B11, B13 and D31 all edit `ModPlanes.cs`. Run them in sequence.
- C23 changes `AtomicFile`; D33 starts calling it. Land C23 first.
- C21 relies on `AtomicFile.SetAside`, which exists today; no dependency on C23.
- A7 is in `server/`, which has its own tests and deploy (`server/README.md`); it touches nothing
  else here.

---

# Wave A, hostile guests and the master server

## A1 ☑ Host ignores host-authored lobby words from guests

**Landed.** `NetLobby.Keep` opens with one guard: on a hosting lobby (`_hosting`, a lobby handed its
mods), a payload whose header names a type in the static `HostWords` set returns unkept before any
admission or state. The set is SessionAdvert, SessionClosed, CoopFlow, CoopHangar, CoopSeatFit,
CoopWingman, CoopPersist, CoopFilm, DogfightOptions, LobbyCourse, LobbyTeams, DogfightRoster and
LobbyPlaneRules. A `CoopCareerMessage` other than Pick or Request is dropped on a host inside its own
branch, since the kind sits in the body. The course guard (`_advertising == null`) is gone: the set
covers it, so `_hosting` is the class's one "this end is the host" predicate. Every sender was
checked: each word in the set goes out only from host code (`CoopHostFlow.Send`,
`NetPlayFeature.TellSeatFits`/`TellCoopWingman`/`TellCoopCareer`/`TellCareer`/`TellCoopPersisted`/
`TellFilm`, `DogfightLobby.SendToGuests`, `NetLobby.SendAdvert`/`Farewell`); `ModSetMessage` keeps
its existing inline guard; PlaneBuild, CoopPick, LobbyTeamAction and LobbyChat are guest words and stay
open. A dev aid host (`NetDoorAid`) built without mods now takes a guest's course, which no guest
sends. Files: `CSVM/src/Net/NetLobby.cs`, `CSVM.Tests/NetLobbyTests.cs`
(`AHostIgnoresAGuestSpeakingTheHostsWords`), `CSVM.Tests/LobbyCourseTests.cs` (the advertise-based
course test now builds a hosting lobby, `AHostTakesNoCourseFromAGuest`), `docs/architecture/Net.md`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Original approach (kept for reference).**

**Goal.** A hosting lobby drops every lobby word only a host may author when a guest sends it. A guest
can no longer end the host's flight or grow the host's persist table.

**Evidence (confidence: traced, re-read this session).** `NetLobby.cs:654-663` takes
`CoopFlowMessage` from any peer and sets `_flightOver` when a second `InMission` flow names another
epoch; `Send` (`:441-445`) then drops every outgoing payload and `Keep` holds every arriving one, so a
guest that sends `CoopFlow(InMission, 0)` in the lobby and `CoopFlow(InMission, 1)` mid-flight
freezes every player. `NetLobby.cs:756-769` stores `_persisted[(chapter, node)]` for every
`CoopPersistMessage` with an `int32` node and never clears it unless `Opens` arrives, so a guest
streaming incrementing nodes grows host memory without bound. `ModSetMessage` (`:633-641`) is
already guarded by `_hosting`; `LobbyCourse` uses `_advertising == null` (`:827`); the other
host-authored words have no guard. The audit agent listed them as Flow, Hangar, SeatFit, Wingman,
Persist, Film, the Career kinds other than Pick and Request, DogfightOptions, Teams, DogfightRoster,
PlaneRules, Advert and Closed. `SessionClosedMessage` is taken "from any peer" on purpose (`Keep`,
comment above it) so a refused guest reads its refusal; on a host that intent does not apply.
Tests: `NetLobbyTests.cs:177-198` and `:213-233` cover the guest side only.

**Approach.** One guard near the top of `Keep`, after the admission checks: when `_hosting` and the
word is host-authored, return true without applying it. Switch the course guard at `:827` to
`_hosting` so the class has one predicate for "this end is the host". <TODO: confirm the
host-authored list against each message's sender before writing the guard; the list above is the
audit agent's and was not re-read.>

**Model recommendation.** Opus: the work is a sender audit across `UI/Menu`, not the guard.

**Verify.** `NetLobbyTests.AHostIgnoresAGuestSpeakingTheHostsWords` feeds a hosting lobby a guest's
`CoopFlow` pair, 50 `CoopPersist` words and a Draft career word: `FlightOver` stays false,
`Persisted` empty, `CareerDraft` null, while the guest's Pick lands and its flight payload reaches
the bound session (fails before: `FlightOver` true). `LobbyCourseTests.AHostTakesNoCourseFromAGuest`
fails before on a hosting lobby that does not advertise. Then the multiplayer suites.

**⚠ Traps.** The host's own flows go out through `Tell` and never come back through `Keep`, so the
guard does not stop the host hearing itself. Keep `SessionClosedMessage` readable on a guest.
Not reproduced in a running game.

## A2 ☑ Host scores a death only once per life

**Landed.** Confirmed at `SessionNet.cs:1141-1153`: `TakeDeath` scored every report, and
`VersusDirector.ScoreDeath` (`:447`) has no alive check. `TakeDeath` now returns before
`TakeRemoteDeath` and `ScoreDeath` unless the victim seat's rig is remote-owned and not `Crashed`.
The traps settle in code: the host's own seats and its bots never pass through `TakeDeath`; they
report from `VersusDirector`'s `Downed` handler (`:221-230`) through `ReportDeath`, which scores
directly, and `Downed` fires once per life because `AircraftLifecycle.Destroy` refuses a crashed
hull. Hull and turret kills are reported by the victim's own machine like any death, so they reach
the same check; `RequireSeatOwner` already stops a guest reporting a seat it does not fly. A remote
copy never crashes locally (no collision sweep, hits routed to the owner), so the first report
always finds it alive. `ScoreDeath` itself is unchanged. Files: `CSVM/src/Launch/SessionNet.cs`,
`CSVM/src/Testing/NetCombatSuites.cs` (net-combat-events `Causes`: a repeated report on the downed
guest seat scores nothing; the seat is lifted back before each raw cause report, `Revive`),
`docs/architecture/Launch.md`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Original approach (kept for reference).**

**Goal.** A repeated `DeathMessage` for a seat that is already down changes no score.

**Evidence (confidence: traced, re-read this session).** `SessionNet.cs:1141-1153` (`TakeDeath`)
calls `rig.TakeRemoteDeath` and `_dogfight?.ScoreDeath(death)` for every message; the claim check
only proves the sender flies `VictimSeat`. `VersusDirector.cs:447` (`ScoreDeath`) has no alive check
and calls `RegisterKill`. `GrantSpawn` (`VersusDirector.cs:1024`, audit agent) refuses a seat that
is not `Crashed`, so the two paths disagree. A guest sending "I died, killed by my friend" in a loop
reaches the frag limit. Tests: none found for `ScoreDeath`.

**Approach.** In `TakeDeath` on the host, return before `TakeRemoteDeath` and `ScoreDeath` when the
victim rig is already `Crashed`.

**Model recommendation.** Opus: the fix is one guard, the work is tracing every death path.

**Verify.** `net-combat-events`: after the host kills the guest, a raw second `DeathMessage` for the
downed guest seat leaves both boards unchanged (fails before: the host's kills move to 2). Then
`net-kill-line`, `net-versus-lives`, `net-zvz-turrets` and the other Dogfight net suites.

**⚠ Traps.** Deaths whose victim has no remote-owned rig (the host's own seat, hull kills) still
reach `ScoreDeath`; decide where their "already down" check sits. <TODO: confirm the host's own
death path does not run through `TakeDeath`.>

## A3 ☑ Lobby chat names come from the host's roster

**Landed.** Confirmed at `DogfightLobby.cs:1125-1139`: the host showed and relayed
`LobbyChatMessage.Name` as the guest wrote it, so a guest could speak as another pilot, or as the
host's unnamed `Announce` notice with an empty name. On a host, `Step` now rewrites each guest line
`with { Name = MemberName(from) }` (the existing helper the team actions use: the guest's pick name,
or "A pilot" before its pick lands) before `Add` and the relay. A guest still shows the host's line
as sent, since only the host relays. Files: `CSVM/src/UI/Menu/DogfightLobby.cs`,
`CSVM.Tests/DogfightLobbyTests.cs` (`AGuestsChatLineCarriesItsListNameNotTheNameItWrote`),
`docs/architecture/UI.md`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Original approach (kept for reference).**

**Goal.** Every lobby chat line shows the sender's roster name, whatever name the guest wrote.

**Evidence (confidence: traced by audit agent, not re-read).** `DogfightLobby.cs:1125-1139` shows
and relays `LobbyChatMessage.Name` as sent (`NetDogfightMessages.cs:357-388`). Flight chat checks the
seat (`NetChatLink.cs:202`). Tests: `NetMessagesTests.cs:1236` is a round-trip only.

**Approach.** On the host, replace the line with `line with { Name = <peer's roster name> }` before
`Add` and `Tell`.

**Model recommendation.** Sonnet: one line on the host path and a lobby test.

**Verify.** `DogfightLobbyTests.AGuestsChatLineCarriesItsListNameNotTheNameItWrote`: guest "Lucy"
sends a raw line named "Host"; the host and the other guest show "Lucy" (fails before: "Host"), and
the host's own `Say` keeps "Host".

## A4 ☑ An unreadable claimed packet is dropped, not relayed

**Landed.** Confirmed at `NetSession.cs:419` (`claim(...) && PeerOfSeat(seat) != peer` skipped the
drop when the claim failed to read, and the relay below forwarded the bytes). `OnPayload` now counts a
claimed type whose body will not read as `Malformed` and returns before the relay and handler. Files:
`CSVM/src/Net/NetSession.cs`, `CSVM.Tests/NetSessionTests.cs`
(`An_unreadable_claimed_body_is_malformed_and_not_relayed`), `docs/architecture/Net.md`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Original approach (kept for reference).**

**Goal.** A packet of a seat-claimed type that fails to read is counted malformed and goes nowhere.

**Evidence (confidence: traced by audit agent, not re-read).** `NetSession.cs:419-432`: when the
claim's `TryRead` fails (for example an `AircraftState` with a NaN), the forgery drop is skipped and
`RelayToOthers` forwards the raw bytes to every guest at state rate. `NetSessionTests` covers forged
seats, not unreadable bodies.

**Approach.** `if (!claim(payload, out int seat)) { Malformed++; return; }` before the seat check.

**Model recommendation.** Sonnet: a one-branch change with a direct test.

**Verify.** `NetSessionTests.An_unreadable_claimed_body_is_malformed_and_not_relayed`: an
`AircraftState` with a NaN position on its seat's channel leaves `Malformed` 1 and `Relayed` 0 (fails
before: relayed to the other guest), and the finite control is relayed.

## A5 ☑ Unlinked WebRTC joins stop holding guest slots

**Landed.** Confirmed at `WebRtcTransport.cs:393`: `Admit` refused at `_remotes.Count >= _maxPeers`,
linked and negotiating alike, and each negotiation lives `NegotiationSeconds` (30 s). `Admit` now
refuses at `_peers.Count >= _maxPeers` (linked guests) or `Negotiating >= MaxNegotiating`. The new
`MaxNegotiating` is 16, the master server's `MaxPendingGuests`, so the host never turns away a burst
the master lets through. Since several negotiations can race for the last slot, `AnnounceRoster`
drops a guest that links with every slot taken (it iterates a snapshot of the roster, because the
drop raises a disconnect into it). Files: `CSVM/src/Net/WebRtcTransport.cs`,
`CSVM/src/Testing/WebRtcTransportSuites.cs` (`UnlinkedJoinsHoldNoSlot`, run inside
`webrtc-left-before-link` so no new suite needs a weight), `docs/architecture/Net.md`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Original approach (kept for reference).**

**Goal.** Joins that never finish ICE cannot keep a public game full.

**Evidence (confidence: traced by audit agent, not re-read).** `WebRtcTransport.cs:391-396` counts
`_remotes` (linked and negotiating) against `_maxPeers`; each negotiation lives 30 s
(`NegotiationSeconds`). `maxPeers` joins every 30 s refuse real guests without a message.

**Approach.** Count only linked peers against `_maxPeers` and cap the negotiating set
(`Negotiating`, `:105`) separately. <TODO: the cap's size.>

**Model recommendation.** Opus: the link race and the roster iteration need care.

**Verify.** `webrtc-left-before-link` (needs the webrtc-native extension in the worktree): a
one-slot host negotiates with 16 of 17 silent joins (fails before: 1), they time out, a real guest
links beside a further silent join, and with the slot taken a later join is not negotiated. Then
`webrtc-transport`.

**⚠ Traps.** The master server already caps pending guests per game (16) and per address (2); the
host-side cap should not be stricter than a real burst of joiners.

## A6 ☑ One seat-owner check replaces the inline copies

**Landed.** Confirmed: the chat (`NetChatLink.cs:79` relay predicate, `:202` handler), cutscene
(`NetCutsceneLink.cs:65`) and race report (`NetRaceLink.cs:356`) checks logged every forged packet;
the positional start check (`NetPositionalStartLink.cs:130`) was silent, so it carried no log flood,
only the duplicate check. Each host now registers `RequireSeatOwner` for `FlightChatMessage`,
`CutsceneSkipMessage`, `RaceRunMessage` and `PositionalStartMessage`, and the inline checks are gone.
Guests send `PositionalStartMessage` only as their own seat's AutoLandHeld, so the claim refuses
nothing a guest legitimately sends. A forged race report is now counted `Forged` on the session, not
`ReportsRefused` on the link. Files: the four links, `CSVM.Tests/FlightChatTests.cs`,
`CSVM.Tests/NetStuntRaceTests.cs`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Original approach (kept for reference).**

**Goal.** Forged seat packets on every message type are dropped by `RequireSeatOwner`, which logs once
per peer and type.

**Evidence (confidence: traced by audit agent, not re-read).** Inline `PeerOfSeat(x.Seat) != peer`
checks in `NetChatLink.cs:79,202`, `NetCutsceneLink.cs:65`, `NetRaceLink.cs:356` and
`NetPositionalStartLink.cs:130` log on every forged packet (Warn, Warn, Info via `Refuse`);
`RequireSeatOwner` (`NetSession.cs:468-475`) logs once. A guest can flood the log file.

**Approach.** Register `RequireSeatOwner<RaceRunMessage>`, `<CutsceneSkipMessage>`,
`<FlightChatMessage>` (and the positional-start word) on the host; delete the inline checks.

**Model recommendation.** Sonnet: four registrations; read each link's guest senders first.

**Verify.** `FlightChatTests.AnAllChatReachesEveryMachineOnceAndASpoofedSeatNobody` sends a spoofed
line three times: the host's session counts `Forged` 3 and logs one line (fails before: `Forged` 0).
`NetStuntRaceTests.AReportUnderAnotherWindowOrForASeatTheSenderDoesNotFlyCountsNothing` now reads the
spoofed report on `Forged`. Then `NetCutsceneSuites` and `NetPositionalStartSuites`.

## A7 ☑ Master server counts an IPv6 client by its /64

**Landed.** Hardening: the live VPS has no `AAAA` record, so no IPv6 client reaches it today.
`MasterApp.AddressOf` now delegates to an `AddressOf(IPAddress?)` overload that keys a native IPv6
address by its /64 (low 64 bits zeroed, written `prefix::/64`); IPv4 and IPv4-mapped addresses keep
their own key. The key is also the `Addr` a host is told for an incoming guest, which CSVM uses only as
the ban key (`WebRtcTransport.AddressOf`, `NetLobby.Boot`), so a boot bans the /64. Files:
`server/MasterServer/Program.cs`, `server/MasterServer.Tests/MasterEndpointTests.cs`
(`AnIpv6ClientIsKeyedByItsSlash64`), `server/README.md` (one paragraph under the settings table).

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Original approach (kept for reference).**

**Goal.** Per-address limits (games, sockets, TURN mints, pending guests) hold for an IPv6 client.

**Evidence (confidence: traced, read this session).** `server/MasterServer/Program.cs:112-122`
(`AddressOf`) keys by the full address; one IPv6 connection usually holds a /64. With `MaxGames` 500
and `MaxGamesPerAddress` 4 (`MasterOptions.cs`), 125 addresses from one /64 fill the list. Only
applies when the VPS has an `AAAA` record (`server/README.md:38-40` calls it optional). <TODO: whether
the live VPS has one.>

**Approach.** In `AddressOf`, for an IPv6 address that is not IPv4-mapped, zero the low 64 bits before
`ToString()`.

**Model recommendation.** Sonnet: one function, one test.

**Verify.** `MasterEndpointTests.AnIpv6ClientIsKeyedByItsSlash64`: two addresses in one /64 share a
key (fails before), another /64, IPv4 and IPv4-mapped keep theirs. `dotnet test
server\MasterServer.Tests\MasterServer.Tests.csproj`; a redeploy per `server/README.md` puts it live.

# Wave B, bad files from strangers

## B11 ❌ Out-of-range JSON numbers skip the mod instead of crashing launch

**Disproved, no code.** On net8.0, `JsonElement.GetDouble()` returns positive infinity for `1e400`
instead of throwing `FormatException`, and `GetSingle()` returns infinity for `1e39`. The existing
finite checks already refuse both: `ModPlanes` skips `{"overrides":{"fd_speed":1e400}}` with
"overrides.fd_speed is not a finite number" and `"engines":[[1e39,0,0]]` with "engines is not a
list" (`PlaneEngines.Points` returns null). A subtitle segment with `"start": 1e400` reads as a
start at infinity, so it never shows and the rest of the table loads. Pinned by two new
`ModPlanesTests.AnInvalidPlaneJsonSkipsTheModWithItsReason` rows and
`SubtitlesTests.ATimeOutsideDoubleRangeNeverShowsAndTheTableStillLoads`, which pass without any
source change.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Model recommendation.** Sonnet: a runtime-behaviour check with a test, no design.

**Verify.** `dotnet test CSVM.Tests/CSVM.Tests.csproj --filter "FullyQualifiedName~ModPlanesTests|FullyQualifiedName~SubtitlesTests"`.

**Original approach (kept for reference).**

**Goal.** A plane mod or subtitle pack holding `1e400` is skipped with a warning; the game starts.

**Evidence (confidence: traced, re-read this session; disproved by test).** `ModPlanes.cs:686` calls `GetDouble()`,
which throws `FormatException` for a number outside double range, before its own `IsFinite` check;
`PlaneEngines.cs:98` (`GetSingle`) and `Subtitles.cs:175` likewise. The catch at `ModPlanes.cs:335`
lists InvalidData, IO, UnauthorizedAccess and Json; `Subtitles.cs:121` lists IO, Json,
UnauthorizedAccess, InvalidOperation and InvalidData. The launcher calls both without a try
(`Launcher.cs:560`, `:580`, audit agent). Inputs: `{"overrides":{"fd_speed":1e400}}`,
`"engines":[[1e39,0,0]]`, subtitle `"start": 1e400`. Tests: `PlaneRigTests` covers 1e39 for
`rig.json` only.

**Approach.** Add `or FormatException` to both catch filters.

## B12 ☑ A locked or unreadable HD pack zip is skipped

**Landed.** `PackIndex.AddZip` catches `IOException` and `UnauthorizedAccessException` beside
`InvalidDataException`, so a zip another process holds is skipped with the existing "HD pack is not a
readable zip" warning and the other packs still load. Files: `CSVM/src/Extraction/PackIndex.cs`,
`CSVM.Tests/PackIndexTests.cs` (`AZipAnotherProcessHoldsIsSkipped`, which threw `IOException`
before), `docs/architecture/Extraction.md`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Model recommendation.** Sonnet: a one-line catch filter and a test.

**Verify.** `dotnet test CSVM.Tests/CSVM.Tests.csproj --filter "FullyQualifiedName~PackIndexTests"`.

**Original approach (kept for reference).**

**Goal.** A zip still being copied into `HD\`, `HDModels\` or `HDSounds\` is skipped with a warning.

**Evidence (confidence: traced, re-read this session).** `PackIndex.cs:204` catches only
`InvalidDataException`; `ZipFile.OpenRead` on a file another process holds for writing throws
`IOException`. `HdTextures`, `HdModels` and `HdSounds.Open` (`Launcher.cs:554`, `:569`, `:574`, audit
agent) have no catch. `ModPlanes` and `Subtitles` already catch `IOException`.

**Approach.** `catch (Exception e) when (e is InvalidDataException or IOException or
UnauthorizedAccessException)`.

## B13 ☑ Plane-mod overrides are range-checked

**Landed.** `ModPlanes.Overrides()` refuses a value that is not finite as a float (`1e39`) and a
value of 0 or less for `veh_weight`, `fd_speed` and `ref_area` (`PositiveOverrides`); the mod is
skipped with "overrides.<field> is not a finite number" or "is not above 0". The divisors found:
`veh_weight` at `FlightModel.cs:422`, `:504`, `:689`; `fd_speed` at `FlightController.cs:2326`
(unguarded) and as the dive cap at `FlightModel.cs:805`. `ref_area` is no divisor but scales lift
and thrust, so 0 or less leaves a plane that cannot fly. `fuel` 0 stays legal (the stock default);
the zone `hp`/`armor` overrides were not range-checked. Files: `CSVM/src/Flight/Hangar/ModPlanes.cs`,
`CSVM.Tests/ModPlanesTests.cs` (five theory rows, four failing before), `docs/formats/mod-planes.md`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Model recommendation.** Sonnet once the divisor list is known; finding the divisors is a grep.

**Verify.** `dotnet test CSVM.Tests/CSVM.Tests.csproj --filter "FullyQualifiedName~ModPlanesTests"`.

**Original approach (kept for reference).**

**Goal.** An override that would make the flight model divide by zero or overflow float is refused,
and the mod is skipped with the field named.

**Evidence (confidence: traced by audit agent, not re-read).** `ModPlanes.cs:686` stores any finite
double; `PlaneStats.cs:520` casts to float with no check. `"veh_weight": 0` divides by zero at
`FlightModel.cs:422`, `:504`, `:689`; `1e39` becomes float infinity. There is no NaN guard in
`Flight/Airframe`. Tests: `ModPlanesTests.cs:135` covers non-numbers only.

**Approach.** In `Overrides()`, reject `!float.IsFinite((float)v)`, and reject `v <= 0` for
`veh_weight`, `ref_area`, `fd_speed`. <TODO: any other field that is a divisor in `FlightModel`.>

## B14 ☑ A custom plane file whose root is not an object is skipped

**Landed.** `CustomPlaneStore.Deserialize` returns null for a non-object root before it reads
`version`, so `[]` or `"x"` no longer throws `InvalidOperationException` out of `Load`/`List`.
`CareerCoop.cs:549` needs no change: it calls the same `Deserialize`, turns a null into a
`FormatException`, and its callers' filters (`:209`, `:467`) already catch both
`InvalidOperationException` and `FormatException`; the fix only changes which exception it sees.
Files: `CSVM/src/Flight/Hangar/CustomPlaneStore.cs`, `CSVM.Tests/CustomPlaneStoreTests.cs`
(`Deserialize_RootNotAnObject_ReturnsNull`, both rows threw before).

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Model recommendation.** Sonnet: a reordered guard and a test.

**Verify.** `dotnet test CSVM.Tests/CSVM.Tests.csproj --filter "FullyQualifiedName~CustomPlane|FullyQualifiedName~Career"`.

**Original approach (kept for reference).**

**Goal.** A `Planes\` file containing `[]` or `"x"` is skipped; the hangar list still opens.

**Evidence (confidence: traced by audit agent, not re-read).** `CustomPlaneStore.cs:159` runs
`ReadInt(root, "version")` before the object check at `:160`; `TryGetProperty` on an array throws
`InvalidOperationException`, which `Deserialize` and `TryRead` (`:240`, `:324`) do not catch.
`CareerTests.cs:284` covers `"[]"` for `CareerStore` only. `CareerCoop.cs:549` has the same gap for a
non-object `build` from a host.

**Approach.** Move the `ValueKind != Object` check above `ReadInt`. <TODO: decide whether
`CareerCoop.cs:549` joins this item.>

# Wave C, player data

## C21 ☑ A malformed stunt-score file is set aside, not overwritten

**Landed.** Confirmed at `ScoreStore.cs:165-180`. `ReadData` now closes the file before parsing
(an open handle would block the move on Windows), parses through a `Json` instance (the static
`Json.ParseString` prints an engine error on bad text, which the suite harness counts as a failure),
and on a file that exists but is not a JSON object calls `AtomicFile.SetAside` on the globalized
path. A file `FileAccess` cannot open still answers null with the old warning and is not moved, so
`Reread` keeps its copy as before. New engine suite `stunt-scores-malformed` (scratch path) holds
that a malformed file loads empty, moves to `.bad`, the next record writes a fresh file, and the
`.bad` keeps the player's text byte for byte; before the change the file was never moved. Its
weight was added to `analysis/engine-suite-weights.json`, which `SuiteShardsTests` requires for
every registered suite. Files: `CSVM/src/Flight/Modes/ScoreStore.cs`,
`CSVM/src/Testing/InstantActionSuites.cs`, `analysis/engine-suite-weights.json`,
`docs/architecture/Flight.md`, `docs/architecture/Utils.md`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Model recommendation.** Sonnet: one read path and one suite.

**Verify.** `.\scripts\RunTests.ps1 -Suite 'stunt-scores-malformed,stunt-scores-scripted,instant-action-stunt-summary' -SkipUnits -SkipGoldens`.

**Original approach (kept for reference).**

**Goal.** A stunt-score file that does not parse is moved aside like a bad options file, and the next
record does not erase the old ones.

**Evidence (confidence: traced, re-read this session).** `ScoreStore.cs:161-182`: `ReadData` returns
null for an existing file that does not parse, `Load` substitutes an empty dictionary, `Reread` keeps
it, and the first `RecordIfBest` saves a one-record file over every other record. Example: a trailing
comma from a hand edit. Options, bindings and stick profiles call `AtomicFile.SetAside`; careers fall
back to a backup. Tests: `CourseScoreKeyTests` covers key building only.

**Approach.** In `ReadData`, when the file exists and does not parse, call
`AtomicFile.SetAside(ProjectSettings.GlobalizePath(storePath), "not a JSON object")`.

**⚠ Traps.** The comment at `Reread` forbids dropping the copy on a failed read; keep that rule for
an unreadable (locked) file, which is not a malformed one.

## C22 ☑ A failed career or profile save warns instead of escaping

**Landed.** Confirmed: `CareerStore.Save` (`:703-713`) and `CampaignProfileStore.Save` (`:555-567`)
caught nothing. Each now wraps its directory creation, backup copy and `AtomicFile` write in a catch
of `IOException or UnauthorizedAccessException` that logs `Log.Warn("core", ...)` naming the path.
`CampaignProfileStore.Save` still returns the path. No UI was added: the career screens take no
hint lines, and the warning is in the log. A refused save leaves the state in memory unchanged, so
the next save retries. Tests: `CareerTests.Store_AWriteTheDiskRefusesDoesNotThrow` and
`CampaignProfileStoreTests.Save_AWriteTheDiskRefusesDoesNotThrow` put a directory where the file
goes, which makes the final move throw; the old code let that throw escape (read, not run). Files:
`CSVM/src/Session/Career/CareerStore.cs`, `CSVM/src/Session/Campaign/CampaignProfileStore.cs`, the
two test files, `docs/architecture/Session.md`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Model recommendation.** Sonnet: two catch blocks.

**Verify.** `dotnet test CSVM.Tests/CSVM.Tests.csproj --filter "FullyQualifiedName~CareerTests|FullyQualifiedName~CampaignProfileStoreTests"`.

**Original approach (kept for reference).**

**Goal.** A save that cannot be written logs a warning and tells the player; it does not throw out of
the menu callback.

**Evidence (confidence: traced by audit agent, not re-read).** `CareerStore.cs:703-713` (`File.Copy`,
`AtomicFile.WriteAllText`) called from `CareerFeature.cs:530-540`, and `CampaignProfileStore.cs:555`
called from `CampaignWallet.cs:145-199`, catch nothing. Antivirus or OneDrive holding the target makes
the move throw; two game instances share one fixed `.tmp` name. `ScoreStore.Save` shows the
catch-and-warn pattern.

**Approach.** Catch `IOException or UnauthorizedAccessException` around the write and warn.
<TODO: how the player is told; the career screens take no hint lines (labels, figures and refusals
only).>

## C23 ☑ `AtomicFile` flushes to disk before the rename

**Landed.** Confirmed at `AtomicFile.cs:37-38` and `:52-53`. Both writers now go through one
private `WriteThenMove`: a `FileStream` on `path.tmp`, `Flush(flushToDisk: true)`, close, then
`File.Move` with overwrite. The bytes written are unchanged (BOM-less UTF-8 for text). The flush has
no test: a power cut cannot be simulated in a unit test. Files: `CSVM/src/Utils/AtomicFile.cs`,
`docs/architecture/Utils.md`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Model recommendation.** Sonnet: a mechanical write-path change.

**Verify.** `dotnet test CSVM.Tests/CSVM.Tests.csproj --filter "FullyQualifiedName~AtomicFile"` stays
green; the flush itself has no test.

**Original approach (kept for reference).**

**Goal.** After a power cut a saved file is either the old one or the new one, never zeros.

**Evidence (confidence: traced by audit agent, not re-read).** `AtomicFile.cs:37-38`, `:52-53` write
with `File.WriteAllText`/`WriteAllBytes` and move without flushing file buffers; on NTFS the rename
can persist without the data.

**Approach.** Write through a `FileStream`, `Flush(flushToDisk: true)`, then `File.Move`.

## C24 ☑ The scrapbook snapshot is replaced in one move

**Landed.** Confirmed at `CampaignSnapshot.cs:177-178` (`File.Delete(kept)` then
`File.Move(staged, kept)`). `Settle` now calls `File.Move(staged, kept, overwrite: true)`. The end
state is unchanged, only the crash window between the two calls is gone, so there is no
failing-before test; `campaign-danger-zone-snapshot` covers the keep and drop paths. Files:
`CSVM/src/Session/Campaign/CampaignSnapshot.cs`, `docs/architecture/Session.md`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Model recommendation.** Haiku or Sonnet: a one-line change.

**Verify.** `.\scripts\RunTests.ps1 -Suite 'campaign-danger-zone-snapshot' -SkipUnits -SkipGoldens`.

**Original approach (kept for reference).**

**Goal.** A crash during the snapshot save never leaves the player without a photo.

**Evidence (confidence: traced by audit agent, not re-read).** `CampaignSnapshot.cs:177-178` deletes
the kept file then moves the staged one.

**Approach.** `File.Move(staged, kept, overwrite: true)`.

# Wave D, lean

## D31 ☑ Mod hash opens each zip once

**Landed.** `ModPlanes.Hash` opens a zipped mod's archive once and reads every entry from it
through a new `Entry(ZipArchive, string)` helper, which `ReadAt` also uses. The hashed bytes are
unchanged: `ModPlanesTests.AZipModsHashIsPinned` pins a zip mod's hash, and its first 41 hex digits
were read from the old code before the change (the test output truncates); the existing
`AZipLoadsWithOrWithoutATopFolderAndHashesLikeTheFolder` also holds the zip hash equal to the
untouched folder path's. Files: `CSVM/src/Flight/Hangar/ModPlanes.cs`, `CSVM.Tests/ModPlanesTests.cs`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Model recommendation.** Sonnet: a mechanical refactor guarded by a pinned hash.

**Verify.** `dotnet test CSVM.Tests/CSVM.Tests.csproj --filter "FullyQualifiedName~ModPlanesTests"`.

**Original approach (kept for reference).**

**Goal.** Startup hashing of a zipped mod opens its archive once.

**Evidence (confidence: traced by audit agent, not re-read).** `ModPlanes.Hash` (`:769`) calls
`ReadAt` per file and `ReadAt` (`:396`) reopens the zip each time: quadratic in entry count.

**Approach.** Open the archive once in `Hash` and read every entry from it.

## D32 ☑ One `ReadInt`, one BOM-tolerant JSON parse

**Landed.** Confirmed: identical `ReadInt` bodies at `CustomPlaneStore.cs:396` and
`CampaignProfileStore.cs:799`, and the same BOM test copied at the five named lines. New
`CSVM/src/Utils/JsonRead.cs` (rank 1 in `FamilyOrderTests`, reachable from Mech3, Flight and
Session) holds `ReadInt` and `BomLength`. Both stores drop their copy and take
`using static CSVM.Utils.JsonRead`, so their 34 call sites are unchanged. The five BOM sites call
`JsonRead.BomLength(bytes)`; `VrCockpitTuning.TryRewrite` needs to know whether a mark was present to
write it back, so a `MemoryStream` parse would not serve it, and one helper does for all five.
Behaviour is unchanged, so no failing-before test; `VrCockpitTuningTests` already
parses a BOM-prefixed file. Files: `JsonRead.cs` (+ `.uid`), `CustomPlaneStore.cs`,
`CampaignProfileStore.cs`, `EnhancedSoundTuning.cs`, `PlaneEngines.cs`, `VrCockpitTuning.cs`,
`VrCockpits.cs`, `SoundDefs.cs`, `docs/architecture/Utils.md`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Model recommendation.** Sonnet: a mechanical extraction.

**Verify.** `dotnet test CSVM.Tests/CSVM.Tests.csproj --filter "FullyQualifiedName~CustomPlane|FullyQualifiedName~CampaignProfileStore|FullyQualifiedName~VrCockpit|FullyQualifiedName~PlaneEngines|FullyQualifiedName~SoundDefs|FullyQualifiedName~EnhancedSound|FullyQualifiedName~FamilyOrder"`.

**Original approach (kept for reference).**

**Goal.** Each helper exists once.

**Evidence (confidence: traced by audit agent, not re-read).** `ReadInt` is duplicated at
`CustomPlaneStore.cs:396` and `CampaignProfileStore.cs:799`. A BOM-skip expression is copied in
`EnhancedSoundTuning.cs:189`, `PlaneEngines.cs:68`, `VrCockpitTuning.cs:161`, `VrCockpits.cs:140`,
`SoundDefs.cs:201`; `ModPlanes.cs:432` parses through a `MemoryStream`, which handles the BOM.

**Approach.** Keep one `ReadInt` where both stores can reach it; replace the five copies with the
`ModPlanes` form. <TODO: the shared home for `ReadInt`, checked against FamilyOrderTests ranks.>

## D33 ☑ `XrCockpitTuner` writes through `AtomicFile`

**Landed.** Confirmed at `XrCockpitTuner.cs:376-378` (its own `.tmp` write and `File.Move`).
`TrySave` now calls `AtomicFile.WriteAllBytes(_filePath, after)`, which also brings C23's flush.
The tuner reads with `File.ReadAllBytes`, not `AtomicFile.ReadAllText`, so the unread-path guard
only applies if another reader marked the path; a read failure already throws into the existing
catch. No test: the tuner is a live XR node, and the write itself is `AtomicFile`'s, which has its
tests. Files: `CSVM/src/Flight/Hud/XrCockpitTuner.cs`, `docs/architecture/Utils.md`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Model recommendation.** Haiku or Sonnet: a three-line swap.

**Verify.** Build plus `dotnet test CSVM.Tests/CSVM.Tests.csproj --filter "FullyQualifiedName~AtomicFile|FullyQualifiedName~VrCockpit"`.

**Original approach (kept for reference).**

**Goal.** The VR tuner gets `AtomicFile`'s guard against saving over a file it could not read.

**Evidence (confidence: traced by audit agent, not re-read).** `XrCockpitTuner.cs:376-378`
re-implements `AtomicFile.WriteAllBytes`.

**Approach.** Call `AtomicFile.WriteAllBytes`.

## D34 ☑ One bounded drop-oldest queue for held packets

**Landed.** Confirmed: five `RemoveAt(0)` drops (`EnetTransport.cs:465`, `WebRtcTransport.cs:581`,
`NetLobby.cs:827/862/888`). New `CSVM/src/Net/BoundedQueue.cs` holds one extension,
`Queue<T>.EnqueueDroppingOldest(item, cap)`, answering whether it dropped (ENet keeps its warning on
that answer). Three sites move to it with their caps unchanged: ENet's and WebRTC's unbound
`_held` (`INetLink.HeldPayloads`) and the lobby's `_chat` (`NetLobby.HeldPayloads`). Two stay lists:
`NetLobby._held` and `_teamActions`, because a leaving or refused peer's entries are removed from
the middle with `RemoveAll(... Peer == peer)` (`NetLobby.cs` `:524/569/572/707/951`), which a
`Queue` cannot do. Files: `BoundedQueue.cs` (+ `.uid`), `EnetTransport.cs`, `WebRtcTransport.cs`,
`NetLobby.cs`, `CSVM.Tests/NetLobbyTests.cs` (`ChatPastTheCapDropsTheOldestLinesAndKeepsTheRestInOrder`;
its `Bytes` buffer grew to 256 to fit a chat word), `docs/architecture/Net.md`,
`docs/architecture.md`.

**Verified.** Complete battery on the merged plan tree (69a4846c5): PASS, units 10414/10420 (6 skipped), engine 586 suites (3 skipped), 13 goldens hash-identical; MasterServer.Tests 38/38.

**Original approach (kept for reference).**

**Goal.** "Drop the oldest at the cap" is written once, without `List.RemoveAt(0)`.

**Evidence (confidence: traced by audit agent, not re-read).** Five copies: `EnetTransport.cs:465`,
`WebRtcTransport.cs:581`, `NetLobby.cs:806/845/871`, each `RemoveAt(0)` on a `List`.

**Approach.** `Queue<T>` plus one small helper used by all five.

**Model recommendation.** Sonnet: a mechanical swap once each list's other uses are read.

**Verify.** A behaviour-preserving refactor, so no test fails before.
`NetLobbyTests.ChatPastTheCapDropsTheOldestLinesAndKeepsTheRestInOrder` pins the chat cap (70 lines
keep the newest 64 in order); the existing held-payload tests and `webrtc-transport` cover the
carriers.

"""Write the career's mission prose pool, CSVM/data/career_prose.json, with Claude.

The pool holds templates and fragments; the game fills a template's {slots} from the contract
and picks every variant from Contract.Seed. This script writes only the cells the pool lacks,
so a new faction or port costs one rerun and hand edits survive. The `pieces` and `ruins` cells, a
job about a set piece and the names of the ruins, are written by hand and no rerun touches them.

  python CSVM/data/career_prose.py --backend claude-code          # fill gaps through `claude -p`
  python CSVM/data/career_prose.py --backend api --batch          # fill gaps through the Batch API
  python CSVM/data/career_prose.py --sample --backend claude-code # one cell + review sheet in .scratch

The api backend needs `pip install anthropic` and ANTHROPIC_API_KEY or CLAUDE_API_KEY.
"""

import argparse
import json
import os
import random
import re
import subprocess
import sys
import tempfile
import time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

DATA = Path(__file__).resolve().parent
ROOT = DATA.parent.parent
POOL = DATA / "career_prose.json"
MODEL = "claude-sonnet-5-5"

JOBS = {  # JobType -> what the job is, for the prompt. Defence is never on a board.
    "Patrol": "fly a patrol route and shoot down the enemy fighters met on it",
    "Strike": "destroy the target's ground site (depots, hangars, guns) past its fighters and flak",
    "Bounty": "hunt down and shoot down a named enemy ace who flies with an escort",
    "Duel": "meet a named enemy ace alone, one plane each, guns only",
    "ClientDefence": "defend the employer's zeppelin against raider waves; lose the hull and the fee is lost",
    "ZeppelinAssault": "bring down an enemy zeppelin flying its route with an escort",
    "CargoRaid": "force an enemy cargo zeppelin to strike its colours and board it for its crates",
    "Escort": "keep the employer's zeppelin alive along its route against raider waves",
    "GroundDefence": "defend the employer's ground site against raider waves",
    "Recon": "fly low over each of the target's marked sites to see what stands there, then leave; shooting down fighters is not asked",
    "Rescue": "hold the site where a downed pilot waits while a pickup plane lands, waits and flies him out; lost if the pickup is shot down",
    "TrainDefence": "keep the employer's train running along its line to the end of its run against raider waves; lose the locomotive and the fee is lost",
    "TrainAttack": "stop an enemy train on its line before the end of its run by destroying its locomotive, past its fighter escort and the flak gun riding one of its cars",
    "Smuggling": "fly a cargo low past the target's patrols through marked checkpoints to a drop, against the clock; each time it is spotted the fee is cut",
}
EVENTS = {  # EventSortieKind -> what happens; told by the player's own crew, not an employer.
    "PilotDuel": "two of the player's own gang settle a quarrel in the air, first down loses",
    "MerchantDefence": "a merchant zeppelin in distress calls for help against raiders",
    "MerchantRaid": "a merchant zeppelin in distress is easy pickings for the gang",
    "CameraPlane": "a film studio's camera plane flies along on the next job to film it, for a bonus",
    "Mutiny": "mutineers have made off with some of the gang's planes and must be downed before they escape",
    "Hunters": "bounty hunters attack the gang's zeppelin at its mooring",
}
SHIP_JOBS = {"ClientDefence": "your own zeppelin", "Escort": "your own zeppelin", "ZeppelinAssault": "the enemy zeppelin", "CargoRaid": "the enemy zeppelin"}
SHIP_EVENTS = {"MerchantDefence": "the merchant zeppelin", "MerchantRaid": "the merchant zeppelin", "Hunters": "the gang's own zeppelin"}
SHIP_SLOT = ("- {{ship}}: the name of {0}, like 'Night Heron'. It is the one slot without an article, so write 'the {{ship}}', "
             "never right after 'zeppelin' or 'airship'. Use it once, in {1}, and write 'she', 'the zeppelin' or "
             "'the airship' for the rest.\n")
NO_FLAG = ("{raiders}: always the plural phrase 'raiders under no flag' (takes 'have', 'are', 'their'); "
           "it is the only name the attackers have")
DEFENCES = {  # DefenceKind -> (what happens, what {raiders} is, the slots every variant uses); told by the crew chief.
    "Ambush": (
        "raiders attack the gang's own zeppelin at its mooring at {port}; the gang's fighters launch to save the hull",
        NO_FLAG, ("raiders", "port", "place", "ship")),
    "Crossing": (
        "raiders jump the gang's fighters out over the open sea, far from any coast, on the crossing to {port}; "
        "the zeppelin is not in this fight, so the fighters meet them alone", NO_FLAG, ("raiders", "port")),
    "Overland": (
        "raiders jump the gang's fighters {place} on the trip to {port}; the zeppelin is not in this fight, "
        "so the fighters meet them alone", NO_FLAG, ("raiders", "port", "place", "ship")),
    "Collectors": (
        "the gang has missed a second debt instalment, so its moneylender has hired {raiders}, a private security "
        "firm, to collect by force at the mooring at {port}; lose the zeppelin to them and the gang is finished",
        "{raiders}: the firm, a singular noun phrase like 'the Sacred Trust company' (takes 'has', 'is', 'its')",
        ("raiders", "port", "ship")),
    "Hunt": (
        "the gang is wanted, and the law, {raiders}, comes for its zeppelin at the mooring at {port} with fighters "
        "and a navy hull", "{raiders}: the nation, a singular noun phrase like 'the Empire State' (takes 'has', 'is', 'its')",
        ("raiders", "port", "ship")),
}
VOICES = {  # faction kind -> how its envoy talks
    "PirateGang": "an air-pirate gang's boss: brash, greedy, swaggering, slang",
    "Corporation": "an aviation corporation's executive: businesslike, contracts and market share",
    "SecurityCompany": "a private security firm's manager: clipped, professional, liability-minded",
    "Militia": "a city militia's commander: civic pride, rough patriotism, short on money",
    "Nation": "a nation's air ministry officer: formal, duty and sovereignty, diplomatic euphemism",
}
SETTING = (
    "Setting: an alternate-history 1930s North America broken up into rival nations "
    "(Pacifica, the Nation of Hollywood, the Empire State, the Republic of Texas, ...) after the "
    "United States collapsed. Air pirates, mercenary gangs, militias and corporations fight in "
    "fighter planes; zeppelins carry cargo and serve as flying bases. Tone: pulp adventure serial."
)
FACT_RULE = (
    "Facts rule: state no mission fact the text cannot know. No numbers or digits, no counts "
    "of planes or targets, no times of day, no weather, no deadlines, no named people, places "
    "or organisations except through the {slots} listed. Promise nothing beyond the fee: no "
    "share of loot, no refuge, refuelling, reinforcements or other help, unless the job says so. "
    "Never call an enemy ace or pilot he or she; an ace may be either. "
    "Motive, backstory and colour are free."
)

BOARD_SLOTS = {"employer", "target", "target_epithet", "place", "port", "fee"}
TAIL_SLOTS = {"direction", "ace", "target", "place"}  # no {port}: the sortie starts there
EVENT_SLOTS = {"port", "place", "crew", "rival"}
DEFENCE_SLOTS = {"raiders", "port", "place", "crew", "ship"}


def load(name):
    return json.loads((DATA / name).read_text(encoding="utf-8"))


def cells(factions, ports):
    """Every cell the pool should hold: (key, prompt, schema, allowed slots or None)."""
    # Every pair, not only the jobs a faction lists: a broker's contract hires any faction for any job.
    kinds = sorted({f["kind"] for f in factions})
    out = []
    for job, kind in ((j, k) for j in sorted(JOBS) for k in kinds):
        ace = job in ("Bounty", "Duel")
        owner = SHIP_JOBS.get(job)
        ship = {"ship"} if owner else set()
        out.append((
            f"jobs.{job}.{kind}",
            f"{SETTING}\n\nWrite contract pitches for a mercenary fighter-pilot gang. The speaker is "
            f"{VOICES[kind]}, speaking to the gang's captain as 'you' and of their own side as 'we'. "
            f"The job: {JOBS[job]}.\n\n"
            "`story`: 10 variants, about 3 to 5 sentences each, giving the reason for the job: a "
            "grudge, a debt, a rivalry, a threat, a stolen shipment, wounded pride. The reason must "
            "lead to this job and no other: a protective job is about what the hull or site carries "
            "and who threatens it, a hunt is about the person hunted, a raid about what is taken. "
            "Vary the motive and the opening across variants. The speaker says 'we' for their own "
            "side and never names it. "
            "Slots, each a ready phrase that carries its own article or determiner, so never put "
            "'the', 'them', 'those' or a preposition-less gap before one:\n"
            "- {target}: the faction to fight, a singular noun phrase like 'the Black Hat gang' or "
            "'the Kingdom of Hawaii' (takes 'has', 'is', 'its').\n"
            "- {target_epithet}: a contemptuous singular name for it like 'that pack of sky-jackals', "
            "used as a whole noun phrase.\n"
            "- {place}: where it happens, carrying its own preposition (like 'over the cane fields "
            "of Kapuai', 'above the East River'); write it where a place adverbial fits, never "
            "after a preposition of your own nor after a verb that needs one ('cross', 'reach', "
            "'enter').\n"
            "- {port}: the town's name, like 'Manhattan'.\n"
            "- {fee}: the money, like '$2,500'.\n"
            f"{SHIP_SLOT.format(owner, 'every variant') if owner else ''}"
            "Every variant uses {target} and {place}; {fee} only in some variants, at most once.\n\n"
            f"`tail`: 6 variants, each 1 or 2 sentences the speaker adds at the briefing: where to go, "
            f"using {{direction}}, a bare compass point in lowercase ('northeast', 'south'), so write "
            f"the phrase around it ('to the {{direction}}', 'due {{direction}}', 'head {{direction}}')"
            f"{'; and name the ace by {ace}, never by he or she, since an ace may be either' if ace else ''}. "
            "May use {target} and {place}.\n\n" + FACT_RULE,
            {"story": 10, "tail": 6},
            (BOARD_SLOTS | ship, TAIL_SLOTS | ({"ace"} if ace else set()), ship),
        ))
    for kind, what in EVENTS.items():
        ship = {"ship"} if kind in SHIP_EVENTS else set()
        out.append((
            f"events.{kind}",
            f"{SETTING}\n\nWrite short briefings told by the gang's own crew chief to the captain "
            f"('you'). What happens: {what}.\n\n`story`: 8 variants, each 3 to 5 sentences. Slots: "
            "{port} (the town), {place} (the area), {crew} (a crew member's name), {rival} (a rival "
            "pilot's name). Use each slot only where it fits.\n"
            f"{SHIP_SLOT.format(SHIP_EVENTS[kind], 'every variant') if ship else ''}\n" + FACT_RULE,
            {"story": 8},
            (EVENT_SLOTS | ship, None, ship),
        ))
    for kind, (what, raiders, need) in DEFENCES.items():
        place = ("{place}: where it happens, carrying its own preposition (like 'above the harbour', 'over "
                 "the Texas Panhandle'); write it where a place adverbial fits.\n" if "place" in need else
                 "No {place}: name the sea in your own words, never a named sea or coast.\n")
        ship = SHIP_SLOT.format("the gang's own zeppelin", "every variant" if "ship" in need else "some variants")
        out.append((
            f"defences.{kind}",
            f"{SETTING}\n\nWrite short briefings told by the gang's own crew chief to the captain ('you'). "
            f"What happens: {what}.\n\n`story`: 8 variants, each 3 to 5 sentences: who the attackers are, "
            "where they struck, and why the captain must fly now. Vary the opening across variants. Slots, "
            "each a ready phrase that carries its own article, so never put 'the' before one:\n"
            f"- {raiders}.\n- {{port}}: the town's name, like 'Manhattan'.\n- {place}"
            "- {crew}: a crew member's name, in some variants only.\n"
            f"{ship}"
            f"Every variant uses {', '.join('{' + s + '}' for s in need)}, each at least once.\n\n" + FACT_RULE,
            {"story": 8},
            (DEFENCE_SLOTS if "place" in need else DEFENCE_SLOTS - {"place"}, None, set(need)),
        ))
    for f in factions:
        out.append((
            f"factions.{f['id']}",
            f"{SETTING}\n\nThe faction '{f['name']}' is a {f['kind']}.\n\n`names`: 4 ways a "
            "sentence can name it, each a singular noun phrase with the article English needs, "
            "taking 'has' and 'its' (like 'the Black Hat gang', 'the Kingdom of Hawaii'; never a "
            "plural like 'the Black Hats' or 'the Hawaiians'). `epithets`: 5 contemptuous singular "
            "names its enemies call it, each starting with 'that' (like 'that pack of sky-jackals'). "
            "No digits.",
            {"names": 4, "epithets": 5},
            None,
        ))
    for p in ports:
        known = p.get("place") or p["name"]
        out.append((
            f"ports.{p['id']}",
            f"{SETTING}\n\nThe port '{p['name']}' (region {p['region']}, owned by {p['nation']}"
            f"{', lawless' if p.get('lawless') else ''}; the area is known as '{known}').\n\n"
            "`areas`: 5 short place adverbials for where a fight in the air happens around it, "
            "each with its own preposition (like 'over the cane fields of Kapuai', 'above the "
            "harbour', 'along the windward cliffs'). No weather, clouds or time of day. Real "
            "geography only. No digits.",
            {"areas": 5},
            None,
        ))
    return out


def schema(counts):
    return {
        "type": "object",
        "properties": {k: {"type": "array", "items": {"type": "string"}} for k in counts},
        "required": list(counts),
        "additionalProperties": False,
    }


def problem(line, allowed, slots, names):
    """Why a line breaks the facts rule, or None."""
    if re.search(r"\d", line):
        return "digit"
    for s in re.findall(r"\{(\w+)\}", line):
        if s not in allowed:
            return f"slot {{{s}}}"
    if slots:  # templates only: a capitalised word mid-sentence must be a known name
        for m in re.finditer(r"\b[A-Z][a-z']+\b", line):
            before = line[: m.start()].rstrip(" \"'“‘")
            if before and before[-1] not in ".!?:" and m.group() not in names and not m.group().startswith("I'"):
                return f"name '{m.group()}'"
    return None


def validate(value, counts, slots, names):
    """The cell with rule-breaking lines dropped, and the dropped lines; None when a field keeps
    fewer than half its variants."""
    kept, dropped = {}, []
    for field, n in counts.items():
        allowed = slots[0 if field != "tail" else 1] if slots else set()
        need = slots[2] if slots and field != "tail" else set()
        kept[field] = []
        for line in value.get(field) or []:
            why = problem(line, allowed, slots, names) or next((f"no {{{s}}}" for s in sorted(need) if f"{{{s}}}" not in line), None)
            (dropped.append(f"{why}: {line}") if why else kept[field].append(line))
        if len(kept[field]) < (n + 1) // 2:
            return None, dropped + [f"{field}: {len(kept[field])} of {n} left"]
    return kept, dropped


def ask_claude_code(prompt, counts):
    text = (prompt + "\n\nAnswer with only a JSON object with the arrays "
            + ", ".join(f"`{k}` ({n} strings)" for k, n in counts.items())
            + ". No prose around it, no code fence.")
    # Run outside the repo so the nested session loads none of its CLAUDE.md, hooks or memory.
    run = subprocess.run(["claude", "-p", "--model", "sonnet", "--output-format", "json"],
                         input=text, capture_output=True, text=True, encoding="utf-8",
                         cwd=tempfile.gettempdir())
    if run.returncode != 0:
        raise RuntimeError(run.stderr.strip() or run.stdout.strip())
    result = json.loads(run.stdout)["result"].strip()
    result = re.sub(r"^```(?:json)?\s*|\s*```$", "", result)
    return json.loads(result)


def api_params(prompt, counts):
    return {
        "model": MODEL,
        "max_tokens": 16000,
        "output_config": {"effort": "medium", "format": {"type": "json_schema", "schema": schema(counts)}},
        "messages": [{"role": "user", "content": prompt}],
    }


def message_json(msg, key):
    if msg.stop_reason == "refusal":
        raise RuntimeError(f"{key}: refused")
    return json.loads(next(b.text for b in msg.content if b.type == "text"))


def ask_api(todo):
    import anthropic

    client = anthropic.Anthropic(api_key=os.environ.get("ANTHROPIC_API_KEY") or os.environ.get("CLAUDE_API_KEY"))
    out = {}

    def one(cell):
        key, prompt, counts, _ = cell
        try:
            msg = client.beta.messages.create(
                **api_params(prompt, counts),
                betas=["server-side-fallback-2026-07-01"],
                fallbacks="default",
            )
            out[key] = message_json(msg, key)
        except (anthropic.APIError, RuntimeError, ValueError) as e:
            print(f"  {key}: {e}", file=sys.stderr)

    with ThreadPoolExecutor(8) as pool:
        list(pool.map(one, todo))
    return out


def ask_batch(todo):
    import anthropic

    client = anthropic.Anthropic(api_key=os.environ.get("ANTHROPIC_API_KEY") or os.environ.get("CLAUDE_API_KEY"))
    ids = {f"c{i}": key for i, (key, *_) in enumerate(todo)}
    batch = client.messages.batches.create(requests=[
        {"custom_id": f"c{i}", "params": api_params(prompt, counts)}
        for i, (_, prompt, counts, _) in enumerate(todo)
    ])
    print(f"batch {batch.id}, {len(todo)} requests")
    while (batch := client.messages.batches.retrieve(batch.id)).processing_status != "ended":
        time.sleep(30)
    out = {}
    for r in client.messages.batches.results(batch.id):
        key = ids[r.custom_id]
        if r.result.type != "succeeded":
            print(f"  {key}: {r.result.type}", file=sys.stderr)
            continue
        try:
            out[key] = message_json(r.result.message, key)
        except (RuntimeError, ValueError) as e:
            print(f"  {key}: {e}", file=sys.stderr)
    return out


def get(pool, key):
    node = pool
    for part in key.split("."):
        node = node.get(part) if isinstance(node, dict) else None
    return node


def put(pool, key, value):
    *path, last = key.split(".")
    node = pool
    for part in path:
        node = node.setdefault(part, {})
    node[last] = value


def fill(rng, text, slots):
    text = re.sub(r"\{(\w+)\}", lambda m: rng.choice(slots[m.group(1)]) if isinstance(slots[m.group(1)], list)
                  else slots[m.group(1)], text)
    # A slot that opens a sentence starts lowercase ("the Black Hat gang"); the game does the same.
    return re.sub(r"(^|[.!?]\s+)([a-z])", lambda m: m.group(1) + m.group(2).upper(), text)


def review(pool, factions, ports, path, n=4):
    """Resolved board + briefing texts, for judging the tone. ponytail: picks are Python's random,
    not the game's Contract.Seed stream; the game's picker comes once the tone is approved."""
    rng = random.Random(1)
    by_id = {f["id"]: f for f in factions}
    lines = ["# Career prose sample\n"]
    for jobkey, cell in pool.get("jobs", {}).items():
        for kind, texts in cell.items():
            employers = [f for f in factions if f["kind"] == kind and jobkey in f["jobs"]
                         and get(pool, f"factions.{f['id']}")]
            for i in range(n):
                if not employers:
                    break
                emp = rng.choice(employers)
                targets = [by_id[t] for t in emp["enemies"] if t in by_id and get(pool, f"factions.{t}")]
                if not targets:
                    break
                tgt = rng.choice(targets)
                known = [p for p in ports if get(pool, f"ports.{p['id']}")] or ports
                port = rng.choice([p for p in known if p["nation"] in (emp["id"], tgt["id"])] or known)
                slots = {
                    "employer": pool["factions"][emp["id"]]["names"],
                    "target": pool["factions"][tgt["id"]]["names"],
                    "target_epithet": pool["factions"][tgt["id"]]["epithets"],
                    "place": pool.get("ports", {}).get(port["id"], {}).get("areas") or [port["name"]],
                    "port": port["name"],
                    "ship": rng.choice(["Night Heron", "Winter Lapwing"]),
                    "fee": f"${rng.randrange(8, 60) * 250:,}",
                    "direction": rng.choice(["northeast", "west", "south", "east", "southwest"]),
                    "ace": rng.choice(["Kid Malone", "Ruby Vance"]),
                }
                story = fill(rng, rng.choice(texts["story"]), slots)
                tail = fill(rng, rng.choice(texts["tail"]), slots)
                lines.append(f"## {jobkey} ({kind}) {i + 1}: {emp['name']} vs {tgt['name']}, {port['name']}\n")
                lines.append(f"**Board:** {story}\n\n**Briefing adds:** {tail}\n")
    path.write_text("\n".join(lines), encoding="utf-8")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--backend", choices=["api", "claude-code"], required=True)
    ap.add_argument("--batch", action="store_true", help="api backend: one Batch API job at half price")
    ap.add_argument("--sample", action="store_true", help="regenerate a few cells into .scratch and write a review sheet")
    ap.add_argument("--cell", nargs="+", help="--sample's template cells", default=[
        "jobs.CargoRaid.PirateGang", "jobs.Escort.Corporation", "jobs.Bounty.SecurityCompany",
        "jobs.ZeppelinAssault.Militia", "jobs.GroundDefence.Nation"])
    ap.add_argument("--limit", type=int, help="write at most this many cells")
    args = ap.parse_args()

    factions = load("career_factions.json")["factions"]
    ports = load("career_ports.json")["ports"]
    names = {w for f in factions for w in f["name"].split()} | {w for p in ports for w in p["name"].split()}
    names |= {w for p in ports for w in (p.get("place") or "").split()}
    names |= {"God", "Lord", "Captain", "Mister", "Majesty", "His", "Her"}
    every = cells(factions, ports)

    if args.sample:
        out_dir = ROOT / ".scratch" / "career-prose"
        out_dir.mkdir(parents=True, exist_ok=True)
        pool_path = out_dir / "sample_pool.json"
        # One employer per faction kind, an enemy for each, and a port per region.
        want = set(args.cell) | {f"factions.{f}" for f in (
            "black-hat", "black-swan", "blake-aviation", "hughes-aviation", "sacred-trust",
            "hollywood-knight", "Kingdom of Hawaii")} | {f"ports.{p}" for p in (
            "kapuai", "hollywood", "sky-haven", "manhattan")}
        pool = {}
        todo = [c for c in every if c[0] in want]
    else:
        pool_path = POOL
        pool = json.loads(POOL.read_text(encoding="utf-8")) if POOL.exists() else {}
        todo = [c for c in every if get(pool, c[0]) is None]
    if args.limit:
        todo = todo[: args.limit]
    print(f"{len(todo)} cells to write")

    if args.backend == "claude-code":
        got = {}
        for key, prompt, counts, _ in todo:
            print(f"  {key}")
            try:
                got[key] = ask_claude_code(prompt, counts)
            except (RuntimeError, ValueError) as e:
                print(f"  {key}: {e}", file=sys.stderr)
    else:
        got = ask_batch(todo) if args.batch else ask_api(todo)

    failed = 0
    for key, _, counts, slots in todo:
        if key not in got:
            failed += 1
            continue
        kept, dropped = validate(got[key], counts, slots, names)
        if dropped:
            print(f"  {key} dropped:\n    " + "\n    ".join(dropped), file=sys.stderr)
        if kept is None:
            failed += 1
            continue
        put(pool, key, kept)
    pool_path.write_text(json.dumps(pool, indent=2, ensure_ascii=False, sort_keys=True) + "\n", encoding="utf-8")
    print(f"wrote {len(todo) - failed} cells to {pool_path}, {failed} failed")
    if args.sample:
        review(pool, factions, ports, pool_path.parent / "review.md")
        print(f"review sheet: {pool_path.parent / 'review.md'}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())

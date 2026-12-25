using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CSVM.Testing;

/// <summary>The registry of the in-engine assertion suites, discovered from the
/// <see cref="SuiteAttribute"/> each body carries in the <c>*Suites.cs</c> modules. It holds no
/// per-suite table of its own: a suite's name and description live on the suite, so adding one
/// touches one file.</summary>
public static class SuiteCatalog
{
    // The suites `--run-tests=tier:quick` runs: one representative per failure surface, checked in
    // here rather than inferred from a diff. Membership is a judgement about the SET, which is why
    // it stays a list rather than moving onto the bodies. The selection rule is in docs/tooling.md;
    // the tier is partial and the full catalog stays the landing gate.
    public static readonly IReadOnlyList<string> QuickTier = new[]
    {
        "puffer-modes",
        "loadout-bind",
        "weapons-fire",
        "air-to-air",
        "ai-actor",
        "instant-action",
        "damage-stages",
        "damage-hd",
        "effect-template-mesh",
        "chapter-census",
        "target-selection",
        "campaign-objectives",
        "capture-poses",
    };

    // The suites `--run-tests=tier:ci` runs and CI requires to pass. A suite earns membership by
    // passing with no extraction but the --synthetic-data tree, headless, with no IPv6 loopback
    // and no OS shell. A listed suite that loses its input must go red, so this tier counts a skip
    // as a failure. A suite joins when it stops needing the install. One name per line, sorted;
    // the rule is in docs/tooling.md.
    public static readonly IReadOnlyList<string> CiTier = new[]
    {
        "ai-actor",
        "ai-airframe-pool",
        "ai-engine-listeners",
        "ai-engine-rearm",
        "ai-gunnery",
        "ai-modes",
        "ai-pursues-structure",
        "ai-target-rescore",
        "ai-voice",
        "ai-weapon-emitters",
        "aim-assist",
        "air-to-air",
        "aircraft-first-targeting",
        "anim-call-start-order",
        "anim-clock-realtime",
        "audio-buses",
        "audio-levels-launch",
        "bindings-launch-load",
        "bindings-prompt-device",
        "blast-curve-cover-cap",
        "blast-neighbor-shape",
        "blinded-marker-hud",
        "bracket-scale-hud",
        "build-stamp-icons",
        "burst-light-envelope",
        "camera-zoom-keep",
        "campaign-coop-cutscene-fullscreen",
        "carried-state-silent",
        "carried-turrets",
        "chase-trail",
        "cinema-skip-pad",
        "cloud-shadow-globals",
        "cockpit-interior",
        "cockpit-overlay-pass",
        "cockpit-panel-staging",
        "cockpit-sun-bearing",
        "course-pane-cues",
        "course-shared-cuts",
        "damage-stage-slots",
        "damage-staging-pool",
        "damage-template-freed-anchor",
        "damage-template-pool",
        "danger-zone-photograph-fill",
        "death-camera",
        "disabling-hits",
        "display-det-guard",
        "display-render-scale",
        "display-shadow-quality",
        "effect-pool-reset",
        "effect-pool-spawn-pose",
        "effect-template-mesh",
        "emitter-host-deactivation",
        "empty-stage-net",
        "engine-cockpit-pitch",
        "engine-damage-phases",
        "engine-note",
        "engine-voice-duck",
        "enhanced-sound-cues",
        "exhaust-smoke",
        "exhaust-smoke-ai",
        "fade-walk-bound",
        "first-person-condition",
        "flight-input-handback",
        "flight-live-respawn-gate",
        "flight-mouse-capture",
        "flight-mouse-cutscene",
        "flight-mouse-scheme",
        "flight-mouse-scheme-live",
        "flight-roster-transaction",
        "flight-telemetry-gate",
        "flyby-camera",
        "forward-rotation",
        "gasbag-ordnance-gate",
        "gltf-export",
        "gltf-export-names",
        "graphics-switch-cover",
        "graze-bounce",
        "ground-contact-core",
        "hd-model-cockpit1",
        "hd-model-mesh-import",
        "hd-model-swap",
        "heat-shimmer",
        "hostile-marker-hud",
        "hud-auto-dock-line",
        "hud-crash-prompt",
        "hud-kill-line",
        "hud-layout-editor",
        "hud-layout-placement",
        "hud-mode-cycle-splitscreen",
        "hud-mode-parts",
        "impact-orientation",
        "incoming-fire-cues",
        "inert-aircraft",
        "instant-action",
        "launch-direction-cache",
        "launch-velocity-decay",
        "menu-backdrop",
        "menu-host-address",
        "menu-instant-action-course",
        "menu-join-board",
        "menu-launch-return",
        "menu-original-boot",
        "menu-original-campaign",
        "menu-original-campaign-film",
        "menu-original-cheats",
        "menu-original-controls",
        "menu-original-controls-seats",
        "menu-original-hangar",
        "menu-original-instant-action",
        "menu-original-lobby",
        "menu-original-lobby-teams",
        "menu-original-outlaw-list",
        "menu-original-tracer-core",
        "menu-original-version",
        "menu-original-wrapup-core",
        "menu-player-setup-seats",
        "moonlit-mission",
        "motor-acceleration",
        "options-difficulty-launch",
        "options-targeting-launch",
        "options-view-launch",
        "ordnance-end-conditions",
        "ordnance-guidance",
        "ordnance-impact-effects",
        "ordnance-launch-axis",
        "pause-board",
        "pause-preferences-live-options",
        "perf-hud-layout",
        "plane-rig",
        "plane-shader-reuse",
        "plane-wobble-walk",
        "puffer-distance-fade",
        "puffer-draw-order",
        "puffer-idle-process-gate",
        "puffer-priority-size",
        "puffer-wind",
        "ranked-pool-carried-turret-dedup",
        "remote-airframe",
        "render-poses",
        "repeat-call-slots",
        "results-board-shell",
        "scene-build-throw-frees",
        "scorch-decals",
        "session-start-cover",
        "shootable-flyout",
        "smoke-screen",
        "sound-pack",
        "source-flash-warning",
        "source-picker",
        "source-screen",
        "source-upgrade",
        "spawn-props-by-def",
        "spawn-props-silent",
        "splitscreen-listeners",
        "spyglass-scale-hud",
        "start-state-swap-pool",
        "stick-discrete-buttons",
        "stunt-return-nitro",
        "sun-orientation",
        "target-flag",
        "target-input",
        "target-ref",
        "target-selection",
        "targeting-candidates",
        "team-model",
        "tex-dropin",
        "throttle-plate",
        "turret-death-effect-world-anchor",
        "turret-grouped-site-sightline",
        "turret-own-mount-sightline",
        "versus-local-bot-graze",
        "versus-spawn-empty-stage",
        "versus-spawn-net-table",
        "versus-spawn-rotation",
        "voice-runtime",
        "wait-for-completion",
        "warhawk-torpedo-run",
        "weapon-selector-input",
        "weapons-fire",
        "weather-cloud-layer",
        "weather-cockpit-whiteout",
        "weather-dome-background",
        "weather-lightning",
        "weather-sandstorm",
        "weather-sound",
        "wind-streaks",
        "world-lights-enhanced-budget",
        "world-lights-nearest-viewer",
        "world-query-reuse",
        "world-sound-falloff",
    };

    // The suites the landing gate leaves to `RunTests.ps1 -Release`: long scenarios, Enhanced
    // generators, and suites waiting on a real socket, thread, file or timer. Such waits go
    // red under the gate's parallel load or on a slower PC. A suite also joins when it costs the
    // gate over about 4 seconds and a cheaper gate suite or unit test covers its mechanism. The rule: docs/tooling.md. One name per line, sorted; the gate's total
    // has a limit (analysis/verification-budgets.json).
    public static readonly IReadOnlyList<string> ReleaseTier = new[]
    {
        "alpha-coverage-text",
        "campaign-balloon-marker",
        "campaign-bomber-crash-probe",
        "campaign-cabbie-run",
        "campaign-cm09-docking",
        "campaign-coop-blacke-owner",
        "campaign-coop-hangar-owner",
        "campaign-coop-start-grid-all",
        "campaign-cutscene-ownership",
        "campaign-hangar-handover",
        "campaign-launch-cadence",
        "campaign-medusa-wake",
        "campaign-racers",
        "campaign-zeppelin-crash",
        "canopy-activation",
        "career-air-race",
        "career-air-race-flags",
        "career-bomb-drop",
        "career-borrowed-hulls",
        "career-bounty-duel",
        "career-cargo-hull-looks",
        "career-cargo-raid",
        "career-client-defence",
        "career-collectors",
        "career-crate-hook",
        "career-crossing",
        "career-double-cross",
        "career-escort",
        "career-event-sorties",
        "career-generated-wait",
        "career-ground-defence",
        "career-hangar-shots",
        "career-hookup",
        "career-ironman",
        "career-legends",
        "career-mooring",
        "career-multi-site-strike",
        "career-night-sight",
        "career-orders",
        "career-overland",
        "career-placement-spawns",
        "career-raid-engines",
        "career-recon",
        "career-relaunch",
        "career-rescue",
        "career-shipped-scenarios",
        "career-smuggling",
        "career-sortie",
        "career-strip-launch",
        "career-traffic",
        "career-train",
        "career-unique-contracts",
        "career-waypoint-patrol",
        "career-weather",
        "career-weather-flown",
        "career-wingman-launch",
        "career-wingman-runs",
        "career-worlds-c1-c1b",
        "career-worlds-c1c-c2",
        "career-worlds-c2b-c3",
        "career-worlds-c4-c5",
        "career-worlds-desert",
        "career-worlds-islands",
        "career-zeppelin-assault",
        "career-zeppelin-heights",
        "city-buildings",
        "cloud-field-fade",
        "clutter-activation",
        "course-hud",
        "course-race-local",
        "ctf-towed-banner",
        "cutscene-letterbox",
        "dante-cannon-burnout",
        "death-not-a-revival",
        "enet-dual-stack",
        "enet-load-stall",
        "enet-quit-close",
        "enet-shaped-link",
        "enet-stable-ipv6-reply",
        "enet-transport",
        "gemini-breakup-rest",
        "gemini-engines-leave-the-bays",
        "goose-barge-chain",
        "graphics-live-switch",
        "graphics-retext-compiles",
        "graphics-shader-twins",
        "gun-hit-rate",
        "instant-action-end",
        "intro-hangar-lights",
        "lan-discovery",
        "landings-hookup-airframe",
        "landings-train-pickup-gate",
        "menu-original-connection",
        "menu-original-coop-boot",
        "menu-original-coop-film",
        "menu-original-coop-flow",
        "menu-original-copy-code",
        "mode-target-table",
        "music-states",
        "net-admission-over-cap",
        "net-ai-far-field",
        "net-ai-spawn",
        "net-ai-voice",
        "net-ai-world",
        "net-aircraft-replication",
        "net-blacke-warp",
        "net-bot-rearm",
        "net-bot-respawn",
        "net-bot-seat",
        "net-bot-seat-lossy",
        "net-bot-seeks",
        "net-bot-skill",
        "net-bot-voice",
        "net-bot-yield",
        "net-capture-the-flag",
        "net-combat-events",
        "net-coop-cabbie-delivered",
        "net-coop-career",
        "net-coop-career-acts",
        "net-coop-career-classes",
        "net-coop-career-decals",
        "net-coop-career-decals-stock",
        "net-coop-career-duel",
        "net-coop-career-films",
        "net-coop-career-hulls",
        "net-coop-career-race",
        "net-coop-career-strike",
        "net-coop-chain-kill",
        "net-coop-crash-return",
        "net-coop-direct-kill",
        "net-coop-guest-planes",
        "net-coop-guest-seats",
        "net-coop-guest-shot-kill",
        "net-coop-intro-field",
        "net-coop-legends",
        "net-coop-mission",
        "net-coop-persist-log",
        "net-coop-restart",
        "net-coop-scripted-break",
        "net-coop-wingman",
        "net-course-from-host",
        "net-course-lobby",
        "net-course-long-race",
        "net-crash-respawn",
        "net-ctf-bot",
        "net-custom-planes",
        "net-cutscene-remote-owner",
        "net-cutscene-skip-episode",
        "net-director-follow",
        "net-enet-join",
        "net-flight-chat",
        "net-guest-keymap",
        "net-human-field",
        "net-ipv6-join",
        "net-kill-line",
        "net-lobby-above-the-clouds",
        "net-lobby-deathmatch-mp1",
        "net-match-state",
        "net-mod-plane",
        "net-paint-jobs",
        "net-paint-pace",
        "net-paint-start",
        "net-pause-overlay",
        "net-player-voice",
        "net-positional-start",
        "net-range-gate",
        "net-rearm-deathmatch",
        "net-rearm-zeppelins",
        "net-relay-star",
        "net-remote-aircraft-sounds",
        "net-seats",
        "net-soak",
        "net-spawn-rotation",
        "net-start-board",
        "net-start-together",
        "net-stunt-race-bot",
        "net-stunt-race-end",
        "net-stunt-race-respawn",
        "net-stunt-race-wire",
        "net-surface-patrol",
        "net-swap-rewire",
        "net-team-deathmatch",
        "net-two-session",
        "net-versus-host-left",
        "net-versus-lives",
        "net-zeppelin-path",
        "net-zeppelin-vs-zeppelin",
        "net-zvz-bot",
        "net-zvz-turrets",
        "ocean-harbour-ramp",
        "paint-assign",
        "paint-editor",
        "paint-export",
        "paint-linked",
        "paint-outside",
        "paint-plane",
        "paint-plane-alone",
        "paint-polygon",
        "paint-sides",
        "render-thread-handoffs",
        "spyglass-sun",
        "stunt-race-bot",
        "stunt-race-bot-gate",
        "turret-class-guns-engage",
        "turret-self-fire",
        "vegetation-hangars",
        "versus-local-bot",
        "versus-local-crash-respawn",
        "webrtc-left-before-link",
        "webrtc-transport",
        "wingman-station",
        "world-merge",
        "zeppelin-broadside",
        "zeppelin-class-crash",
        "zeppelin-class-flag",
        "zeppelin-class-live-altsoba",
        "zeppelin-class-live-cargo-hull",
        "zeppelin-class-live-chicago",
        "zeppelin-class-live-cleveland",
        "zeppelin-class-live-echo",
        "zeppelin-class-live-hercules",
        "zeppelin-class-live-imperial",
        "zeppelin-class-live-kyritz",
        "zeppelin-class-live-legacy",
        "zeppelin-class-live-liberty",
        "zeppelin-class-live-lorain",
        "zeppelin-class-live-machiavellie",
        "zeppelin-class-live-paladin",
        "zeppelin-class-live-ridgerunner",
        "zeppelin-class-live-san-jacinto",
        "zeppelin-class-live-scimitar",
        "zeppelin-class-live-sealth",
        "zeppelin-class-live-sentinel",
        "zeppelin-class-live-stratoliner",
        "zeppelin-class-sounds",
        "zeppelin-hangar-bay",
        "zeppelin-strafe-wires",
    };

    /// <summary>The tier carrying that name, or null when none does (which a selector must treat
    /// as a miss, not as an empty selection).</summary>
    public static SuiteTier? Tier(string name)
    {
        if (name.Equals("quick", StringComparison.OrdinalIgnoreCase))
        {
            return new SuiteTier(QuickTier, SkipFails: false);
        }
        if (name.Equals("ci", StringComparison.OrdinalIgnoreCase))
        {
            return new SuiteTier(CiTier, SkipFails: true);
        }
        return null;
    }

    /// <summary>Every marked body, ordered by name. ⚠ Keep this order deterministic and
    /// machine-independent: <see cref="SuiteShards"/> breaks balancer ties on registry position and
    /// sorts each shard by it, so a rerun divides the same way only if the order does not move.
    /// Reflection order does not qualify; alphabetical does. No suite depends on running after
    /// another.</summary>
    internal static IReadOnlyList<TestHarness.Suite> Discover()
    {
        var found = new List<TestHarness.Suite>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in typeof(SuiteCatalog).Assembly.GetTypes())
        {
            const BindingFlags Where = BindingFlags.Static | BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (var method in type.GetMethods(Where))
            {
                if (method.GetCustomAttribute<SuiteAttribute>() is not { } mark)
                {
                    continue;
                }
                found.Add(new TestHarness.Suite(mark.Name, mark.What, Body(method, mark, seen)));
            }
        }
        found.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        return found;
    }

    // A malformed declaration throws rather than being skipped: a suite that quietly fails to
    // register runs nowhere and is reported by nothing, which is the failure the registry exists to
    // prevent.
    private static Action<TestContext> Body(MethodInfo method, SuiteAttribute mark, HashSet<string> seen)
    {
        string where = $"{method.DeclaringType?.Name}.{method.Name}";
        if (mark.Name.Length == 0 || mark.What.Length == 0)
        {
            throw new InvalidOperationException($"[Suite] on {where} carries an empty name or description");
        }
        if (!seen.Add(mark.Name))
        {
            throw new InvalidOperationException($"[Suite] name '{mark.Name}' is registered twice, at {where}");
        }
        if (method.ReturnType != typeof(void)
            || method.GetParameters() is not [{ ParameterType: var only }]
            || only != typeof(TestContext))
        {
            throw new InvalidOperationException(
                $"[Suite] on {where} must sit on a static void {method.Name}(TestContext) body");
        }
        return (Action<TestContext>)method.CreateDelegate(typeof(Action<TestContext>));
    }
}

/// <summary>A checked-in tier: the suite names it holds, and whether a member that SKIPs fails the
/// run. The rule rides on the tier, not the harness, so only a selector naming such a tier changes
/// what a skip means. Every other selector keeps SKIP as "the data was not there".</summary>
public sealed record SuiteTier(IReadOnlyList<string> Suites, bool SkipFails);

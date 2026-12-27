"""The baked smoke of a plane's death in the air (src/Effects/AirBlasts.cs): python bake.py

Simulates TAKES on the GPU and writes three pictures beside this file, every take's 8 x 8 frames under the last one's:

    smoke_a.webp.bin   R light from the right, G from the top,    B from behind,    A coverage
    smoke_b.webp.bin   R light from the left,  G from the bottom, B from the front, A fire (sqrt coded)
    smoke_mv.webp.bin  RG motion to the next frame, 0.5 = still, 1 = REACH tile widths

The six light terms are the smoke's own shadowing along the six axes. Needs moderngl, numpy and pillow.
With an output folder it bakes one take there from the options, as PNGs with a preview strip.
A smoke and fire solver on an N^3 grid (MacCormack advection, multigrid pressure solve), rendered down its z axis.
"""
import argparse
import json
import os
import subprocess
import sys
import tempfile
import time

import moderngl
import numpy as np
from PIL import Image

ap = argparse.ArgumentParser()
ap.add_argument("out", nargs="?")
ap.add_argument("--n", type=int, default=192)       # shortcut: 256 blows up a third of a second in, unexplained
ap.add_argument("--seed", type=int, default=3)
ap.add_argument("--name", default="boom")
ap.add_argument("--tile", type=int, default=256)
ap.add_argument("--grid", type=int, default=8)
ap.add_argument("--size", type=float, default=40.0)      # metres across the grid
ap.add_argument("--life", type=float, default=3.6)       # seconds baked
ap.add_argument("--early", type=float, default=1.6)      # frame i stands at life * (i / last) ** early
ap.add_argument("--expand", type=float, default=2.5)
ap.add_argument("--fuel", type=float, default=1.4)
ap.add_argument("--burn", type=float, default=6.0)
ap.add_argument("--curl", type=float, default=0.55)
ap.add_argument("--churn", type=float, default=55.0)
ap.add_argument("--lift", type=float, default=16.0)
ap.add_argument("--dense", type=float, default=1.1)
ap.add_argument("--thin", type=float, default=0.35)
ap.add_argument("--tank", type=float, default=1.3)       # radius of the first ball in metres
ap.add_argument("--lobes", type=int, default=5)
ap.add_argument("--streamers", type=int, default=5)
ap.add_argument("--drift", type=float, default=14.0)     # m/s along the plane's path
args = ap.parse_args()

# AirBlasts.TakeWidths holds the sizes, and its shader REACH, the life and the early exponent.
REACH = 0.0135
TAKES = [
    "--size 38 --seed 12 --fuel 1.9 --burn 3.5 --thin 2.2 --dense 0.6",
    "--size 46 --seed 8 --fuel 2.0 --burn 3.5 --thin 2.2 --dense 0.5 --lobes 7 --streamers 3 --churn 80",
    "--size 40 --seed 21 --fuel 2.1 --burn 3.5 --thin 2.2 --dense 0.6 --lobes 6",
]


def pack(folder):
    """The takes baked into folder, stacked and written beside this file."""
    here = os.path.dirname(os.path.abspath(__file__))
    stack = lambda kind: [np.asarray(Image.open(os.path.join(folder, f"take{i}_{kind}.png"))) for i in range(len(TAKES))]
    for kind in "ab":
        Image.fromarray(np.concatenate(stack(kind))).save(
            os.path.join(here, f"smoke_{kind}.webp.bin"), "WEBP", quality=85, alpha_quality=85, method=6, exact=True)
    still = []
    for i, m in enumerate(stack("mv")):
        reach = json.load(open(os.path.join(folder, f"take{i}.json")))["mv"]
        # A quarter of the size: motion is smooth, and it is only read between frames.
        small = m.reshape(m.shape[0] // 4, 4, m.shape[1] // 4, 4, 3).mean((1, 3)) / 255 - 0.5
        still.append(np.clip(small * reach / REACH + 0.5, 0, 1) * [1, 1, 0])
    Image.fromarray((np.concatenate(still) * 255 + 0.5).astype("u1")).save(
        os.path.join(here, "smoke_mv.webp.bin"), "WEBP", lossless=True)


if not args.out:
    with tempfile.TemporaryDirectory() as folder:
        for i, take in enumerate(TAKES):
            subprocess.run([sys.executable, __file__, folder, "--name", f"take{i}", *take.split()], check=True)
        pack(folder)
    sys.exit()

N, FRAMES = args.n, args.grid ** 2
rng = np.random.default_rng(args.seed)
os.makedirs(args.out, exist_ok=True)
gl = moderngl.create_standalone_context(require=450)

HEAD = f"""#version 450
const int N = {N}; const float SIZE = {args.size}; const float H = SIZE / float(N);
"""


def program(body, group="8, 8, 8"):
    return gl.compute_shader(HEAD + f"layout(local_size_x={group.split(',')[0]}, local_size_y={group.split(',')[1]}, local_size_z={group.split(',')[2]}) in;\n" + body)


def vol(n, comps, dtype="f2"):
    tex = gl.texture3d((n, n, n), comps, dtype=dtype)
    tex.filter = (moderngl.LINEAR, moderngl.LINEAR)
    tex.repeat_x = tex.repeat_y = tex.repeat_z = False
    return tex


def run(prog, n, images=(), textures=(), groups=None, **uniforms):
    for name, value in uniforms.items():
        if name in prog:
            prog[name].value = value
    for unit, (tex, write) in enumerate(images):
        tex.bind_to_image(unit, read=True, write=write)
    for unit, tex in enumerate(textures):
        tex.use(unit)
    g = (n + 7) // 8
    prog.run(*(groups or (g, g, g)))
    gl.memory_barrier()


# One semi-Lagrangian step, forward or back. The mid-point rule keeps swirls from spiralling out.
CARRY = program("""
layout(binding=0, rgba16f) writeonly uniform image3D dst;
layout(binding=0) uniform sampler3D src; layout(binding=1) uniform sampler3D vel;
uniform float dt;
void main() {
    ivec3 c = ivec3(gl_GlobalInvocationID); vec3 p = (vec3(c) + 0.5) / N;
    vec3 v = texture(vel, p - texelFetch(vel, c, 0).xyz * dt * 0.5 / SIZE).xyz;
    imageStore(dst, c, texture(src, p - v * dt / SIZE));
}""")
# MacCormack's correction, held inside the eight values the step read from.
CORRECT = program("""
layout(binding=0, rgba16f) writeonly uniform image3D dst;
layout(binding=0) uniform sampler3D src; layout(binding=1) uniform sampler3D vel;
layout(binding=2) uniform sampler3D fore; layout(binding=3) uniform sampler3D back;
uniform float dt; uniform float damp; uniform float smooth_;
void main() {
    ivec3 c = ivec3(gl_GlobalInvocationID); vec3 p = (vec3(c) + 0.5) / N;
    vec3 v = texture(vel, p - texelFetch(vel, c, 0).xyz * dt * 0.5 / SIZE).xyz;
    ivec3 b = ivec3(floor((p - v * dt / SIZE) * N - 0.5));
    vec4 lo = vec4(1e9), hi = vec4(-1e9);
    for (int i = 0; i < 8; i++) {
        vec4 s = texelFetch(src, clamp(b + ivec3(i & 1, (i >> 1) & 1, i >> 2), ivec3(0), ivec3(N - 1)), 0);
        lo = min(lo, s); hi = max(hi, s);
    }
    vec4 a = texelFetch(fore, c, 0);
    vec4 r = clamp(a + 0.5 * (texelFetch(src, c, 0) - texelFetch(back, c, 0)), lo, hi);
    r = mix(r, a, smooth_);    // the pressure solve cannot see a ripple of two cells, this damps it
    vec3 e = min(vec3(c), vec3(N - 1 - c)) * H;
    r *= clamp(min(e.x, min(e.y, e.z)) / 2.0, 0.0, 1.0);
    imageStore(dst, c, r * damp);
}""")
SPIN = program("""
layout(binding=0, rgba16f) writeonly uniform image3D dst; layout(binding=0) uniform sampler3D vel;
#define V(x, y, z) texelFetchOffset(vel, c, 0, ivec3(x, y, z)).xyz
void main() {
    ivec3 c = clamp(ivec3(gl_GlobalInvocationID), ivec3(1), ivec3(N - 2));
    vec3 dx = V(1,0,0) - V(-1,0,0), dy = V(0,1,0) - V(0,-1,0), dz = V(0,0,1) - V(0,0,-1);
    vec3 w = vec3(dy.z - dz.y, dz.x - dx.z, dx.y - dy.x) / (2.0 * H);
    imageStore(dst, ivec3(gl_GlobalInvocationID), vec4(w, length(w)));
}""")
# state: x fuel, y heat, z soot, w this step's expansion
REACT = program("""
layout(binding=0, rgba16f) uniform image3D vel; layout(binding=1, rgba16f) uniform image3D state;
layout(binding=0) uniform sampler3D spin; layout(binding=1) uniform sampler3D noise;
uniform float dt, t, burn, expand, curl, churn, lift, thin; uniform vec3 shift;
uniform int bursts; uniform vec4 ball[16]; uniform vec4 push[16];
#define W(x, y, z) texelFetchOffset(spin, c, 0, ivec3(x, y, z)).w
void main() {
    ivec3 q = ivec3(gl_GlobalInvocationID); vec3 p = (vec3(q) + 0.5) * H - SIZE * 0.5;
    vec4 s = imageLoad(state, q); vec3 v = imageLoad(vel, q).xyz;
    vec3 rag = texture(noise, p / 9.0 + shift).xyz * 0.55 + texture(noise, p / 3.7 - shift).xyz * 0.3;
    for (int i = 0; i < bursts; i++) {
        vec3 d = p - ball[i].xyz; float r = length(d);
        float in_ = clamp((ball[i].w + rag.x * ball[i].w * 0.45 - r) / 0.35, 0.0, 1.0);
        s.x += in_ * push[i].w * (1.0 + 0.6 * rag.y);
        s.y = max(s.y, in_ * 1.5);
        v = mix(v, push[i].xyz + d / max(r, 0.3) * 18.0 + rag * 14.0, in_);
    }
    float used = s.y > 0.2 ? min(s.x, burn * dt * (0.25 + s.x)) : 0.0;
    s.x -= used; s.y += used * 1.7; s.z += used * 1.5; s.w = used * expand / dt;
    s.y = clamp(s.y - dt * (0.5 * s.y + 1.25 * s.y * s.y * s.y), 0.0, 1.8);
    s.z *= exp(-dt * (0.08 + thin * smoothstep(1.0, 2.8, t)) - 0.18 * used * expand);
    ivec3 c = clamp(q, ivec3(1), ivec3(N - 2));
    vec3 g = vec3(W(1,0,0) - W(-1,0,0), W(0,1,0) - W(0,-1,0), W(0,0,1) - W(0,0,-1));
    float inside = clamp(s.z * 2.0 + s.y, 0.0, 1.0);
    vec3 f = curl * H * cross(g / (length(g) + 1e-2), texelFetch(spin, c, 0).xyz) * 10.0;
    f *= min(1.0, 220.0 / (length(f) + 1e-3));    // unbounded, it feeds the finest swirls until they blow up
    f += churn * (exp(-t * 2.6) + 0.06) * inside * (texture(noise, p / 13.0 + shift * 0.3).xyz + 0.6 * texture(noise, p / 5.1 - shift * 0.5).xyz);
    f.y += lift * s.y - 0.5 * s.z;
    imageStore(vel, q, vec4(v + f * dt, 0.0)); imageStore(state, q, s);
}""")
DIVERGE = program("""
layout(binding=0, r32f) writeonly uniform image3D rhs;
layout(binding=0) uniform sampler3D vel; layout(binding=1) uniform sampler3D state;
vec3 V(ivec3 c) { return any(lessThan(c, ivec3(0))) || any(greaterThanEqual(c, ivec3(N))) ? vec3(0.0) : texelFetch(vel, c, 0).xyz; }
void main() {
    ivec3 c = ivec3(gl_GlobalInvocationID); const ivec2 e = ivec2(1, 0);
    float d = (V(c + e.xyy).x - V(c - e.xyy).x + V(c + e.yxy).y - V(c - e.yxy).y + V(c + e.yyx).z - V(c - e.yyx).z) / (2.0 * H);
    imageStore(rhs, c, vec4(d - texelFetch(state, c, 0).w));
}""")
# Red-black relaxation. A read outside the grid gives 0, the open air round the blast.
RELAX = program("""
layout(binding=0, r32f) uniform image3D p; layout(binding=1, r32f) readonly uniform image3D rhs;
uniform int colour; uniform float h2;
void main() {
    ivec3 c = ivec3(gl_GlobalInvocationID); const ivec2 e = ivec2(1, 0);
    if (((c.x + c.y + c.z) & 1) != colour) return;
    float s = imageLoad(p, c + e.xyy).x + imageLoad(p, c - e.xyy).x + imageLoad(p, c + e.yxy).x + imageLoad(p, c - e.yxy).x + imageLoad(p, c + e.yyx).x + imageLoad(p, c - e.yyx).x;
    imageStore(p, c, vec4((s - h2 * imageLoad(rhs, c).x) / 6.0));
}""")
RESTRICT = program("""
layout(binding=0, r32f) readonly uniform image3D p; layout(binding=1, r32f) readonly uniform image3D rhs;
layout(binding=2, r32f) writeonly uniform image3D less; layout(binding=3, r32f) writeonly uniform image3D zero;
uniform float h2;
void main() {
    ivec3 o = ivec3(gl_GlobalInvocationID); const ivec2 e = ivec2(1, 0); float sum = 0.0;
    for (int i = 0; i < 8; i++) {
        ivec3 c = o * 2 + ivec3(i & 1, (i >> 1) & 1, i >> 2);
        float s = imageLoad(p, c + e.xyy).x + imageLoad(p, c - e.xyy).x + imageLoad(p, c + e.yxy).x + imageLoad(p, c - e.yxy).x + imageLoad(p, c + e.yyx).x + imageLoad(p, c - e.yyx).x;
        sum += imageLoad(rhs, c).x - (s - 6.0 * imageLoad(p, c).x) / h2;
    }
    imageStore(less, o, vec4(sum / 8.0)); imageStore(zero, o, vec4(0.0));
}""")
PROLONG = program("""
layout(binding=0, r32f) uniform image3D p; layout(binding=0) uniform sampler3D coarse; uniform float cells;
void main() {
    ivec3 c = ivec3(gl_GlobalInvocationID);
    imageStore(p, c, vec4(imageLoad(p, c).x + texture(coarse, (vec3(c) + 0.5) / cells).x));
}""")
RELEASE = program("""
layout(binding=0, rgba16f) uniform image3D vel; layout(binding=1, r32f) readonly uniform image3D p;
void main() {
    ivec3 c = ivec3(gl_GlobalInvocationID); const ivec2 e = ivec2(1, 0);
    vec3 g = vec3(imageLoad(p, c + e.xyy).x - imageLoad(p, c - e.xyy).x, imageLoad(p, c + e.yxy).x - imageLoad(p, c - e.yxy).x,
                  imageLoad(p, c + e.yyx).x - imageLoad(p, c - e.yyx).x) / (2.0 * H);
    imageStore(vel, c, vec4(imageLoad(vel, c).xyz - g, 0.0));
}""")
OPTICS = f"""
float extinct(vec4 s) {{ return max(s.z, 0.0) * {args.dense} + clamp(s.y - 0.12, 0.0, 1.4) * 0.16; }}
"""
# One invocation walks one line of the grid from the lit side. The second exponential stands for light scattered many times.
LIGHT = program(OPTICS + """
layout(binding=0, r16f) writeonly uniform image3D lit; layout(binding=0) uniform sampler3D state; uniform int axis; uniform int from_high;
void main() {
    ivec2 a = ivec2(gl_GlobalInvocationID.xy); float deep = 0.0;
    for (int i = 0; i < N; i++) {
        int k = from_high == 1 ? N - 1 - i : i;
        ivec3 c = axis == 0 ? ivec3(k, a) : axis == 1 ? ivec3(a.x, k, a.y) : ivec3(a, k);
        float tau = extinct(texelFetch(state, c, 0)) * H;
        float d = deep + 0.5 * tau; deep += tau;
        imageStore(lit, c, vec4(0.66 * exp(-0.55 * d) + 0.34 * exp(-0.11 * d)));
    }
}""", "8, 8, 1")
VIEW = program(OPTICS + """
layout(binding=0, rgba16f) writeonly uniform image2D a; layout(binding=1, rgba16f) writeonly uniform image2D b; layout(binding=2, rgba16f) writeonly uniform image2D m;
layout(binding=0) uniform sampler3D state; layout(binding=1) uniform sampler3D vel; layout(binding=2) uniform sampler3D lit[6];
uniform int px;
void main() {
    ivec2 o = ivec2(gl_GlobalInvocationID.xy); vec2 uv = (vec2(o) + 0.5) / px; uv.y = 1.0 - uv.y;
    float see = 1.0, hot = 1.0, sum = 0.0, fire = 0.0; float l[6] = float[6](0.0, 0.0, 0.0, 0.0, 0.0, 0.0); vec2 mv = vec2(0.0);
    for (int i = 0; i < N; i++) {
        vec3 p = vec3(uv, (float(i) + 0.5) / N); vec4 s = texture(state, p);
        float tau = extinct(s) * H, w = see * (1.0 - exp(-tau));
        if (tau > 1e-5) {
            for (int j = 0; j < 6; j++) l[j] += w * texture(lit[j], p).x;
            mv += w * texture(vel, p).xy; sum += w; see *= exp(-tau);
        }
        float h = clamp(s.y, 0.0, 1.6);
        fire += hot * (1.0 - exp(-max(h - 0.1, 0.0) * H * 1.3)) * h * h * h; hot *= exp(-tau * 0.8 - h * H * 0.5);
    }
    sum = max(sum, 1e-4);
    imageStore(a, o, vec4(l[1] / sum, l[3] / sum, l[5] / sum, 1.0 - see));
    imageStore(b, o, vec4(l[0] / sum, l[2] / sum, l[4] / sum, fire));
    imageStore(m, o, vec4(mv.x / sum, -mv.y / sum, sum, 0.0));
}""", "8, 8, 1")


def swirls(n=96):
    """A tiling divergence-free noise, unit variance."""
    k = np.fft.fftfreq(n, 1 / n)
    kz, ky, kx = np.meshgrid(k, k, k, indexing="ij")
    r = np.sqrt(kx**2 + ky**2 + kz**2)
    band = np.where(r > 0, np.exp(-((r / 14) ** 2)) * np.maximum(r, 1) ** -1.9, 0) * (r >= 1)
    a, b, c = (np.fft.fftn(rng.standard_normal((n, n, n))) * band for _ in range(3))
    out = [np.fft.ifftn(1j * f).real for f in (ky * c - kz * b, kz * a - kx * c, kx * b - ky * a)]
    out = np.stack([*(f / f.std() for f in out), np.zeros((n, n, n))], -1).astype("f2")
    tex = gl.texture3d((n, n, n), 4, out.tobytes(), dtype="f2")
    tex.filter = (moderngl.LINEAR, moderngl.LINEAR)
    tex.repeat_x = tex.repeat_y = tex.repeat_z = True
    return tex


# The charge: a small tank, a few uneven lobes beside it, and streamers thrown well clear. Everything carries some of
# the plane's own speed, toward the right of the picture, so the cloud smears along the path instead of standing as a ball.
LOW = -0.06 * args.size    # the cloud climbs as it cools, so it starts under the middle
LEFT = -0.1 * args.size
DRIFT = np.array([args.drift, 0.0, 0.0])


def way(flat=1.0):
    d = rng.standard_normal(3) * [1.5, flat, 1.0]
    return d / np.linalg.norm(d)


bursts = [(0.0, (LEFT, LOW, 0.0), args.tank, tuple(DRIFT), args.fuel)]
for _ in range(args.lobes):
    d = way()
    bursts.append((rng.uniform(0.01, 0.22), tuple(d * rng.uniform(3.0, 7.5) + [LEFT, LOW, 0]), rng.uniform(0.7, 1.7),
                   tuple(d * rng.uniform(22, 50) + DRIFT), args.fuel * rng.uniform(0.5, 1.0)))
for _ in range(args.streamers):
    d = way(1.2)
    bursts.append((rng.uniform(0.0, 0.06), tuple(d * rng.uniform(3.0, 5.0) + [LEFT, LOW, 0]), rng.uniform(0.55, 0.85),
                   tuple(d * rng.uniform(70, 120) + DRIFT), args.fuel * rng.uniform(0.35, 0.6)))

noise = swirls()
vel, vel1, vel2, state, state1, state2, spin = (vol(N, 4) for _ in range(7))
levels = [(N >> i, vol(N >> i, 1, "f4"), vol(N >> i, 1, "f4")) for i in range(int(np.log2(N)) - 2) if (N >> i) >= 8]
lights = [vol(N, 1) for _ in range(6)]
PX = args.tile * 2
shots = [gl.texture((PX, PX), 4, dtype="f2") for _ in range(3)]
for tex in (vel, state, levels[0][1]):
    tex.write(b"\0" * (N**3 * tex.components * (4 if tex.dtype == "f4" else 2)))


def relax(level, times):
    n, p, rhs = levels[level]
    for _ in range(times):
        for colour in (0, 1):
            run(RELAX, n, [(p, True), (rhs, False)], colour=colour, h2=(args.size / n) ** 2)


def solve():
    for _ in range(2):
        for i in range(len(levels) - 1):
            relax(i, 3)
            n, p, rhs = levels[i]
            run(RESTRICT, n // 2, [(p, False), (rhs, False), (levels[i + 1][2], True), (levels[i + 1][1], True)], h2=(args.size / n) ** 2)
        relax(len(levels) - 1, 20)
        for i in range(len(levels) - 2, -1, -1):
            run(PROLONG, levels[i][0], [(levels[i][1], True)], [levels[i + 1][1]], cells=float(levels[i][0]))
            relax(i, 3)


times = args.life * (np.arange(FRAMES) / (FRAMES - 1)) ** args.early + 0.015
tiles = [[], [], []]
t, steps, began = 0.0, 0, time.time()
waiting = sorted(bursts)
for frame in range(FRAMES):
    while t < times[frame] - 1e-6:
        dt = min((1 / 200 if t < 0.35 else 1 / 120 if t < 1.0 else 1 / 70) * min(1, 160 / N), times[frame] - t)
        for name in ("vel", "state"):
            src, one, two = (vel, vel1, vel2) if name == "vel" else (state, state1, state2)
            run(CARRY, N, [(one, True)], [src, vel], dt=dt)
            run(CARRY, N, [(two, True)], [one, vel], dt=-dt)
            if name == "vel":
                vel3 = spin
                run(CORRECT, N, [(vel3, True)], [src, vel, one, two], dt=dt, damp=float(np.exp(-dt * 1.0)), smooth_=0.3)
            else:
                run(CORRECT, N, [(vel2, True)], [src, vel, one, two], dt=dt, damp=1.0, smooth_=0.0)
        # Rotate the buffers: the corrected fields become the live ones.
        vel, spin = spin, vel
        state, vel2 = vel2, state
        run(SPIN, N, [(spin, True)], [vel])
        due = []
        while waiting and waiting[0][0] <= t:
            due.append(waiting.pop(0))
        if due:
            REACT["ball"].value = [(*b[1], b[2]) for b in due] + [(0, 0, 0, 0)] * (16 - len(due))
            REACT["push"].value = [(*b[3], b[4]) for b in due] + [(0, 0, 0, 0)] * (16 - len(due))
        run(REACT, N, [(vel, True), (state, True)], [spin, noise], dt=dt, t=t, burn=args.burn, expand=args.expand, curl=args.curl,
            churn=args.churn, lift=args.lift, thin=args.thin, shift=(t * 0.21, t * 0.17, -t * 0.13), bursts=len(due))
        run(DIVERGE, N, [(levels[0][2], True)], [vel, state])
        solve()
        run(RELEASE, N, [(vel, True), (levels[0][1], False)])
        t += dt
        steps += 1
    for i in range(6):
        run(LIGHT, N, [(lights[i], True)], [state], groups=((N + 7) // 8, (N + 7) // 8, 1), axis=i // 2, from_high=i % 2)
    run(VIEW, PX, [(s, True) for s in shots], [state, vel, *lights], groups=((PX + 7) // 8, (PX + 7) // 8, 1), px=PX)
    for keep, s in zip(tiles, shots):
        keep.append(np.frombuffer(s.read(), "f2").reshape(PX, PX, 4).astype("f4"))
gl.finish()
took = time.time() - began


def halve(p, weight=None):
    q = lambda a: a.reshape(args.tile, 2, args.tile, 2, -1).mean((1, 3))
    return q(p) if weight is None else q(p * weight) / np.maximum(q(weight), 1e-4)


def sheet(parts):
    s = args.tile
    out = np.zeros((args.grid * s, args.grid * s, parts[0].shape[-1]), "f4")
    for i, p in enumerate(parts):
        out[i // args.grid * s:(i // args.grid + 1) * s, i % args.grid * s:(i % args.grid + 1) * s] = p
    return out


gaps = np.append(np.diff(times), times[-1] - times[-2])
A, B, M = [], [], []
for a, b, m, gap in zip(*tiles, gaps):
    w = a[..., 3:] + 1e-4
    A.append(np.concatenate([halve(a[..., :3], w), halve(a[..., 3:])], -1))
    B.append(np.concatenate([halve(b[..., :3], w), halve(b[..., 3:])], -1))
    M.append(halve(m[..., :2], w) * gap / args.size)
a, b, m = sheet(A), sheet(B), sheet(M)
byte = lambda v: (np.clip(v, 0, 1) * 255 + 0.5).astype("u1")
peak = float(np.percentile(b[..., 3][b[..., 3] > 0.01], 99.7))
reach = float(max(np.percentile(np.abs(m[a[..., 3] > 0.05]), 99.8), 1e-5))
b[..., 3] = np.sqrt(np.clip(b[..., 3] / peak, 0, 1))
base = os.path.join(args.out, args.name)
Image.fromarray(byte(a)).save(base + "_a.png")
Image.fromarray(byte(b)).save(base + "_b.png")
Image.fromarray(byte(np.concatenate([m / reach * 0.5 + 0.5, np.zeros_like(m[..., :1])], -1))).save(base + "_mv.png")
json.dump({"grid": args.grid, "size": args.size, "life": args.life, "early": args.early, "mv": reach}, open(base + ".json", "w"))

# A look at it without the game: sun from the upper right, a blue sky behind. Eight key frames in a row.
picks = [int(FRAMES * f) for f in (0.08, 0.17, 0.27, 0.36, 0.47, 0.6, 0.78, 0.97)]
a, b = (np.concatenate([p[i] for i in picks], 1) for p in (A, B))
fire = np.clip(b[..., 3:] / peak, 0, 1.4) * 5.0
ramp = np.concatenate([fire, fire**1.7 * 0.17, fire**2.8 * 0.006], -1)
light = (a[..., :1] * 0.5 + a[..., 1:2] * 0.8 + b[..., 2:3] * 0.25) * np.array([1.0, 0.9, 0.74]) * 2.6 \
    + (a[..., 1:2] * 1.4 + b[..., :1] + a[..., :1] + b[..., 1:2] * 0.4 + b[..., 2:3]) * 0.12 * np.array([0.55, 0.72, 1.0])
cover = np.clip(a[..., 3:], 0, 1)
img = light * 0.11 * cover + ramp + np.array([0.20, 0.36, 0.62]) * (1 - cover)
img = np.clip(img * (2.51 * img + 0.03) / (img * (2.43 * img + 0.59) + 0.14), 0, 1)
Image.fromarray(byte(img ** (1 / 2.2))).save(base + "_strip.png")
rim = max(float(p[[0, -1], :, 3].max()) for p in A), max(float(p[:, [0, -1], 3].max()) for p in A)
print(f"{args.name}: {steps} steps {took:.0f}s mv={reach:.4f} fire={peak:.2f} rim coverage={rim[0]:.2f}/{rim[1]:.2f}")

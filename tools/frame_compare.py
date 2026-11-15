# EkEkEi frame compare, adapted from runny's tools/frame_compare.py for the P0b manifest (reference/p0/manifest.json).
#
# usage: python3 -I tools/frame_compare.py --ticks DIR [ROUTE]
#            -> the EkEkEi capture ticks of the shots (of ROUTE, else all routes), comma-separated: an
#               EKEKEI_SHOT_TICKS value
#        python3 -I tools/frame_compare.py --script DIR ROUTE
#            -> the release plus inputLog[ROUTE] as an EKEKEI_INPUT_SCRIPT value
#        python3 -I tools/frame_compare.py DIR SHOTS [--route R] [--variant V] [--limits FILE]
#            -> per-shot mean abs diff (0-255 over R, G, B) of each reference frame against SHOTS/tick_<N>.png
#
# DIR holds manifest.json (the repo's reference/p0, or the reference asset's root); SHOTS holds the port's
# tick_<N>.png (EKEKEI_SHOT_DIR). A shot's reference PNG is DIR/<file>; when that is missing (the repo keeps variant b
# as frames-b/ and c-nonoise as frames-c/), the repo name is tried.
#
# Step numbering: EkEkEi step N = reference tick N (both count completed frames). A shot's capture tick is its
# state.tick, or for the splash shot prelude.tickOfRelease + state.splashUpdate (33 + 30 = 63). An inputLog event at
# main frame f is dispatched before frame f runs, and main frame f is step f + (prelude.tickAtMainSwitch + 1), i.e.
# f + 95, so W held f0-f59 is "95:keydown=W,155:keyup=W".
#
# --limits FILE is a JSON object keyed by shot name ("clicktoplay": 1.0, "W_f0059": 6.0, ...) plus an optional
# "mean"; a breach or a missing port PNG prints FAIL and exits 1. The reference is composited over black
# (rgb * alpha / 255; P0b frames are opaque, so this is a no-op) and the port PNG is read as opaque RGB.
# Python 3 + Pillow only (Pillow is needed only for the comparison).
import json
import os
import sys

REPO_FRAME_DIRS = {'frames/b/': 'frames-b/', 'frames/c-nonoise/': 'frames-c/'}
KEYS = ('W', 'A', 'S', 'D')


def load_manifest(directory):
    with open(os.path.join(directory, 'manifest.json'), encoding='utf-8') as f:
        return json.load(f)


def prelude(manifest, route):
    r = manifest.get('routes', {}).get(route, {})
    return r.get('prelude', manifest['prelude'])


def capture_tick(manifest, shot):
    state = shot['state']
    if 'tick' in state:
        return int(state['tick'])
    if 'splashUpdate' in state:
        return int(prelude(manifest, shot['route'])['tickOfRelease']) + int(state['splashUpdate'])
    raise SystemExit(f"shot {shot['name']}: no state.tick or state.splashUpdate")


def select_shots(manifest, route=None, variant=None):
    return [s for s in manifest['shots']
            if (route is None or s['route'] == route) and (variant is None or s['variant'] == variant)]


def ticks(directory, route=None):
    manifest = load_manifest(directory)
    if route is not None and route not in manifest.get('inputLog', {}):
        raise SystemExit(f'unknown route {route}')
    out = []
    for shot in select_shots(manifest, route):
        t = capture_tick(manifest, shot)
        if t not in out:
            out.append(t)
    return ','.join(str(t) for t in sorted(out))


def script(directory, route):
    manifest = load_manifest(directory)
    logs = manifest.get('inputLog', {})
    if route not in logs:
        raise SystemExit(f'unknown route {route}')
    p = prelude(manifest, route)
    base = int(p['tickAtMainSwitch']) + 1
    # The left release that leaves clicktoplay (the reference's mouseup before tick 33).
    out = [f"{int(p['tickOfRelease'])}:release"]
    for e in logs[route]:
        kind = e['type']
        key = str(e['key']).upper()
        if kind not in ('keydown', 'keyup'):
            raise SystemExit(f'unexpected inputLog type {kind}')
        if key not in KEYS:
            raise SystemExit(f'unexpected inputLog key {key}')
        out.append(f"{int(e['frame']) + base}:{kind}={key}")
    return ','.join(out)


def reference_path(directory, shot):
    path = os.path.join(directory, shot['file'])
    if os.path.exists(path):
        return path
    for asset_dir, repo_dir in REPO_FRAME_DIRS.items():
        if shot['file'].startswith(asset_dir):
            alt = os.path.join(directory, repo_dir + shot['file'][len(asset_dir):])
            if os.path.exists(alt):
                return alt
    return path


def shot_diff(ref_path, port_path):
    from PIL import Image
    ref = Image.open(ref_path).convert('RGBA')
    port = Image.open(port_path).convert('RGB')
    if ref.size != port.size:
        raise SystemExit(f'size mismatch: {ref_path} {ref.size} vs {port_path} {port.size}')
    total = 0.0
    for (r, g, b, a), (pr, pg, pb) in zip(ref.getdata(), port.getdata()):
        k = a / 255.0
        total += abs(r * k - pr) + abs(g * k - pg) + abs(b * k - pb)
    return total / (3 * ref.size[0] * ref.size[1])


def compare(directory, shots_dir, route, variant, limits_path):
    limits = {}
    if limits_path is not None:
        with open(limits_path, encoding='utf-8') as f:
            limits = json.load(f)
    manifest = load_manifest(directory)
    failed = False
    values = []
    for shot in select_shots(manifest, route, variant):
        name = shot['name']
        label = f"{name} [{shot['variant']}]"
        tick = capture_tick(manifest, shot)
        port = os.path.join(shots_dir, f'tick_{tick}.png')
        if not os.path.exists(port):
            print(f'{label} tick {tick}: FAIL missing {port}')
            failed = True
            continue
        ref = reference_path(directory, shot)
        if not os.path.exists(ref):
            print(f'{label} tick {tick}: FAIL missing reference {ref}')
            failed = True
            continue
        d = shot_diff(ref, port)
        values.append(d)
        line = f'{label} tick {tick}: {d:.2f}'
        if name in limits and d > float(limits[name]):
            line += f' FAIL (limit {float(limits[name]):.2f})'
            failed = True
        print(line)
    mean = sum(values) / len(values) if values else 0.0
    worst = max(values) if values else 0.0
    line = f'mean {mean:.2f}'
    if 'mean' in limits and mean > float(limits['mean']):
        line += f" FAIL (limit {float(limits['mean']):.2f})"
        failed = True
    print(line)
    print(f'max {worst:.2f}')
    print('FAIL' if failed else 'PASS')
    return 1 if failed else 0


USAGE = ('usage: frame_compare.py --ticks DIR [ROUTE] | --script DIR ROUTE | '
         'DIR SHOTS [--route R] [--variant V] [--limits FILE]')


def main(argv):
    if argv and argv[0] == '--ticks' and len(argv) in (2, 3):
        print(ticks(argv[1], argv[2] if len(argv) == 3 else None))
        return 0
    if argv and argv[0] == '--script' and len(argv) == 3:
        print(script(argv[1], argv[2]))
        return 0
    if len(argv) >= 2 and not argv[0].startswith('--'):
        options = {'--route': None, '--variant': None, '--limits': None}
        rest = argv[2:]
        if len(rest) % 2 != 0:
            print(USAGE, file=sys.stderr)
            return 2
        for i in range(0, len(rest), 2):
            if rest[i] not in options:
                print(USAGE, file=sys.stderr)
                return 2
            options[rest[i]] = rest[i + 1]
        return compare(argv[0], argv[1], options['--route'], options['--variant'], options['--limits'])
    print(USAGE, file=sys.stderr)
    return 2


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))

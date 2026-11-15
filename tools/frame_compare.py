# EkEkEi frame compare, adapted from runny's tools/frame_compare.py for the P0b manifest (reference/p0/manifest.json).
#
# usage: python3 -I tools/frame_compare.py --ticks DIR [ROUTE]
#            -> the EkEkEi capture ticks of the shots (of ROUTE, else all routes), comma-separated: an
#               EKEKEI_SHOT_TICKS value
#        python3 -I tools/frame_compare.py --script DIR ROUTE
#            -> the release plus inputLog[ROUTE] as an EKEKEI_INPUT_SCRIPT value
#        python3 -I tools/frame_compare.py DIR SHOTS [--route R] [--variant V] [--limits FILE]
#            -> per-shot mean abs diff (0-255 over R, G, B) of each reference frame against SHOTS/tick_<N>.png
#        python3 -I tools/frame_compare.py --targets DIR DUMPS [--route R] [--variant V]
#            -> for each shot with `targets` (P0b target dumps, variants b and c-nonoise), the port's render-target
#               dumps DUMPS/<TARGET>_tick_<N>.png (EKEKEI_DUMP_TARGETS) against DIR/<targets[TARGET]> for BASE, WARP,
#               ECHO and LEVEL, raw RGBA on all four channels, over the view window only: [256, 1056)^2 of the 1312^2
#               BASE/LEVEL, [128, 528)^2 of the 656^2 ECHO, all of the 400^2 WARP (the gutter can flake, P0b). Prints
#               per target the % of pixels with every channel within +-2/255 and the max channel error; a target
#               under 99 % (or a missing PNG, or a size mismatch) is FAIL and the exit code is 1. The tolerance and the
#               99 % are the P8a acceptance values and are not options.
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


# P8a target compare: the targets, and the [lo, hi) window compared on both axes (None = the whole image).
TARGET_WINDOWS = (
    ('BASE', (256, 1056)),
    ('WARP', None),
    ('ECHO', (128, 528)),
    ('LEVEL', (256, 1056)),
)
TARGET_TOLERANCE = 2      # per channel, in 8-bit steps (+-2/255)
TARGET_MIN_PERCENT = 99.0  # share of compared pixels within TARGET_TOLERANCE


def target_diff(ref_path, port_path, window):
    """(percent within TARGET_TOLERANCE, max channel error, compared pixels) over the window, raw RGBA."""
    from PIL import Image
    ref = Image.open(ref_path).convert('RGBA')
    port = Image.open(port_path).convert('RGBA')
    if ref.size != port.size:
        raise ValueError(f'size mismatch: {ref_path} {ref.size} vs {port_path} {port.size}')
    width, height = ref.size
    lo_x, hi_x = (0, width) if window is None else window
    lo_y, hi_y = (0, height) if window is None else window
    if hi_x > width or hi_y > height:
        raise ValueError(f'window {window} outside {ref_path} {ref.size}')
    rp = ref.load()
    pp = port.load()
    within = 0
    worst = 0
    compared = 0
    for y in range(lo_y, hi_y):
        for x in range(lo_x, hi_x):
            e = max(abs(a - b) for a, b in zip(rp[x, y], pp[x, y]))
            compared += 1
            if e <= TARGET_TOLERANCE:
                within += 1
            if e > worst:
                worst = e
    return 100.0 * within / compared, worst, compared


def compare_targets(directory, dumps_dir, route, variant):
    manifest = load_manifest(directory)
    failed = False
    shots = [s for s in select_shots(manifest, route, variant) if s.get('targets')]
    if not shots:
        print('FAIL no shots with targets selected')
        return 1
    for shot in shots:
        label = f"{shot['name']} [{shot['variant']}]"
        tick = capture_tick(manifest, shot)
        for target, window in TARGET_WINDOWS:
            name = f'{label} {target} tick {tick}'
            if target not in shot['targets']:
                print(f'{name}: FAIL no {target} in the shot\'s targets')
                failed = True
                continue
            ref = os.path.join(directory, shot['targets'][target])
            port = os.path.join(dumps_dir, f'{target}_tick_{tick}.png')
            if not os.path.exists(ref):
                print(f'{name}: FAIL missing reference {ref}')
                failed = True
                continue
            if not os.path.exists(port):
                print(f'{name}: FAIL missing {port}')
                failed = True
                continue
            try:
                percent, worst, compared = target_diff(ref, port, window)
            except ValueError as e:
                print(f'{name}: FAIL {e}')
                failed = True
                continue
            ok = percent >= TARGET_MIN_PERCENT
            failed |= not ok
            area = 'whole' if window is None else f'[{window[0]},{window[1]})^2'
            print(f'{name}: {percent:.3f}% within +-{TARGET_TOLERANCE}/255 over {area} ({compared} px), '
                  f'max error {worst}/255 {"PASS" if ok else "FAIL"}')
    print('FAIL' if failed else 'PASS')
    return 1 if failed else 0


USAGE = ('usage: frame_compare.py --ticks DIR [ROUTE] | --script DIR ROUTE | '
         'DIR SHOTS [--route R] [--variant V] [--limits FILE] | '
         '--targets DIR DUMPS [--route R] [--variant V]')


def main(argv):
    if argv and argv[0] == '--ticks' and len(argv) in (2, 3):
        print(ticks(argv[1], argv[2] if len(argv) == 3 else None))
        return 0
    if argv and argv[0] == '--script' and len(argv) == 3:
        print(script(argv[1], argv[2]))
        return 0
    if argv and argv[0] == '--targets' and len(argv) >= 3:
        options = {'--route': None, '--variant': None}
        rest = argv[3:]
        if len(rest) % 2 != 0:
            print(USAGE, file=sys.stderr)
            return 2
        for i in range(0, len(rest), 2):
            if rest[i] not in options:
                print(USAGE, file=sys.stderr)
                return 2
            options[rest[i]] = rest[i + 1]
        return compare_targets(argv[1], argv[2], options['--route'], options['--variant'])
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

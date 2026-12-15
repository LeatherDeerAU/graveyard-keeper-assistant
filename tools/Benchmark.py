#!/usr/bin/env python3
"""Measure CPU time and allocations on an exported catalog/snapshot using the .NET 10 host."""
import argparse
import importlib.util
import hashlib
import re
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parent.parent


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--dotnet', default='dotnet')
    parser.add_argument('--catalog', type=Path, required=True)
    parser.add_argument('--state', type=Path, required=True)
    parser.add_argument('--game-root', type=Path, required=True)
    parser.add_argument('--json', type=Path, help='Write local measurements for comparison')
    parser.add_argument('--baseline', type=Path, help='Compare the same inputs to a previous JSON run')
    args = parser.parse_args()
    digest = [hashlib.sha256(path.read_bytes()).hexdigest() for path in (args.catalog, args.state)]
    baseline = json.loads(args.baseline.read_text()) if args.baseline else None
    if baseline and baseline['inputs'] != digest:
        parser.error('Baseline needs identical catalog and state files')
    sys.dont_write_bytecode = True
    spec = importlib.util.spec_from_file_location('keeper_build', ROOT / 'scripts/macos/Build-macos.py')
    build = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(build)
    pure, _, _, _, _ = build.source_graph()
    env = dict(os.environ, DOTNET_CLI_HOME=str(ROOT / '.cache/dotnet-home'),
               DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1', DOTNET_CLI_TELEMETRY_OPTOUT='1')
    line = [line for line in subprocess.check_output([args.dotnet, '--list-sdks'], env=env, text=True).splitlines()
            if line.startswith('10.')][-1]
    version, location = line.split(' [', 1)
    sdk = Path(location.rstrip(']')) / version
    pack = sorted(path for path in (sdk.parent.parent / 'packs/Microsoft.NETCore.App.Ref').iterdir()
                  if path.name.startswith('10.'))[-1]
    newtonsoft = args.game_root / 'Graveyard Keeper.app/Contents/Resources/Data/Managed/Newtonsoft.Json.dll'
    if os.name == 'nt':
        newtonsoft = args.game_root / 'Graveyard Keeper_Data/Managed/Newtonsoft.Json.dll'
    references = list((pack / 'ref/net10.0').glob('*.dll')) + [newtonsoft]
    output = ROOT / 'builds'
    output.mkdir(exist_ok=True)
    target = output / 'Benchmark.dll'
    command = [args.dotnet, str(sdk / 'Roslyn/bincore/csc.dll'), '-nologo', '-nostdlib+', '-target:exe', '-out:' + str(target)]
    command += ['-r:' + str(path) for path in references]
    command += [str(ROOT / path) for path in pure + ['tools/Benchmark.cs']]
    subprocess.run(command, env=env, check=True)
    shutil.copy2(newtonsoft, output)
    target.with_suffix('.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'net10.0', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '10.0.0'}}}))
    text = subprocess.check_output([args.dotnet, str(target), str(args.catalog), str(args.state)], env=env, text=True)
    print(text, end="")
    metrics = {}
    for name, elapsed, allocated in re.findall(r"^(.+): ([0-9.]+) ms/op; (\d+) bytes/op$", text, re.M):
        metrics[name] = dict(ms=float(elapsed), bytes=int(allocated))
        if baseline and name in baseline["metrics"]:
            old = baseline["metrics"][name]
            print(f"{name} Δ {float(elapsed) - old['ms']:+.6f} ms/op, {int(allocated) - old['bytes']:+} bytes/op")
    if len(metrics) != 7:
        raise ValueError("Incomplete benchmark output")
    if args.json:
        args.json.write_text(json.dumps(dict(inputs=digest, metrics=metrics), indent=2) + "\n", encoding="utf-8")


if __name__ == '__main__':
    main()

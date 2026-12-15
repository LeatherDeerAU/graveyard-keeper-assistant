#!/usr/bin/env python3
"""Build for the installed Unity/Mono game. Publish the runtime only after checks pass."""
import argparse
import hashlib
import json
import os
import re
from pathlib import Path
import shutil
import subprocess
import uuid
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
def source_graph():
    manifest = (ROOT / 'Sources.props').read_bytes()
    graph = ET.fromstring(manifest)
    sources = lambda tag: [node.attrib['Include'] for node in graph.findall('./ItemGroup/' + tag)]
    suites = [(node.attrib['Include'], [part.strip() for part in (node.findtext('ExtraSource') or '').split(';') if part.strip()],
               node.findtext('EntryPoint'), node.findtext('UsesCatalog') == 'true',
               node.findtext('NeedsRuntime') == 'true')
              for node in graph.findall('./ItemGroup/KeeperTest')]
    return sources('CoreSource'), sources('RuntimeSource'), sources('HostSource'), suites, manifest


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--game-root', default=os.environ.get('KEEPER_GAME_ROOT',
        str(Path.home() / 'Library/Application Support/Steam/steamapps/common/Graveyard Keeper')))
    parser.add_argument('--dotnet', default='dotnet', help='Path to a .NET 10 SDK executable')
    parser.add_argument('--check-only', action='store_true', help='Build without updating installed files')
    parser.add_argument('--loader', action='store_true', help='Install the stable loader; close the game first')
    parser.add_argument('--test', action='store_true', help='Run all isolated suites before publishing')
    parser.add_argument('--catalog', type=Path, help='Use a recipes.json exported by the QA sandbox for --test')
    parser.add_argument('--ui-review', action='store_true', help='Include the isolated in-game A/B review (Fn+F10)')
    parser.add_argument('--output', type=Path, help='Private build directory for --check-only')
    args = parser.parse_args()
    if args.output and not args.check_only:
        parser.error('--output requires --check-only')
    if args.catalog and (not args.test or not args.catalog.is_file()):
        parser.error('--catalog requires --test and an existing recipes.json')
    pure, extra_runtime, host, suites, manifest = source_graph()
    runtime_sources = pure + extra_runtime
    if args.ui_review:
        graph = ET.fromstring(manifest)
        runtime_sources += [node.attrib['Include'] for node in graph.findall('./ItemGroup/UiReviewSource')]
    game = Path(args.game_root).expanduser().resolve()
    plugin = game / 'BepInEx/plugins/KeeperAssistant/KeeperLoader.dll'
    loader_manifest = plugin.with_name(plugin.name + '.manifest.json')
    if not args.check_only and any((game / 'BepInEx/plugins').rglob('KeeperAssistant.dll')):
        parser.error('Move the release plugin out of plugins before installing a development build.')
    if not args.check_only and args.loader:
        game_process = subprocess.run(['pgrep', '-f', re.escape(str(game / 'Graveyard Keeper.app/Contents/MacOS')) + '/'], stdout=subprocess.PIPE, text=True)
        if game_process.returncode == 0:
            parser.error('Close the game before installing KeeperLoader (--loader).')
        if game_process.returncode != 1:
            parser.error('Could not verify that the game is closed; nothing installed.')
    if not args.check_only and not args.loader:
        try:
            installed_loader = json.loads(loader_manifest.read_text(encoding='utf-8-sig'))
            compatible = installed_loader['markerVersion'] == 1 and installed_loader['sha256'] == hashlib.sha256(plugin.read_bytes()).hexdigest()
        except (OSError, ValueError, KeyError):
            compatible = False
        if not compatible:
            parser.error('Close the game and run with --loader to install the SHA-256 loader first.')
    managed = game / 'Graveyard Keeper.app/Contents/Resources/Data/Managed'
    bepinex = game / 'BepInEx/core/BepInEx.dll'
    if not (managed / 'Assembly-CSharp.dll').is_file() or not bepinex.is_file():
        parser.error('Install the game and BepInEx 5 for macOS, or specify --game-root.')
    env = dict(os.environ, DOTNET_CLI_HOME=str(ROOT / '.cache/dotnet-home'),
               DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1', DOTNET_CLI_TELEMETRY_OPTOUT='1')
    sdk_lines = subprocess.check_output([args.dotnet, '--list-sdks'], text=True, env=env).splitlines()
    sdks = [line for line in sdk_lines if line.startswith('10.')]
    if not sdks:
        parser.error('A .NET 10 SDK is required; use --dotnet to select its executable.')
    version, location = sdks[-1].split(' [', 1)
    sdk = Path(location.rstrip(']')) / version
    csc = sdk / 'Roslyn/bincore/csc.dll'
    output = args.output or ROOT / 'builds'
    output.mkdir(exist_ok=True)

    def compile_to(destination, sources, references, kind='library', entry=None, review=False):
        command = [args.dotnet, str(csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:5',
                   '-target:' + kind, '-out:' + str(destination)]
        if entry:
            command.append('-main:' + entry)
        if review:
            command.append('-define:KEEPER_UI_REVIEW')
        command += ['-r:' + str(path) for path in references]
        command += [str(ROOT / path) for path in sources]
        subprocess.run(command, check=True, env=env)

    references = [managed / name for name in ['mscorlib.dll', 'System.dll', 'System.Core.dll', 'System.IO.Compression.dll',
        'netstandard.dll', 'Assembly-CSharp.dll', 'Assembly-CSharp-firstpass.dll', 'Newtonsoft.Json.dll',
        'UnityEngine.dll', 'UnityEngine.CoreModule.dll', 'UnityEngine.IMGUIModule.dll',
        'UnityEngine.InputLegacyModule.dll', 'UnityEngine.TextRenderingModule.dll']] + [bepinex, game / 'BepInEx/core/0Harmony.dll']
    revision = 'KeeperRuntime_' + uuid.uuid4().hex + '.dll'
    runtime = output / revision
    # Detect source edits during a build rather than publishing stale code.
    checked_sources = runtime_sources + (host if args.loader else [])
    fingerprint = [manifest] + [path.read_bytes() for path in (ROOT / name for name in checked_sources)]
    compile_to(runtime, runtime_sources, references, review=args.ui_review)
    if args.loader:
        compile_to(output / 'KeeperLoader.dll', host, references)
    if args.test:
        pack_root = sdk.parent.parent / 'packs/Microsoft.NETCore.App.Ref'
        packs = sorted(path for path in pack_root.iterdir() if path.name.startswith('10.'))
        test_refs = list((packs[-1] / 'ref/net10.0').glob('*.dll')) + [managed / 'Newtonsoft.Json.dll']
        shutil.copy2(managed / 'Newtonsoft.Json.dll', output)
        for suite, extra, entry, uses_catalog, needs_runtime in suites:
            target = output / (suite + '.dll')
            compile_to(target, pure + extra + ['tests/' + suite + '.cs'], test_refs, 'exe', entry)
            target.with_suffix('.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
                'tfm': 'net10.0', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '10.0.0'}}}))
            command = [args.dotnet, str(target)]
            catalog = args.catalog or game / 'BepInEx/KeeperAssistant/recipes.json'
            if uses_catalog and catalog.is_file():
                command.append(str(catalog))
            if needs_runtime:
                command.append(str(runtime))
            result = subprocess.run(command, env=env, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
            (output / (suite + '-results.txt')).write_text(result.stdout)
            print(suite + ': ' + result.stdout.splitlines()[-1], flush=True)
            if result.returncode:
                print(result.stdout)
                raise SystemExit(result.returncode)
    if fingerprint != [(ROOT / 'Sources.props').read_bytes()] + [path.read_bytes() for path in (ROOT / name for name in checked_sources)]:
        raise SystemExit('Sources changed during the build; run it again. Nothing published.')
    if args.check_only:
        print('Compiled without installing: ' + str(runtime))
        return
    if args.loader:
        plugin.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(output / 'KeeperLoader.dll', plugin)
        loader_manifest.write_text(json.dumps({'markerVersion': 1, 'sha256': hashlib.sha256(plugin.read_bytes()).hexdigest()}), encoding='utf-8')
    assistant = game / 'BepInEx/KeeperAssistant'
    installed = assistant / 'runtime'
    installed.mkdir(parents=True, exist_ok=True)
    shutil.copy2(runtime, installed / revision)
    runtime_hash = hashlib.sha256(runtime.read_bytes()).hexdigest()
    if hashlib.sha256((installed / revision).read_bytes()).hexdigest() != runtime_hash:
        raise SystemExit('Installed runtime SHA-256 mismatch; current.txt was not changed.')
    marker = assistant / ('current.' + uuid.uuid4().hex + '.tmp')
    marker.write_text(revision + ' ' + runtime_hash, encoding='ascii')
    os.replace(marker, assistant / 'current.txt')
    print('Published ' + revision + '. Active game reloads when Unity runs its next frames.')


if __name__ == '__main__':
    main()

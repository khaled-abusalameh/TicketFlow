"""Reproduce the resolved application/tool inventory; license declarations are not legal approval."""
import argparse
import hashlib
import json
import re
import xml.etree.ElementTree as ET
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument('--nuget-cache', type=Path, required=True)
parser.add_argument('--output', type=Path, required=True)
args = parser.parse_args()
root = Path(__file__).resolve().parents[2]
packages = {}
for project in [*root.glob('src/*/packages.lock.json'), *root.glob('tests/*/packages.lock.json'),
                *root.glob('tools/*/packages.lock.json'), *root.glob('benchmarks/*/packages.lock.json')]:
    for framework, entries in json.loads(project.read_text(encoding='utf-8-sig'))['dependencies'].items():
        for name, item in entries.items():
            if item['type'] == 'Project':
                continue
            version = item['resolved']
            key = (name.lower(), version)
            if key not in packages:
                folder = args.nuget_cache / name.lower() / version.lower()
                spec = folder / (name.lower() + '.nuspec')
                license_info = {'type': 'undeclared', 'value': None}
                if spec.exists():
                    metadata = ET.parse(spec).getroot().find('{*}metadata')
                    license_node = metadata.find('{*}license')
                    legacy = metadata.find('{*}licenseUrl')
                    if license_node is not None:
                        license_info = {'type': license_node.get('type'), 'value': license_node.text}
                        if license_info['type'] == 'file':
                            text = folder / license_node.text
                            license_info['filePresent'] = text.is_file()
                            if text.is_file():
                                license_info['sha256'] = hashlib.sha256(text.read_bytes()).hexdigest()
                    elif legacy is not None:
                        license_info = {'type': 'legacy-url', 'value': legacy.text}
                packages[key] = {'name': name, 'version': version, 'contentHash': item.get('contentHash'),
                                 'license': license_info, 'references': []}
            packages[key]['references'].append({'project': str(project.parent.relative_to(root)).replace('\\', '/'),
                                                'framework': framework, 'kind': item['type']})

lock = json.loads((root / 'web/package-lock.json').read_text())
npm = []
for location, item in lock['packages'].items():
    if not location or 'version' not in item:
        continue
    name = item.get('name', location.rsplit('node_modules/', 1)[-1])
    declaration = item.get('license')
    source = 'lockfile'
    manifest = root / 'web' / location / 'package.json'
    if declaration is None:
        source = 'installed manifest' if manifest.exists() else 'undeclared'
        if manifest.exists():
            declaration = json.loads(manifest.read_text(encoding='utf-8-sig')).get('license')
    npm.append({'name': name, 'version': item['version'], 'location': location,
                'devOnly': item.get('dev', False), 'optional': item.get('optional', False),
                'integrity': item.get('integrity'), 'license': declaration, 'licenseSource': source})

pins = []
for relative in ['Dockerfile', 'web/Dockerfile', 'deploy/Dockerfile.proxy', 'compose.yaml']:
    path = root / relative
    if path.exists():
        for number, line in enumerate(path.read_text().splitlines(), 1):
            for image in re.findall(r'[\w./:-]+@sha256:[a-f0-9]{64}', line):
                pins.append({'source': relative, 'line': number, 'image': image})
actions = []
for path in sorted((root / '.github/workflows').glob('*.yml')):
    for action in re.findall(r'uses:\s*([^\s#]+)', path.read_text()):
        actions.append({'workflow': path.name, 'action': action})
python = [dict(zip(['name', 'version'], line.split('=='))) for line in
          (root / 'scripts/requirements-pdf.txt').read_text().splitlines() if '==' in line]
report = {'scope': 'Resolved lockfiles, including development/test/tools and optional platform packages; not only installed production code',
          'nuget': sorted(packages.values(), key=lambda p: (p['name'].lower(), p['version'])),
          'npm': npm, 'pythonVerification': python, 'imagePins': pins, 'githubActions': actions,
          'dotnetTools': json.loads((root / '.config/dotnet-tools.json').read_text())}
args.output.parent.mkdir(parents=True, exist_ok=True)
args.output.write_text(json.dumps(report, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')
print(f'{len(packages)} unique NuGet package/versions; {len(npm)} npm lockfile entries; {len(pins)} image pin references')
print('NuGet declarations requiring file/legacy/missing review:', sum(p['license']['type'] != 'expression' for p in packages.values()))
print('npm missing license declarations:', sum(not p['license'] for p in npm))

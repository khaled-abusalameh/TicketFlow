"""Keep all scanner findings, including unfixed and lower severities, without deduplication claims."""
import argparse
import csv
import hashlib
import json
from collections import Counter
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument('reports', type=Path)
parser.add_argument('output', type=Path)
args = parser.parse_args()
args.output.mkdir(parents=True, exist_ok=True)
rows, images = [], []
for path in sorted((args.reports / 'images').glob('*.json')):
    report = json.loads(path.read_text())
    findings = []
    for result in report.get('Results', []):
        for vulnerability in result.get('Vulnerabilities') or []:
            findings.append(vulnerability)
            rows.append(dict(image=report['ArtifactName'], target=result['Target'],
                             **{key: vulnerability.get(key, '') for key in (
                                 'VulnerabilityID', 'PkgName', 'InstalledVersion', 'FixedVersion',
                                 'Severity', 'Status', 'PrimaryURL')}))
    images.append(dict(image=report['ArtifactName'], imageId=report.get('Metadata', {}).get('ImageID'),
                       report=path.name, reportSha256=hashlib.sha256(path.read_bytes()).hexdigest(),
                       findings=len(findings), severity=dict(Counter(v['Severity'] for v in findings)),
                       withFixedVersion=sum(bool(v.get('FixedVersion')) for v in findings)))
if not images:
    raise SystemExit('No reports found; refusing an empty successful inventory')
(args.output / 'image-summary.json').write_text(json.dumps(images, indent=2) + '\n')
with (args.output / 'image-findings.csv').open('w', newline='', encoding='utf-8') as output:
    writer = csv.DictWriter(output, fieldnames=['image', 'target', 'VulnerabilityID', 'PkgName',
                                               'InstalledVersion', 'FixedVersion', 'Severity', 'Status', 'PrimaryURL'])
    writer.writeheader()
    writer.writerows(rows)
print(f'{len(images)} images; {len(rows)} package/advisory occurrences (not distinct CVEs)')

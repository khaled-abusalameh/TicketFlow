"""Query OSV for every pinned PDF verification dependency; retain request and response."""
import argparse
import json
import urllib.request
from datetime import datetime, timezone
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument('--output', type=Path, required=True)
args = parser.parse_args()
root = Path(__file__).resolve().parents[2]
queries = [{'package': {'ecosystem': 'PyPI', 'name': name}, 'version': version}
           for name, version in (line.split('==') for line in (root / 'scripts/requirements-pdf.txt').read_text().splitlines() if '==' in line)]
request = urllib.request.Request('https://api.osv.dev/v1/querybatch', json.dumps({'queries': queries}).encode(),
                                 {'Content-Type': 'application/json'})
with urllib.request.urlopen(request, timeout=60) as response:
    result = json.load(response)
assert len(result['results']) == len(queries), 'Incomplete advisory response'
output = {'checkedAtUtc': datetime.now(timezone.utc).isoformat(), 'source': request.full_url,
          'queries': queries, 'response': result}
args.output.parent.mkdir(parents=True, exist_ok=True)
args.output.write_text(json.dumps(output, indent=2) + '\n')
count = sum(len(item.get('vulns', [])) for item in result['results'])
print(f'{count} advisory IDs across {len(queries)} pinned packages (aliases may overlap)')
raise SystemExit(1 if count else 0)

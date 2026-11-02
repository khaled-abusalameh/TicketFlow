import { execFileSync, spawnSync } from 'node:child_process';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { resolve } from 'node:path';
const root = fileURLToPath(new URL('../', import.meta.url));
const artifact = resolve(root, 'artifacts/api-contract');
mkdirSync(artifact, { recursive: true });
const specification = 'docs/api/openapi.v1.json';
const current = resolve(root, specification);
const executable = process.env.OASDIFF || 'oasdiff';
function compare(base, revision) {
  const result = spawnSync(executable, ['breaking', base, revision, '--fail-on', 'WARN', '--format', 'json', '--allow-external-refs=false'], { cwd: root, encoding: 'utf8' });
  if (result.error) throw result.error;
  if (result.stderr.trim()) throw new Error(result.stderr);
  return result;
}
if (process.argv.includes('--self-test')) {
  if (compare(current, current).status !== 0) throw new Error('Identical contracts failed.');
  const mutations = [
    ['removed-operation', spec => { delete spec.paths['/api/v1/events'].get; }],
    ['new-required-header', spec => { spec.paths['/api/v1/events'].get.parameters.push({ name: 'X-New-Required', in: 'header', required: true, schema: { type: 'string' } }); }],
    ['changed-response-type', spec => { spec.components.schemas.EventDetails.properties.title.type = 'integer'; }],
  ];
  for (const [name, mutate] of mutations) {
    const spec = JSON.parse(readFileSync(current, 'utf8'));
    mutate(spec);
    const file = resolve(artifact, name + '.json');
    writeFileSync(file, JSON.stringify(spec));
    const result = compare(current, file);
    const findings = JSON.parse(result.stdout);
    if (result.status !== 1 || !Array.isArray(findings) || findings.length === 0) throw new Error('Breaking mutation escaped detection: ' + name);
    console.log(name + ': rejected (' + findings.map(finding => finding.id).join(', ') + ')');
  }
} else {
  let base = process.env.CONTRACT_BASE;
  if (base && /^0{40}$/.test(base)) {
    const defaultBranch = process.env.CONTRACT_DEFAULT_BRANCH;
    if (!defaultBranch) throw new Error('New-branch pushes require CONTRACT_DEFAULT_BRANCH.');
    base = execFileSync('git', ['merge-base', 'HEAD', 'refs/remotes/origin/' + defaultBranch], { cwd: root, encoding: 'utf8' }).trim();
    console.log('New branch: comparing with the default-branch merge base ' + base + '.');
  }
  if (!base || !/^[a-f0-9]{40}$/i.test(base) || /^0+$/.test(base)) throw new Error('CONTRACT_BASE must be an existing commit SHA (PR base or push before).');
  execFileSync('git', ['cat-file', '-e', base + '^{commit}'], { cwd: root });
  const existing = execFileSync('git', ['ls-tree', '--name-only', base, '--', specification], { cwd: root, encoding: 'utf8' });
  if (!existing.trim()) {
    console.log('Initial v1 contract: base commit predates the first specification. Mutation self-tests still run in CI.');
  } else {
    const file = resolve(artifact, 'base.json');
    writeFileSync(file, execFileSync('git', ['show', base + ':' + specification], { cwd: root }));
    const result = compare(file, current);
    console.log(result.stdout);
    if (result.status !== 0) process.exit(result.status || 1);
    console.log('No breaking v1 change against ' + base + '.');
  }
}

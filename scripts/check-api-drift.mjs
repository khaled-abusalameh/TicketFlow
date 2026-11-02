import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
const root = fileURLToPath(new URL('../', import.meta.url));
const paths = ['docs/api/openapi.v1.json', 'web/src/app/generated'];
// Include untracked new files as well as modifications/deletions.
const changes = execFileSync('git', ['status', '--porcelain', '--', ...paths], { cwd: root, encoding: 'utf8' });
if (changes.trim()) {
  console.error('API contract/client drift. Regenerate, review and commit these files:\n' + changes);
  process.exit(1);
}
console.log('OpenAPI and generated Angular client match the committed files.');

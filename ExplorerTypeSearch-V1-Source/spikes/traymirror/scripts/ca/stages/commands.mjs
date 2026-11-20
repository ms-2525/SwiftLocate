// The project's own tools: lint, type check and the tests of what changed, as named in ca-gate.json.
// `{files}` becomes the changed source files and `{tests}` the changed or sibling test files; a command whose
// placeholder has nothing to fill is skipped. Each command's failure is a gate failure.
import { execSync } from 'node:child_process';
import { existsSync } from 'node:fs';
import { testCandidates } from './tests-beside.mjs';

export const name = 'commands';

const quote = (path) => (/[\s"'()&]/.test(path) ? `"${path}"` : path);

export function testsFor(config, files) {
  const tests = new Set(files.filter((p) => config.isTest(p) && existsSync(p)));
  for (const path of files.filter(config.isProduction)) for (const t of testCandidates(path)) if (existsSync(t)) tests.add(t);
  return [...tests];
}

export function run({ config, change }, list = config.commands ?? []) {
  const files = change.files.filter((p) => config.isSource(p) && existsSync(p));
  const tests = testsFor(config, change.files);
  const failures = [];
  for (const command of list) {
    let line = command.run;
    if (line.includes('{files}')) { if (!files.length) continue; line = line.replace('{files}', files.map(quote).join(' ')); }
    if (line.includes('{tests}')) { if (!tests.length) continue; line = line.replace('{tests}', tests.map(quote).join(' ')); }
    try {
      execSync(line, { stdio: 'pipe', encoding: 'utf8', maxBuffer: 64 * 1024 * 1024, timeout: (command.minutes ?? 10) * 60_000 });
    } catch (error) {
      const output = `${error.stdout ?? ''}${error.stderr ?? ''}`.trim().split('\n').slice(-25).join('\n');
      failures.push(`${command.name ?? line} failed:\n${output}`);
    }
  }
  return failures;
}

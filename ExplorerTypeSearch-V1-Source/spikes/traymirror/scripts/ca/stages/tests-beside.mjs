// Tests beside the code: every changed file in a path that holds rules or logic (`testRequired` globs, default
// the pure layers) has its own test file next to it, so a rule never ships without its literal worked examples.
import { existsSync } from 'node:fs';
import { basename, dirname, extname, posix } from 'node:path';
import { matcher } from '../lib.mjs';

export const name = 'tests-beside';

export function testCandidates(path) {
  const dir = dirname(path);
  const ext = extname(path);
  const stem = basename(path, ext);
  const exts = ext === '.tsx' ? ['.tsx', '.ts'] : ext === '.jsx' ? ['.jsx', '.js'] : [ext];
  const names = exts.flatMap((e) => [`${stem}.test${e}`, `${stem}.spec${e}`, `${stem}_test${e}`, `test_${stem}${e}`]);
  return names.flatMap((n) => [posix.join(dir, n), posix.join(dir, '__tests__', n), posix.join(dir, 'tests', n)]);
}

export function run({ config, change }) {
  const pureRoots = (config.layers ?? []).filter((l) => l.pure).flatMap((l) => [].concat(l.root).map((r) => `${r.replace(/\/$/, '')}/**`));
  const required = matcher(config.testRequired ?? pureRoots);
  const failures = [];
  for (const path of change.files.filter((p) => config.isProduction(p) && required(p) && existsSync(p))) {
    if (!testCandidates(path).some(existsSync)) {
      failures.push(`${path} has no test beside it (${basename(testCandidates(path)[0])}); add the worked examples as literal tests.`);
    }
  }
  return failures;
}

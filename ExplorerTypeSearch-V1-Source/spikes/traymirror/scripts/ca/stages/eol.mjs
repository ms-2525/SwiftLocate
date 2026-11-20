// Line endings and whitespace: a file whose whole change is whitespace or line endings is churn that buries the
// real fix; a file whose line-ending style flipped (CRLF <-> LF) was rewritten by a tool and must be put back.
import { baseText, readText, tryGit } from '../lib.mjs';

export const name = 'eol';

const style = (text) => {
  const crlf = (text.match(/\r\n/g) ?? []).length;
  const lf = (text.match(/\n/g) ?? []).length - crlf;
  if (crlf + lf === 0) return 'none';
  return crlf > lf ? 'crlf' : 'lf';
};

export function run({ config, change }) {
  const failures = [];
  for (const path of change.files) {
    if (config.isIgnored(path)) continue;
    const before = baseText(change, path);
    if (!before) continue; // a new file has no style to keep
    const diff = change.staged ? ['diff', '--cached'] : ['diff', change.base];
    const real = tryGit([...diff, '--quiet', '--', path]) === null;
    const content = tryGit([...diff, '-w', '--ignore-cr-at-eol', '--quiet', '--', path]) === null;
    if (real && !content) failures.push(`${path}: only whitespace or line endings changed; put the file back.`);
    const was = style(before);
    const now = style(readText(path));
    if (was !== 'none' && now !== 'none' && was !== now) failures.push(`${path}: line endings changed from ${was} to ${now}; keep the file's own style.`);
  }
  return failures;
}

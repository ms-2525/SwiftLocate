// Hygiene on the lines this slice adds: no leftover [DEBUG-ca] logs, no placeholder stubs in production code,
// and no float-style money handling in the money paths (money is exact: integer paise or a decimal type).
import { fileDiff, matcher } from '../lib.mjs';

export const name = 'hygiene';

const PLACEHOLDER = /\b(TODO|FIXME|XXX)\b|[Nn]ot implemented/; // capitals only: `const todo` in a to-do feature is fine

export function run({ config, change }) {
  const failures = [];
  const money = config.money ?? {};
  const isMoney = matcher(money.paths ?? []);
  const forbidden = (money.forbid ?? ['parseFloat(', '.toFixed(']).filter(Boolean);
  for (const path of change.files) {
    if (config.isIgnored(path) || path.endsWith('ca-gate.json')) continue;
    const { added } = fileDiff(change, path);
    added.forEach((line) => {
      if (line.includes('[DEBUG-ca]')) failures.push(`${path}: remove the [DEBUG-ca] log: ${line.trim()}`);
    });
    if (!config.isProduction(path)) continue;
    added.forEach((line) => {
      if (PLACEHOLDER.test(line)) failures.push(`${path}: a placeholder ships as unfinished work; finish it or name it in the hand-over: ${line.trim()}`);
      if (isMoney(path)) {
        for (const pattern of forbidden) {
          if (line.includes(pattern)) failures.push(`${path}: \`${pattern}\` in a money path; use the project's exact money helper: ${line.trim()}`);
        }
      }
    });
  }
  return failures;
}

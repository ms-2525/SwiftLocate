// Shrink-only lists: every exception or baseline file named in ca-gate.json may lose entries, never gain them,
// unless this same change records the exception for a reviewer to see (`EXCEPTION: <file> — <why> — <who decided>`
// in the state file). An agent never quietly widens a list to make its own change pass.
import { existsSync } from 'node:fs';
import { baseText, fileDiff, readText } from '../lib.mjs';

export const name = 'baselines';

function count(text, path) {
  if (!text.trim()) return 0;
  if (path.endsWith('.json')) {
    const walk = (value) => Array.isArray(value) ? value.reduce((n, v) => n + walk(v), 0)
      : value && typeof value === 'object' ? Object.values(value).reduce((n, v) => n + walk(v), 0) : 1;
    try { return walk(JSON.parse(text)); } catch { return text.split('\n').filter((l) => l.trim()).length; }
  }
  return text.split('\n').filter((line) => line.trim() && !line.trim().startsWith('#')).length;
}

export function run({ config, change }) {
  const failures = [];
  const stateFile = config.stateFile ?? 'CURRENT_STATE.md';
  const recorded = existsSync(stateFile) ? fileDiff(change, stateFile).added.filter((line) => /EXCEPTION:/.test(line)) : [];
  const baselines = [...(config.baselines ?? []), (config.duplication ?? {}).baseline ?? 'ca-baselines/duplication.json'];
  for (const path of [...new Set(baselines)]) {
    if (!change.files.includes(path)) continue;
    const before = count(baseText(change, path), path);
    const now = count(readText(path), path);
    if (now <= before) continue;
    if (recorded.some((line) => line.includes(path))) continue;
    failures.push(`${path} grew from ${before} to ${now} entries. Fix the code instead, or have the owner or manager decide and record \`EXCEPTION: ${path} — <why> — <who decided>\` in ${stateFile}.`);
  }
  return failures;
}

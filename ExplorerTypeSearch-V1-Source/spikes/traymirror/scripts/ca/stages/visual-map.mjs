// Visual maps: when a watched file changes (a database schema, a route list), the owner's map of it changes too,
// so the diagram the owner reviews never drifts from the code. ca-gate.json: "visualMaps": [{ "when": [], "update": [] }]
import { matcher } from '../lib.mjs';

export const name = 'visual-map';

export function run({ config, change }) {
  const failures = [];
  for (const map of config.visualMaps ?? []) {
    const watched = matcher(map.when);
    const touched = change.files.filter(watched);
    if (!touched.length) continue;
    if (!map.update.some((path) => change.files.includes(path))) {
      failures.push(`${touched.join(', ')} changed but ${map.update.join(' / ')} did not${map.command ? `; run \`${map.command}\`` : ''}.`);
    }
  }
  return failures;
}

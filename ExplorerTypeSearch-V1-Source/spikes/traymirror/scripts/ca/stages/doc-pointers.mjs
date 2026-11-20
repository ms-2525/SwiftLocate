// Doc pointers: notes, tickets and hand-overs name a file and a function, never a line number (`file.ts:123`).
// Line numbers go stale with the next edit and send the next reader to the wrong place.
import { fileDiff } from '../lib.mjs';

export const name = 'doc-pointers';

const POINTER = /[\w@./-]+\.(?:ts|tsx|js|jsx|mjs|cjs|py|cs|go|rs|java|kt|swift|rb|php|prisma|sql|json|ya?ml|css|scss|html|vue|svelte):\d+/g;

export function run({ config, change }) {
  const failures = [];
  for (const path of change.files.filter((p) => config.isDoc(p) && !config.isIgnored(p))) {
    for (const line of fileDiff(change, path).added) {
      const hits = line.match(POINTER);
      if (hits) failures.push(`${path}: ${hits.join(', ')} — name the file and the function instead of a line number.`);
    }
  }
  return failures;
}

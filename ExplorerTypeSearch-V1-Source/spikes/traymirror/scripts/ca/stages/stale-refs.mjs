// Close what you finish: when a change deletes or renames a function, type or file, no document may still name it.
// A stale sentence in a ledger or ticket is the next agent's wrong instruction.
import { baseText, fileDiff, readText } from '../lib.mjs';

export const name = 'stale-refs';

const DECLARATION = /\b(?:function|class|interface|type|enum|const|let|var|def|struct|record)\s+([A-Za-z_][A-Za-z0-9_]{3,})/g;

export function run({ config, change, files }) {
  const removed = new Set();
  for (const path of change.files.filter((p) => config.isSource(p) && !config.isIgnored(p))) {
    for (const line of fileDiff(change, path).removed) for (const m of line.matchAll(DECLARATION)) removed.add(m[1]);
  }
  for (const path of change.deleted) if (config.isSource(path)) for (const m of baseText(change, path).matchAll(DECLARATION)) removed.add(m[1]);
  const sources = files.filter((p) => config.isSource(p));
  const sourceText = sources.map(readText).join('\n');
  const gone = [...removed].filter((id) => !new RegExp(`\\b${id}\\b`).test(sourceText));
  const goneFiles = [...change.deleted, ...change.renamed.map((r) => r.from)].filter((p) => config.isSource(p));
  if (!gone.length && !goneFiles.length) return [];
  const failures = [];
  for (const doc of files.filter((p) => config.isDoc(p))) {
    const text = readText(doc);
    for (const id of gone) if (new RegExp(`\\b${id}\\b`).test(text)) failures.push(`${doc} still names \`${id}\`, which this change removed; update the sentence.`);
    for (const path of goneFiles) if (text.includes(path)) failures.push(`${doc} still names ${path}, which this change deleted or moved; update the path.`);
  }
  return failures;
}

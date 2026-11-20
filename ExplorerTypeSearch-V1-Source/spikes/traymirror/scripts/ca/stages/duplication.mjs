// Duplication backstop: a NEW block of `window` lines shared by two source files fails. It proves nobody pasted;
// it cannot prove nobody forked a concept under another name — that is the intent pass and the parity contract.
// The baseline only shrinks (the baselines stage enforces it); `--update-baseline` is for first adoption only.
import { createHash } from 'node:crypto';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { readText } from '../lib.mjs';

export const name = 'duplication';

export function scan(config, files) {
  const opts = config.duplication ?? {};
  const window = opts.window ?? 12;
  const blocks = new Map();
  for (const file of files.filter(config.isProduction)) {
    const lines = readText(file).split(/\r?\n/).map((line) => line.trim());
    for (let i = 0; i + window <= lines.length; i++) {
      const slice = lines.slice(i, i + window);
      const boilerplate = slice.every((line) => !line || /^(\/\/|#|\*|\/\*|import |from |using |\}|\)|;)/.test(line));
      if (boilerplate) continue;
      const hash = createHash('sha1').update(slice.join('\n')).digest('hex').slice(0, 16);
      const hits = blocks.get(hash) ?? [];
      hits.push(`${file}:${i + 1}`);
      blocks.set(hash, hits);
    }
  }
  return [...blocks].filter(([, hits]) => new Set(hits.map((hit) => hit.replace(/:\d+$/, ''))).size > 1);
}

export function run({ config, files, args }) {
  const opts = config.duplication ?? {};
  if (opts.enabled === false) return [];
  const baselinePath = opts.baseline ?? 'ca-baselines/duplication.json';
  const duplicates = scan(config, files);
  if (args.includes('--update-baseline')) {
    writeFileSync(baselinePath, `${JSON.stringify(duplicates.map(([hash]) => hash).sort(), null, 2)}\n`);
    return [];
  }
  const known = new Set(existsSync(baselinePath) ? JSON.parse(readFileSync(baselinePath, 'utf8')) : []);
  const fresh = duplicates.filter(([hash]) => !known.has(hash));
  const seen = new Set();
  const failures = [];
  for (const [, hits] of fresh) {
    const pair = [...new Set(hits.map((hit) => hit.replace(/:\d+$/, '')))].sort().join(' | ');
    if (seen.has(pair)) continue;
    seen.add(pair);
    failures.push(`new ${opts.window ?? 12}-line copy: ${hits.join(', ')}. Keep one owner, delete the copy.`);
  }
  return failures;
}

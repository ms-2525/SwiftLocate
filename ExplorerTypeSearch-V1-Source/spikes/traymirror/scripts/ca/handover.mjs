#!/usr/bin/env node
// The hand-over check, run before work is called done:
//   1. the branch already contains the latest base (work landed meanwhile may have changed the rules it must pass);
//   2. the gate passes on the whole branch, not just the last slice;
//   3. the project's full checks pass (`handover.commands` in ca-gate.json: the whole test suite, the build);
//   4. the claims file is honest: each "done when" item is `- [x] <item> — proof: \`<command>\`` and that command
//      passes, or `- [ ] <item> — not done: <reason>`. A partial hand-over that says so is fine; a false claim is not.
// Usage: node scripts/ca/handover.mjs [--base=<ref>] [--no-proofs]
// Exit: 0 complete, 2 honest partial (items named as not done), 1 failed.
import { execSync } from 'node:child_process';
import { existsSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { git, loadConfig, readText, tryGit } from './lib.mjs';
import { runGate } from './gate.mjs';
import { run as runCommands } from './stages/commands.mjs';

const CLAIM = /^\s*[-*]\s*\[( |x|X)\]\s*(.+?)\s*[—–-]{1,2}\s*(proof|not done):\s*(.+)$/i;

export function parseClaims(text) {
  const items = [];
  const malformed = [];
  for (const line of text.split(/\r?\n/)) {
    if (!/^\s*[-*]\s*\[[ xX]\]/.test(line)) continue;
    const m = line.match(CLAIM);
    if (!m) { malformed.push(line.trim()); continue; }
    const done = m[1].toLowerCase() === 'x';
    const kind = m[3].toLowerCase();
    if (done !== (kind === 'proof')) { malformed.push(line.trim()); continue; }
    items.push({ done, item: m[2], detail: m[4].trim().replace(/^`|`$/g, '') });
  }
  return { items, malformed };
}

export function handover(args = []) {
  const config = loadConfig();
  const base = args.find((a) => a.startsWith('--base='))?.slice(7) ?? config.base ?? 'main';
  const failures = [];
  if (tryGit(['rev-parse', '--verify', '--quiet', base]) === null) return { failures: [`base \`${base}\` not found; set "base" in ca-gate.json`], partial: [] };
  if (tryGit(['merge-base', '--is-ancestor', base, 'HEAD']) === null) {
    failures.push(`the branch does not contain the latest ${base}: merge or rebase it, then run this again (later work may have changed the rules this change must pass).`);
  }
  const stray = git(['ls-files', '--others', '--exclude-standard']).split('\n').filter((p) => p && !config.isIgnored(p));
  if (stray.length) failures.push(`untracked files not part of the change: ${stray.slice(0, 10).join(', ')}${stray.length > 10 ? ', …' : ''}. Add them to the change, delete them, or ignore them.`);
  const from = git(['merge-base', base, 'HEAD']);
  const gate = runGate([`--range=${from}`]);
  for (const { stage, failures: f } of gate.results) for (const x of f) failures.push(`gate ${stage}: ${x}`);
  failures.push(...runCommands({ config, change: gate.change }, config.handover?.commands ?? []));
  const claimsFile = config.claimsFile ?? '.ca/claims.md';
  const partial = [];
  if (!existsSync(claimsFile)) {
    failures.push(`${claimsFile} is missing: list every "done when" item as proven or not done.`);
  } else {
    const { items, malformed } = parseClaims(readText(claimsFile));
    if (!items.length) failures.push(`${claimsFile} lists no items.`);
    for (const line of malformed) failures.push(`${claimsFile}: "${line}" must read \`- [x] <item> — proof: \`<command>\`\` or \`- [ ] <item> — not done: <reason>\`.`);
    for (const claim of items) {
      if (!claim.done) { partial.push(`${claim.item} (${claim.detail})`); continue; }
      if (args.includes('--no-proofs')) continue;
      try { execSync(claim.detail, { stdio: 'pipe', timeout: 15 * 60_000 }); } catch { failures.push(`claimed done but its proof fails: ${claim.item} — \`${claim.detail}\``); }
    }
  }
  return { failures, partial };
}

if (import.meta.url === pathToFileURL(process.argv[1]).href) {
  try {
    const { failures, partial } = handover(process.argv.slice(2));
    for (const f of failures) console.log(`FAIL ${f.replace(/\n/g, '\n     ')}`);
    for (const p of partial) console.log(`NOT DONE ${p}`);
    if (failures.length) { console.log('\nHand-over refused: fix the failures above.'); process.exit(1); }
    if (partial.length) { console.log('\nHand-over is partial: the items above are named as not done.'); process.exit(2); }
    console.log('\nHand-over check passed.');
  } catch (error) { console.error(error.message); process.exit(1); }
}

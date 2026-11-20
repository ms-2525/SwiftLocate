#!/usr/bin/env node
// The 30-second gate after each slice. Every rule the skill states that a tool can check is a stage here, so a
// broken rule fails the slice instead of waiting for a reviewer.
// Usage: node scripts/ca/gate.mjs [--staged] [--range=<ref>] [--only=a,b] [--skip=a,b] [--no-reset] [--update-baseline]
//   (no flag)  the slice since `checkpoint.mjs`; a second failure in a row puts the slice back (reset-slice.mjs)
//   --staged   what is staged (the pre-commit hook); never resets
//   --range    everything since <ref> (the hand-over); never resets
import { existsSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { changeSet, loadConfig, readState, readText, repoFiles, writeState } from './lib.mjs';
import * as architecture from './stages/architecture.mjs';
import * as baselines from './stages/baselines.mjs';
import * as commands from './stages/commands.mjs';
import * as docPointers from './stages/doc-pointers.mjs';
import * as duplication from './stages/duplication.mjs';
import * as eol from './stages/eol.mjs';
import * as hygiene from './stages/hygiene.mjs';
import * as logicSheet from './stages/logic-sheet.mjs';
import * as parity from './stages/parity.mjs';
import * as reuse from './stages/reuse.mjs';
import * as scope from './stages/scope.mjs';
import * as staleRefs from './stages/stale-refs.mjs';
import * as testsBeside from './stages/tests-beside.mjs';
import * as visualMap from './stages/visual-map.mjs';

export const STAGES = [logicSheet, scope, hygiene, architecture, duplication, reuse, parity, eol, baselines, testsBeside, docPointers, staleRefs, visualMap, commands];

const flag = (args, key) => args.find((a) => a.startsWith(`--${key}=`))?.slice(key.length + 3);

export function readLane(config) {
  const stateFile = config.stateFile ?? 'CURRENT_STATE.md';
  const text = existsSync(stateFile) ? readText(stateFile) : '';
  return {
    name: text.match(/^\s*[-*]?\s*\**LANE:\**\s*(\w+)/im)?.[1]?.toLowerCase() ?? 'feature',
    owner: text.match(/^\s*[-*]?\s*\**REFACTOR:\**\s*(\S.*)$/im)?.[1]?.trim() ?? null,
    sheet: text.match(/^\s*[-*]?\s*\**LOGIC_SHEET:\**\s*`?([^`\s]+)`?/im)?.[1] ?? null,
  };
}

export function runGate(args = []) {
  const config = loadConfig();
  const range = flag(args, 'range');
  const change = changeSet({ staged: args.includes('--staged'), range, isIgnored: config.isIgnored });
  change.range = range ?? null;
  const ctx = { config, change, lane: readLane(config), files: repoFiles(config), args };
  const only = flag(args, 'only')?.split(',');
  // A stage is switched off in ca-gate.json only with a written reason, shown on every run so it stays visible.
  const skipped = config.skipStages ?? {};
  if (Array.isArray(skipped)) throw new Error('ca-gate.json "skipStages" needs a reason per stage: { "<stage>": "<which project check covers it, or why>" }');
  const skip = [...(flag(args, 'skip')?.split(',') ?? []), ...Object.keys(skipped)];
  const results = [];
  for (const stage of STAGES) {
    if ((only && !only.includes(stage.name)) || skip.includes(stage.name)) continue;
    let failures;
    try { failures = stage.run(ctx); } catch (error) { failures = [`the stage itself failed: ${error.message}`]; }
    results.push({ stage: stage.name, failures });
  }
  return { results, failed: results.some((r) => r.failures.length), change, skipped };
}

async function main() {
  const args = process.argv.slice(2);
  const { results, failed, change, skipped } = runGate(args);
  for (const [stage, reason] of Object.entries(skipped)) console.log(`off  ${stage} (ca-gate.json: ${reason})`);
  for (const { stage, failures } of results) {
    console.log(`${failures.length ? 'FAIL' : 'ok  '} ${stage}`);
    for (const failure of failures) console.log(`     ${failure.replace(/\n/g, '\n     ')}`);
  }
  // Only a full slice run counts: a partial run (--only/--skip) can neither clear nor add a strike.
  const slice = !change.staged && !change.range && !flag(args, 'only') && !flag(args, 'skip');
  if (!failed) {
    if (slice) await import('./checkpoint.mjs').then(({ checkpoint }) => checkpoint({ afterGreen: true }));
    const partial = flag(args, 'only') || flag(args, 'skip');
    console.log(`\n${partial ? 'Partial run passed (only the stages above; not a gate pass)' : (slice ? 'Gate passed; next slice checkpointed' : 'Gate passed')} (${change.files.length} changed file(s)).`);
    return 0;
  }
  if (!slice) { console.log('\nGate failed (a partial or commit run: strikes unchanged).'); return 1; }
  const strikes = (readState('strikes.json')?.count ?? 0) + 1;
  writeState('strikes.json', { count: strikes });
  const config = loadConfig();
  if (strikes >= 2 && config.autoReset !== false && !args.includes('--no-reset') && readState('checkpoint.json')) {
    return import('./reset-slice.mjs').then(({ resetSlice }) => {
      const saved = resetSlice();
      console.log(`\nStrike 2: the slice was put back to its checkpoint (your attempt is kept in ${saved}). Split the slice in half and try the smaller half.`);
      return 1;
    });
  }
  console.log(`\nGate failed (strike ${strikes}). Fix the root cause and run the gate again; a second failure puts the slice back.`);
  return 1;
}

if (import.meta.url === pathToFileURL(process.argv[1]).href) {
  Promise.resolve(main()).then((code) => process.exit(code)).catch((error) => { console.error(error.message); process.exit(1); });
}

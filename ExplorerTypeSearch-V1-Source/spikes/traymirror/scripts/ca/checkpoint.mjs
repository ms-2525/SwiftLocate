#!/usr/bin/env node
// Pre-slice checkpoint: records the working tree as it is now, without committing or touching any file, and sets
// the strike count to 0. `reset-slice.mjs` later puts back only what changed after this point.
import { appendFileSync, copyFileSync, existsSync, mkdirSync, rmSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { STATE_DIR, changeSet, git, hashFile, loadConfig, readState, tryGit, writeState } from './lib.mjs';

const EMPTY_TREE = '4b825dc642cb6eb9a060e54bf8d69288fbee4904';
export const COPY_DIR = join(STATE_DIR, 'checkpoint-untracked');

// The gate takes a new checkpoint whenever it passes, and this refuses while changes since the last one are not yet
// gated, so the 5-file cap and the baselines are always measured from the last green gate. `--adopt "<reason>"`
// accepts changes made outside the loop (the owner's own edits) and records the reason in .ca/adopted.log.
export function checkpoint({ adopt, afterGreen } = {}) {
  const config = loadConfig();
  if (readState('checkpoint.json') && !adopt && !afterGreen) {
    // Committed work already passed the pre-commit gate; only uncommitted changes are still ungated.
    const dirty = new Set(git(['status', '--porcelain', '--no-renames', '-uall']).split('\n').filter(Boolean).map((line) => line.slice(3).replace(/^"|"$/g, '')));
    const pending = changeSet({ isIgnored: config.isIgnored }).files.filter((path) => dirty.has(path) || !existsSync(path));
    if (pending.length) throw new Error(`${pending.length} file(s) changed since the last green gate (${pending.slice(0, 5).join(', ')}${pending.length > 5 ? ', …' : ''}): run the gate first. For changes made outside the loop: checkpoint.mjs --adopt "<whose change and why>".`);
  }
  if (adopt) { mkdirSync(STATE_DIR, { recursive: true }); appendFileSync(join(STATE_DIR, 'adopted.log'), `${new Date().toISOString()} ${adopt}\n`); }
  const head = tryGit(['rev-parse', 'HEAD']);
  // With no commit, git cannot record staged or edited files, so a reset could delete them: commit something first.
  if (!head && git(['status', '--porcelain']).trim()) throw new Error('This repository has no commit yet: commit the current files first (for example the scaffold), then checkpoint, so a reset can never delete them.');
  let snapshot = head ?? EMPTY_TREE;
  if (head) {
    const stash = tryGit(['stash', 'create']); // tracked files, index and edits, no commit; '' when nothing changed
    if (stash === null) throw new Error('git could not record the working tree (`git stash create` failed: a merge in progress, or no git user set). Fix that first: a checkpoint at HEAD would let a reset undo uncommitted work.');
    snapshot = stash || head;
  }
  rmSync(COPY_DIR, { recursive: true, force: true });
  const untracked = git(['ls-files', '--others', '--exclude-standard']).split('\n').filter((p) => p && !config.isIgnored(p));
  for (const path of untracked) {
    mkdirSync(dirname(join(COPY_DIR, path)), { recursive: true });
    copyFileSync(path, join(COPY_DIR, path));
  }
  writeState('checkpoint.json', { snapshot, head, at: new Date().toISOString(), untracked: untracked.map((path) => ({ path, hash: hashFile(path) })) });
  writeState('strikes.json', { count: 0 });
  return snapshot;
}

if (import.meta.url === pathToFileURL(process.argv[1]).href) {
  const at = process.argv.indexOf('--adopt');
  const adopt = at > -1 ? (process.argv[at + 1] ?? '').trim() : undefined;
  if (adopt === '') { console.error('--adopt needs a reason: whose change it is and why.'); process.exit(1); }
  try { console.log(`Checkpoint saved (${checkpoint({ adopt }).slice(0, 12)}); strikes 0.`); } catch (error) { console.error(error.message); process.exit(1); }
}

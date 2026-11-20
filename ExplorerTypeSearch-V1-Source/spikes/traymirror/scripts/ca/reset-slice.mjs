#!/usr/bin/env node
// Puts back ONLY the files this slice changed since `checkpoint.mjs`, and keeps the failed attempt first, under
// .ca/failed/<time>/ (the changed files and a patch). Files the slice did not touch — other work, new files made
// before the checkpoint — are left exactly as they are. It never runs `git checkout .` or `git clean`.
import { copyFileSync, existsSync, mkdirSync, readdirSync, rmSync, rmdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { execFileSync } from 'node:child_process';
import { STATE_DIR, changeSet, loadConfig, readState, tryGit, writeState } from './lib.mjs';
import { COPY_DIR } from './checkpoint.mjs';

// Folders the slice created and that are now empty go too, up to the first folder that still holds something.
function removeEmptyFolders(dir) {
  for (let at = dir; at && at !== '.' && existsSync(at) && !readdirSync(at).length; at = dirname(at)) rmdirSync(at);
}

export function resetSlice() {
  const config = loadConfig();
  const checkpoint = readState('checkpoint.json');
  if (!checkpoint) throw new Error('No checkpoint: run checkpoint.mjs before a slice.');
  const change = changeSet({ isIgnored: config.isIgnored });
  const saved = join(STATE_DIR, 'failed', new Date().toISOString().replace(/[:.]/g, '-'));
  mkdirSync(saved, { recursive: true });
  writeFileSync(join(saved, 'slice.patch'), tryGit(['diff', checkpoint.snapshot]) ?? '');
  const earlier = new Set(checkpoint.untracked.map((u) => u.path));
  for (const path of change.files) {
    if (existsSync(path)) {
      mkdirSync(dirname(join(saved, 'files', path)), { recursive: true });
      copyFileSync(path, join(saved, 'files', path));
    }
    if (tryGit(['cat-file', '-e', `${checkpoint.snapshot}:${path}`]) !== null) {
      mkdirSync(dirname(path) || '.', { recursive: true });
      writeFileSync(path, execFileSync('git', ['show', `${checkpoint.snapshot}:${path}`], { maxBuffer: 256 * 1024 * 1024 }));
    } else if (earlier.has(path)) {
      mkdirSync(dirname(path) || '.', { recursive: true }); // the slice may have deleted its folder
      copyFileSync(join(COPY_DIR, path), path);
    } else {
      rmSync(path, { force: true }); // made by this slice; its copy is in the saved folder
      removeEmptyFolders(dirname(path));
    }
  }
  writeState('strikes.json', { count: 0 });
  return saved;
}

if (import.meta.url === pathToFileURL(process.argv[1]).href) {
  try { console.log(`Slice put back; the attempt is kept in ${resetSlice()}.`); } catch (error) { console.error(error.message); process.exit(1); }
}

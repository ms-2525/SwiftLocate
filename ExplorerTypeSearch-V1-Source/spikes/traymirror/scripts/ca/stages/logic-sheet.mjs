// Logic freeze: feature code starts only after the owner approved the business logic (ca-logic-freeze).
// The sheet is the one a `LOGIC_SHEET: <path>` line in the state file names (one sheet per feature), else
// `logicSheet.path`. Only a status line counts: the words "Status: APPROVED" inside a note or a comment do not.
import { existsSync } from 'node:fs';
import { readText } from '../lib.mjs';

export const name = 'logic-sheet';

const STATUS_LINE = /^[\s>*_-]*Status:[\s*_]*APPROVED\b/m;

export function run({ config, lane, change }) {
  const sheet = config.logicSheet;
  if (!sheet || ['trivial', 'bug', 'refactor'].includes(lane.name)) return [];
  if (!change.files.some(config.isProduction)) return []; // set-up, docs and tests need no sheet; app code does
  const path = lane.sheet ?? sheet.path;
  if (!existsSync(path)) return [`${path} is missing: a feature needs an approved logic sheet before code (ca-logic-freeze).`];
  const text = readText(path).replace(/<!--[\s\S]*?-->/g, '');
  const approved = sheet.approvedPattern ? new RegExp(sheet.approvedPattern, 'm') : STATUS_LINE;
  return approved.test(text) ? [] : [`${path} is not marked APPROVED: wait for the owner's "Approved" before feature code.`];
}

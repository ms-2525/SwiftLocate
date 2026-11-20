// Scope: a feature slice touches at most `maxSliceFiles` production files; a declared refactor lane may touch one
// owner and its call sites. Small slices keep each failure cheap to understand and to put back.
export const name = 'scope';

export function run({ config, change, lane }) {
  if (change.range) return []; // the hand-over checks the whole branch, which is many slices
  const production = change.files.filter(config.isProduction);
  const limit = config.maxSliceFiles ?? 5;
  if (production.length <= limit) return [];
  if (lane.name === 'refactor' && lane.owner) return [];
  return [
    `${production.length} production files changed (limit ${limit}): ${production.join(', ')}. ` +
      'Split the slice, or declare one consolidation with `LANE: refactor` and `REFACTOR: <owner>` in the state file.',
  ];
}

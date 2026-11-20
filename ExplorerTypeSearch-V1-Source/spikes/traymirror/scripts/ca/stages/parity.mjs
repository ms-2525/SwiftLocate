// Parity contract: one owner per shared concept, every listed surface consumes it and none forks it.
// parity.json: { "<concept>": { "owner": "<file>:<token>", "surfaces": { "<file>": { "require": [], "forbid": [] } } } }
import { existsSync } from 'node:fs';
import { readJson, readText } from '../lib.mjs';

export const name = 'parity';

export function run({ config, files }) {
  const opts = config.parity ?? {};
  const contractPath = opts.file ?? 'parity.json';
  if (!existsSync(contractPath)) {
    return opts.required ? [`${contractPath} is missing: register each shared concept's owner and its surfaces.`] : [];
  }
  const contract = readJson(contractPath);
  const failures = [];
  const sources = files.filter(config.isSource);
  for (const [id, spec] of Object.entries(contract)) {
    const split = spec.owner.lastIndexOf(':');
    const ownerFile = spec.owner.slice(0, split);
    const token = spec.owner.slice(split + 1);
    const definition = new RegExp(`(?:\\b(?:const|let|var|function|class|def|export)\\s+${token}\\b|\\b${token}\\s*[:=](?!=))`);
    const homes = sources.filter((file) => !config.isTest(file) && definition.test(readText(file)));
    if (homes.length !== 1 || homes[0] !== ownerFile) {
      failures.push(`${id}: \`${token}\` must be defined once, in ${ownerFile}; found in [${homes.join(', ') || 'nowhere'}].`);
    }
    for (const [surface, rules] of Object.entries(spec.surfaces ?? {})) {
      if (!existsSync(surface)) { failures.push(`${id}: surface ${surface} does not exist; remove it only if the surface was deleted.`); continue; }
      const body = readText(surface);
      for (const needle of rules.require ?? []) if (!body.includes(needle)) failures.push(`${id}: ${surface} no longer uses \`${needle}\`.`);
      for (const needle of rules.forbid ?? []) if (body.includes(needle)) failures.push(`${id}: ${surface} forks the owner with \`${needle}\`.`);
    }
  }
  return failures;
}

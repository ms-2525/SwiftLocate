// Architecture: the project's declared layers, read from ca-gate.json, so the same check fits a new project's
// three rings and an existing project's own folders. Pure layers import no UI, database, server or I/O library;
// each layer imports only the layers it lists; an isolated layer's sub-folders (features) never import each other;
// no production file grows past the size budget.
import { dirname, posix } from 'node:path';
import { existsSync } from 'node:fs';
import { readText } from '../lib.mjs';

export const name = 'architecture';

const PURE_FORBID = [
  '^(react|react-dom|next|vue|svelte|@angular)(/|$)',
  '^(@prisma/client|prisma|knex|pg|mysql2?|mongoose|drizzle-orm|better-sqlite3|typeorm|sequelize|sqlalchemy|django)(/|$|\\.)',
  '^(express|fastify|koa|flask|fastapi)(/|$|\\.)',
  '^(node:)?(fs|child_process|net|http|https)(/|$)',
  '^(os|subprocess|socket|requests)$',
];
const JS_IMPORTS = [
  /\bimport\s+(?:type\s+)?(?:[^'"]*?\s+from\s+)?['"]([^'"]+)['"]/,
  /\bexport\s+(?:type\s+)?(?:\*|\{)[^'"]*?\s+from\s+['"]([^'"]+)['"]/,
  /\brequire\s*\(\s*['"]([^'"]+)['"]\s*\)/,
  /\bimport\s*\(\s*['"]([^'"]+)['"]\s*\)/,
];
const PY_IMPORTS = [/^\s*from\s+(\.*[\w.]*)\s+import\b/, /^\s*import\s+([\w.]+)/];

function importsOf(path, text) {
  const patterns = path.endsWith('.py') ? PY_IMPORTS : JS_IMPORTS;
  const found = [];
  text.split(/\r?\n/).forEach((line, index) => {
    for (const pattern of patterns) {
      const match = line.match(pattern);
      if (match) { found.push({ spec: match[1], line: index + 1 }); break; }
    }
  });
  return found;
}

function resolveSpec(config, file, spec) {
  for (const [alias, target] of Object.entries(config.aliases ?? { '@/': 'src/' })) {
    if (spec.startsWith(alias)) {
      const rest = spec.slice(alias.length);
      return posix.normalize(target + (file.endsWith('.py') ? rest.replace(/\./g, '/') : rest));
    }
  }
  if (spec.startsWith('.')) {
    if (file.endsWith('.py')) {
      const dots = spec.match(/^\.+/)[0].length;
      let dir = dirname(file);
      for (let i = 1; i < dots; i++) dir = dirname(dir);
      return posix.normalize(`${dir}/${spec.slice(dots).replace(/\./g, '/')}`);
    }
    return posix.normalize(`${dirname(file)}/${spec}`);
  }
  return null; // a package, not a project file
}

function layerOf(layers, path) {
  let best = null;
  for (const layer of layers) {
    for (const root of [].concat(layer.root)) {
      const prefix = root.endsWith('/') ? root : `${root}/`;
      if ((path === root || path.startsWith(prefix)) && (!best || prefix.length > best.prefix.length)) {
        const feature = layer.isolated ? path.slice(prefix.length).split('/')[0] : null;
        best = { layer, prefix, feature };
      }
    }
  }
  return best;
}

export function run({ config, change }) {
  const layers = config.layers;
  if (layers === undefined) {
    return ['ca-gate.json has no `layers`: map the project\'s folders (its AGENTS.md Project layout) or set `"layers": []` with a `layersReason`.'];
  }
  if (layers.length === 0 && !config.layersReason) return ['`"layers": []` needs a `layersReason` saying why this project has no layers to check.'];
  const failures = [];
  const maxLines = config.maxFileLines ?? 400;
  const pureForbid = (config.pureForbid ?? PURE_FORBID).map((p) => new RegExp(p));
  // Only the files this change touched: legacy debt elsewhere is not this slice's failure.
  for (const file of change.files.filter((p) => config.isProduction(p) && existsSync(p))) {
    const text = readText(file);
    const lineCount = text.split(/\r?\n/).length;
    if (lineCount > maxLines) failures.push(`${file}: ${lineCount} lines > ${maxLines}; split it by sub-feature, not by layer.`);
    const own = layerOf(layers, file);
    if (!own) continue;
    for (const { spec, line } of importsOf(file, text)) {
      const target = resolveSpec(config, file, spec);
      if (own.layer.pure && !target && pureForbid.some((re) => re.test(spec))) {
        failures.push(`${file}:${line} [pure] the ${own.layer.name} layer imports \`${spec}\`; keep rules free of UI, database, server and I/O.`);
      }
      if (!target) continue;
      const into = layerOf(layers, target);
      if (!into || into.layer === own.layer && !own.layer.isolated) continue;
      if (into.layer === own.layer) {
        if (into.feature && own.feature && into.feature !== own.feature) {
          failures.push(`${file}:${line} [isolated] ${own.layer.name}/${own.feature} imports ${own.layer.name}/${into.feature}; move the shared part to a lower layer.`);
        }
        continue;
      }
      const allowed = own.layer.mayImport ?? [];
      if (!allowed.includes(into.layer.name)) {
        failures.push(`${file}:${line} [direction] ${own.layer.name} may import ${allowed.join(', ') || 'no other layer'}, not ${into.layer.name} (\`${spec}\`).`);
      }
    }
  }
  return failures;
}

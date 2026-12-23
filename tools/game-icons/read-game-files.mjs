// Copies files out of the installed game (read-only). Usage: node read-game-files.mjs <game dir> <out dir> <path>...
import * as fs from 'node:fs/promises';
import * as path from 'node:path';
import { FileLoader, BUNDLES_DIR } from 'pathofexile-dat/bundles.js';
const [game, out, ...files] = process.argv.slice(2);
const loader = await FileLoader.create({ fetchFile: name => fs.readFile(path.join(game, BUNDLES_DIR, name)) });
for (const f of files) await fs.writeFile(path.join(out, path.basename(f)), await loader.getFileContents(f));

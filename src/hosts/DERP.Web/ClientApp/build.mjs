import { build } from 'esbuild';
import { copyFile, mkdir } from 'node:fs/promises';
const outdir = '../wwwroot/dist';
await mkdir(outdir, { recursive: true });
await build({
  entryPoints: ['src/viewer.tsx'],
  bundle: true,
  minify: true,
  format: 'esm',
  target: ['es2022'],
  outfile: outdir + '/decision-graphs.js',
  legalComments: 'linked',
  define: { 'process.env.NODE_ENV': '"production"' },
});
await build({
  entryPoints: ['src/address-form.js'],
  bundle: true,
  minify: true,
  target: ['es2022'],
  outfile: outdir + '/address-form.js',
  legalComments: 'linked',
});
await build({
  entryPoints: ['src/erd.ts', 'src/modules.ts'],
  bundle: true,
  splitting: true,
  minify: true,
  format: 'esm',
  target: ['es2022'],
  outdir,
  legalComments: 'linked',
});
await copyFile('node_modules/elkjs/lib/elk-worker.min.js', outdir + '/elk-worker.min.js');

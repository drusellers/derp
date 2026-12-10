import assert from 'node:assert/strict';
import { mkdtemp, mkdir, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { basename, dirname, join } from 'node:path';
import test from 'node:test';
import { buildCatalog } from './module-catalog.mjs';

async function fixture(t) {
  const root = await mkdtemp(join(tmpdir(), 'derp-project-audit-'));
  t.after(() => rm(root, { recursive: true, force: true }));
  async function put(path) {
    await mkdir(dirname(join(root, path)), { recursive: true });
    await writeFile(join(root, path), '<Project />');
  }
  for (const path of ['subsystems/wms/DERP.Stock', 'subsystems/ims/DERP.Inventory', 'platform/DERP.Data', 'hosts/DERP.Host'])
    await put(`${path}/${basename(path)}.csproj`);
  function evaluate(project) {
    const name = basename(project, '.csproj');
    return { name, description: `${name} description`, references: name === 'DERP.Stock'
      ? [join(root, 'subsystems/ims/DERP.Inventory/DERP.Inventory.csproj')] : [] };
  }
  return { root, put, evaluate, build: () => buildCatalog(root, 'Release', evaluate) };
}

test('offline audit reports evaluated direct edges without pretending to own runtime module meaning', async t => {
  const f = await fixture(t);
  for (const ignored of ['obj', 'bin', 'node_modules', '.git', 'dist']) await f.put(`${ignored}/Fake/Fake.csproj`);
  const projects = await f.build();
  assert.equal(projects.length, 4);
  const stock = projects.find(project => project.name === 'DERP.Stock');
  assert.deepEqual(stock.dependencies, ['DERP.Inventory']);
  assert.equal(stock.dependencyKind, 'evaluated-project-reference');
  assert.equal(stock.sourcePath, 'subsystems/wms/DERP.Stock/DERP.Stock.csproj');
  assert.equal(Object.hasOwn(stock, 'key'), false);
  assert.equal(Object.hasOwn(stock, 'subsystem'), false);
});

test('new source projects are discovered without a second semantic membership registry', async t => {
  const f = await fixture(t);
  await f.put('subsystems/oms/DERP.New/DERP.New.csproj');
  const result = await f.build();
  assert.equal(result.find(project => project.name === 'DERP.New').category, 'subsystems');
});

test('duplicate assembly identities and ambiguous project directories fail auditing', async t => {
  const f = await fixture(t);
  await assert.rejects(() => buildCatalog(f.root, 'Release', project => ({ ...f.evaluate(project), name: 'DERP.Duplicate' })), /Duplicate module assembly/);
  await f.put('platform/DERP.Data/Second.csproj');
  await assert.rejects(f.build, /one project per directory/);
});

test('missing packaging descriptions and external references fail auditing', async t => {
  const f = await fixture(t);
  await assert.rejects(() => buildCatalog(f.root, 'Release', project => ({ ...f.evaluate(project), description: '' })), /Missing <Description>/);
  await assert.rejects(() => buildCatalog(f.root, 'Release', project => ({ ...f.evaluate(project), references: ['../../outside.csproj'] })), /outside the catalog/);
});

test('the requested build configuration is evaluated without reading business records', async t => {
  const f = await fixture(t);
  let configuration;
  await buildCatalog(f.root, 'Release', (project, value) => { configuration = value; return f.evaluate(project); });
  assert.equal(configuration, 'Release');
});

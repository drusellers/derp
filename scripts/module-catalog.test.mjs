import assert from 'node:assert/strict';
import { mkdtemp, mkdir, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { basename, dirname, join } from 'node:path';
import test from 'node:test';
import { buildCatalog } from './module-catalog.mjs';

const registry = [
  { key: 'wms', name: 'Warehouse Management System', modules: [
    { key: 'warehouse', assembly: 'DERP.Warehouse' },
    { key: 'stock', assembly: 'DERP.Stock' },
    { key: 'warehouse-execution', assembly: 'DERP.WarehouseManagement' },
  ] },
  { key: 'ims', name: 'Inventory Management System', modules: [{ key: 'inventory', assembly: 'DERP.Inventory' }] },
];

async function fixture(t) {
  const root = await mkdtemp(join(tmpdir(), 'derp-module-catalog-'));
  t.after(() => rm(root, { recursive: true, force: true }));
  async function put(path, value) {
    await mkdir(dirname(join(root, path)), { recursive: true });
    await writeFile(join(root, path), typeof value === 'string' ? value : JSON.stringify(value));
  }
  await put('subsystems/catalog.json', registry);
  const paths = ['subsystems/wms/DERP.Warehouse', 'subsystems/wms/DERP.Stock',
    'subsystems/wms/DERP.WarehouseManagement', 'subsystems/ims/DERP.Inventory',
    'operations/DERP.SalesOperations', 'platform/DERP.Data', 'hosts/DERP.Web'];
  for (const path of paths) await put(`${path}/${basename(path)}.csproj`, '<Project />');
  function evaluate(project) {
    const name = basename(project, '.csproj');
    const references = name === 'DERP.WarehouseManagement'
      ? [join(root, 'operations/DERP.SalesOperations/DERP.SalesOperations.csproj')]
      : name === 'DERP.Stock' ? [join(root, 'subsystems/ims/DERP.Inventory/DERP.Inventory.csproj')] : [];
    return { name, description: `${name} description`, references };
  }
  return { root, put, evaluate, build: () => buildCatalog(root, 'Release', evaluate) };
}

test('nested discovery exposes explicit membership, stable keys and unchanged direct edges', async t => {
  const f = await fixture(t);
  for (const ignored of ['obj', 'bin', 'node_modules', '.git', 'dist'])
    await f.put(`${ignored}/DERP.Fake/DERP.Fake.csproj`, '<Project />');
  const modules = await f.build();
  assert.equal(modules.length, 7);
  const execution = modules.find(module => module.name === 'DERP.WarehouseManagement');
  assert.deepEqual(execution.subsystem, { key: 'wms', name: 'Warehouse Management System' });
  assert.equal(execution.key, 'warehouse-execution');
  assert.equal(execution.category, 'subsystems');
  assert.deepEqual(execution.dependencies, ['DERP.SalesOperations']);
  assert.deepEqual(modules.find(module => module.name === 'DERP.Stock').dependencies, ['DERP.Inventory']);
  const process = modules.find(module => module.name === 'DERP.SalesOperations');
  assert.equal(process.subsystem, null);
  assert.equal(process.category, 'operations');
  assert.equal(process.key, 'sales-operations');
  assert.equal(modules.find(module => module.name === 'DERP.Web').subsystem, null);
});

test('missing and wrongly placed subsystem modules fail discovery', async t => {
  const f = await fixture(t);
  await f.put('subsystems/oms/DERP.Unknown/DERP.Unknown.csproj', '<Project />');
  await assert.rejects(f.build, /membership does not match source location/);
  await rm(join(f.root, 'subsystems/oms'), { recursive: true });
  const altered = structuredClone(registry);
  altered[0].modules.push({ key: 'missing', assembly: 'DERP.Missing' });
  await f.put('subsystems/catalog.json', altered);
  await assert.rejects(f.build, /has no source project/);
});

test('duplicate subsystem/module identities and empty subsystem placeholders fail', async t => {
  const f = await fixture(t);
  for (const invalid of [
    [...registry, registry[0]],
    [{ ...registry[0], modules: [] }, registry[1]],
    [{ ...registry[0], modules: [...registry[0].modules, registry[0].modules[0]] }, registry[1]],
    [{ ...registry[0], key: 'Invalid key' }, registry[1]],
  ]) {
    await f.put('subsystems/catalog.json', invalid);
    await assert.rejects(f.build, /Invalid or duplicate/);
  }
});

test('evaluated metadata, descriptions and direct references remain authoritative', async t => {
  const f = await fixture(t);
  await assert.rejects(() => buildCatalog(f.root, 'Release', project => ({ ...f.evaluate(project), description: '' })), /Missing <Description>/);
  await assert.rejects(() => buildCatalog(f.root, 'Release', project => ({ ...f.evaluate(project), references: ['../../outside.csproj'] })), /outside the catalog/);
  await assert.rejects(() => buildCatalog(f.root, 'Release', project => ({ ...f.evaluate(project), name: 'DERP.Duplicate' })), /Duplicate module assembly/);
  let configuration;
  await buildCatalog(f.root, 'Release', (project, value) => { configuration = value; return f.evaluate(project); });
  assert.equal(configuration, 'Release');
});

test('the actual registry accounts for exactly the six current subsystems without TMS placeholders', async () => {
  const actual = JSON.parse(await readFile(new URL('../src/subsystems/catalog.json', import.meta.url), 'utf8'));
  assert.deepEqual(actual.map(subsystem => subsystem.key).sort(), ['fms', 'ims', 'mdm', 'oms', 'pms', 'wms']);
  assert.equal(actual.flatMap(subsystem => subsystem.modules).length, 13);
  assert.deepEqual(actual.find(subsystem => subsystem.key === 'wms').modules.map(module => module.assembly).sort(),
    ['DERP.Stock', 'DERP.Warehouse', 'DERP.WarehouseManagement']);
});

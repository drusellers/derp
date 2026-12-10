import assert from 'node:assert/strict';
import test from 'node:test';
import { browserProjects, browserSpecs, discoverSpecFiles, lanes, owners, validateManifest } from '../browser-suite-manifest';
import { executeLanes, parseArguments, requireDisposableDatabase, runChild, selectedSpecs } from '../run-browser-tests.mjs';

test('every browser spec has exactly one owner and explicit execution classification', () => {
  validateManifest();
  assert.equal(browserSpecs.length, discoverSpecFiles().length);
  assert.equal(browserSpecs.length, 44);
  assert.deepEqual(owners.slice(0, 6), ['oms', 'pms', 'fms', 'ims', 'mdm', 'wms']);
});

test('manifest rejects missing, duplicate, unclassified and invalid entries', () => {
  const entry = browserSpecs[0];
  assert.throws(() => validateManifest([], [entry]), /Missing/);
  assert.throws(() => validateManifest([entry.file], [entry, entry]), /Duplicate/);
  assert.throws(() => validateManifest(['new.spec.ts'], []), /Unclassified.*default to serial/);
  assert.throws(() => validateManifest([entry.file], [{ ...entry, owner: '' }]), /Invalid/);
});

test('projects partition each file exactly once across lanes without dependencies', () => {
  const matches = lanes.flatMap(lane => browserProjects(lane).flatMap(project => project.testMatch.filter(value => typeof value === 'string')));
  assert.equal(matches.length, browserSpecs.length);
  assert.equal(new Set(matches).size, browserSpecs.length);
  for (const lane of lanes) assert.deepEqual(browserProjects(lane).map(project => project.name), owners);
  assert.deepEqual(lanes, ['preflight', 'safe', 'serial']);
  assert.deepEqual(browserSpecs.filter(spec => spec.lane === 'preflight').map(spec => spec.file), ['open-work-queues.spec.ts']);
});

const disposable = { ConnectionStrings__Derp: 'Host=localhost;Database=derp_browser_unit', DERP_BROWSER_DISPOSABLE: '1' };

test('arguments preserve selection and debugging, but cannot bypass scheduling', () => {
  const options = parseArguments(['sales-documents', '--project', 'oms', '--project=pms', '-g', 'document', '--workers=3', '--headed', '--trace=on', '--timeout=10000', '--list']);
  assert.equal(options.workers, 3);
  assert.equal(options.list, true);
  assert.deepEqual(options.discovery, ['sales-documents', '--project=oms', '--project=pms', '--grep=document']);
  assert.ok(options.forwarded.includes('--headed'));
  assert.ok(options.forwarded.includes('--trace=on'));
  assert.ok(!options.forwarded.some((arg: string) => arg.startsWith('--workers')));
  assert.equal(parseArguments(['--debug', '--workers=8']).workers, 1);
  assert.equal(parseArguments([]).workers, 4);
  for (const option of ['--fully-parallel', '--shard=1/2', '--config=other.ts', '--output=elsewhere', '--pass-with-no-tests', '--ui', '--last-failed']) {
    assert.throws(() => parseArguments([option]), /Unsupported/);
  }
  for (const value of ['0', '-1', '50%', 'abc']) assert.throws(() => parseArguments([`--workers=${value}`]));
  assert.throws(() => parseArguments(['--project']), /requires a value/);
});

test('selection rejects empty/error/unknown inventory and keeps only selected files', () => {
  assert.throws(() => selectedSpecs({ suites: [] }), /No tests matched/);
  assert.throws(() => selectedSpecs({ errors: [{ message: 'Unknown project' }] }), /Unknown project/);
  assert.throws(() => selectedSpecs({ specs: [{ file: 'unowned.spec.ts' }] }), /Unclassified/);
  assert.deepEqual(selectedSpecs({ suites: [{ specs: [{ file: 'purchase-documents.spec.ts' }] }] }).map((spec: { owner: string }) => spec.owner), ['pms']);
});

test('database-backed selections require both an explicit connection and disposable acknowledgement', () => {
  const db = browserSpecs.filter(spec => spec.requiresDatabase);
  assert.throws(() => requireDisposableDatabase(db, {}), /disposable database/);
  assert.throws(() => requireDisposableDatabase(db, { ConnectionStrings__Derp: disposable.ConnectionStrings__Derp }), /DERP_BROWSER_DISPOSABLE/);
  assert.throws(() => requireDisposableDatabase(db, { DERP_BROWSER_DISPOSABLE: '1' }), /ConnectionStrings/);
  requireDisposableDatabase(db, disposable);
  requireDisposableDatabase(browserSpecs.filter(spec => !spec.requiresDatabase), {});
});

test('lanes never overlap, workers apply only to safe, artifacts differ, failures aggregate', async () => {
  let active = 0;
  const calls: { args: string[]; env: Record<string, string> }[] = [];
  const result = await executeLanes(parseArguments(['--workers=4', '--project=shell']), browserSpecs.filter(spec => spec.owner === 'shell'), {
    env: disposable, log() {},
    async invoke(_command: string, args: string[], { env }: { env: Record<string, string> }) {
      active++;
      assert.equal(active, 1);
      await new Promise(resolve => setImmediate(resolve));
      calls.push({ args, env });
      active--;
      let code = 0;
      if (env.DERP_BROWSER_LANE === 'preflight') code = 1;
      return { code, stdout: '' };
    },
  });
  assert.equal(result.code, 1);
  assert.deepEqual(calls.map(call => call.env.DERP_BROWSER_LANE), ['preflight', 'safe', 'serial']);
  assert.deepEqual(calls.map(call => call.args.at(-1)), ['--workers=1', '--workers=4', '--workers=1']);
  assert.ok(calls.every(call => call.args.includes('--project=shell')));
  assert.equal(new Set(calls.map(call => call.env.PLAYWRIGHT_JSON_OUTPUT_NAME)).size, 3);
});

test('targeted runs omit unrelated/empty lanes', async () => {
  const calls: string[] = [];
  const result = await executeLanes(parseArguments(['--project=pms']), browserSpecs.filter(spec => spec.owner === 'pms'), {
    env: disposable, log() {},
    async invoke(_command: string, _args: string[], { env }: { env: Record<string, string> }) {
      calls.push(env.DERP_BROWSER_LANE);
      return { code: 0, stdout: '' };
    },
  });
  assert.equal(result.code, 0);
  assert.deepEqual(calls, ['serial']);
});

test('fixture-only selections start no host (even UI/API hosts write runtime heartbeats)', async () => {
  const fixtureSpecs = browserSpecs.filter(spec => !spec.requiresDatabase);
  let calls = 0;
  const result = await executeLanes(parseArguments([]), fixtureSpecs, {
    env: {}, log() {},
    async invoke(_command: string, _args: string[], { env }: { env: Record<string, string> }) {
      calls++;
      assert.equal(env.DERP_BROWSER_NO_SERVER, '1');
      return { code: 0, stdout: '' };
    },
  });
  assert.equal(result.code, 0);
  assert.equal(calls, 1);
});

test('interruption waits for child completion and starts no further lane', async () => {
  const controller = new AbortController();
  let calls = 0;
  const result = await executeLanes(parseArguments([]), browserSpecs, {
    env: disposable, signal: controller.signal, log() {},
    async invoke() {
      calls++;
      controller.abort();
      await new Promise(resolve => setImmediate(resolve));
      return { code: 130, stdout: '' };
    },
  });
  assert.equal(result.code, 130);
  assert.equal(calls, 1);
});

test('real Playwright listing applies short grep and owner selection without database prerequisites', async () => {
  const env = { ...process.env };
  delete env.ConnectionStrings__Derp;
  delete env.DERP_BROWSER_DISPOSABLE;
  const result = await runChild(process.execPath, ['run-browser-tests.mjs', '--project=pms', '-g', 'without JavaScript', '--list'], { capture: true, env });
  assert.equal(result.code, 0);
  const report = JSON.parse(result.stdout);
  const specs = report.suites.flatMap((suite: { specs: unknown[] }) => suite.specs);
  assert.equal(specs.length, 1);
  assert.deepEqual(specs[0].tests.map((entry: { projectName: string }) => entry.projectName), ['pms']);
});

test('stuck coordinator teardown gets a second interrupt before hard-kill escalation', async () => {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), 250);
  try {
    const code = "let count=0; process.on('SIGINT',()=>{if(++count===2){console.log('teardown exit');process.exit(0);}});setInterval(()=>{},1000);";
    const result = await runChild(process.execPath, ['-e', code], { capture: true, signal: controller.signal, interruptTimeout: 20, killTimeout: 1000 });
    assert.equal(result.code, 130);
    assert.match(result.stdout, /teardown exit/);
  } finally { clearTimeout(timer); }
});

test('subprocess cancellation terminates and reaps the child', async () => {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), 250);
  try {
    const result = await runChild(process.execPath, ['-e', 'setInterval(() => {}, 1000)'], { capture: true, signal: controller.signal });
    assert.equal(result.code, 130);
  } finally { clearTimeout(timer); }
});

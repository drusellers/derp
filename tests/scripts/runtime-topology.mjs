// Requires a built derp-runtime:dev image and Docker Compose. Creates/deletes only a unique validation project.
import { execFileSync } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import assert from 'node:assert/strict';

const project = `derp-runtime-validation-${randomUUID().replaceAll('-', '').slice(0, 10)}`;
const files = ['-f', 'compose.runtime.yml', '-f', 'tests/scripts/compose.runtime-validation.yml', '-p', project];
const docker = (...args) => execFileSync('docker', args, { encoding: 'utf8', maxBuffer: 8 * 1024 * 1024 });
const dc = (...args) => docker('compose', ...files, ...args).trim();
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
const states = ['Pending', 'Running', 'Succeeded', 'Failed', 'Cancelled', 'Interrupted'];
const state = x => typeof x === 'number' ? states[x] : x;
async function until(action, description, seconds = 40) {
  const end = Date.now() + seconds * 1000;
  while (Date.now() < end) { if (await action()) return; await sleep(200); }
  throw new Error(`Timed out: ${description}`);
}
const address = service => `http://${dc('port', service, '8080')}`;
function session(url) {
  let cookie = '', token;
  async function request(path, body, method = body ? 'POST' : 'GET') {
    const response = await fetch(url + path, { method, body: body ? JSON.stringify(body) : undefined,
      headers: { 'Content-Type': 'application/json', ...(cookie ? { Cookie: cookie } : {}), ...(token ? { 'X-CSRF-TOKEN': token } : {}) } });
    const cookies = response.headers.getSetCookie?.() ?? [];
    if (cookies.length) cookie = cookies.map(c => c.split(';')[0]).join('; ');
    const text = await response.text();
    assert.ok(response.ok, `${method} ${path}: ${response.status} ${text.slice(0, 1000)}`);
    return text ? JSON.parse(text).data : null;
  }
  return { request, async init() { token = (await request('/api/antiforgery')).requestToken; } };
}
async function ready(url) {
  await until(async () => { try { return (await fetch(url + '/readyz')).ok; } catch { return false; } }, `readiness ${url}`);
}
async function create(api, name, delay = 0, enabled = false, misfirePolicy = 0) {
  const id = randomUUID();
  await api.request('/api/jobs/schedules', { id, jobKey: 'scheduling.diagnostic', name, cronExpression: '0/5 * * * * ?',
    timeZoneId: 'UTC', isEnabled: enabled, companyId: null, parameters: { delaySeconds: delay }, misfirePolicy });
  return id;
}
const run = (api, id, requestId = randomUUID()) => api.request(`/api/jobs/schedules/${id}/run`, { scheduleId: id, requestId });
const execution = (api, id) => api.request(`/api/jobs/executions/${id}`);
async function succeeded(api, id, seconds = 40) {
  await until(async () => { const e = await execution(api, id); assert.notEqual(state(e.status), 'Failed', e.errorMessage); return state(e.status) === 'Succeeded'; }, `execution ${id}`, seconds);
}
const history = async (api, scheduleId) => (await api.request(`/api/jobs/executions?scheduleId=${scheduleId}`)).rows;
function assertSameImage() {
  const image = docker('image', 'inspect', 'derp-runtime:dev', '--format', '{{.Id}}').trim();
  for (const service of ['ui', 'api', 'scheduler', 'events'])
    for (const id of dc('ps', '-q', service).split('\n').filter(Boolean))
      assert.equal(docker('inspect', id, '--format', '{{.Image}}').trim(), image, service);
}

console.log(`Isolated validation project: ${project}`);
try {
  dc('up', '-d', 'postgres');
  dc('--profile', 'migrate', 'run', '--rm', '-T', 'migrate');
  dc('exec', '-T', 'postgres', 'psql', '-U', 'derp', '-d', 'derp_runtime', '-v', 'ON_ERROR_STOP=1', '-c', `
    CREATE ROLE runtime_validator LOGIN PASSWORD 'local-validation-only';
    GRANT CONNECT ON DATABASE derp_runtime TO runtime_validator;
    DO $$ DECLARE ns record; t record; BEGIN
      FOR ns IN SELECT nspname FROM pg_namespace WHERE nspname !~ '^pg_' AND nspname <> 'information_schema' LOOP
        EXECUTE format('GRANT USAGE ON SCHEMA %I TO runtime_validator',ns.nspname);
        EXECUTE format('GRANT USAGE,SELECT ON ALL SEQUENCES IN SCHEMA %I TO runtime_validator',ns.nspname);
      END LOOP;
      FOR t IN SELECT schemaname,tablename FROM pg_tables WHERE schemaname !~ '^pg_' AND schemaname <> 'information_schema' LOOP
        EXECUTE format('GRANT SELECT ON %I.%I TO runtime_validator',t.schemaname,t.tablename);
        IF t.tablename <> '__EFMigrationsHistory' THEN
          EXECUTE format('GRANT INSERT,UPDATE,DELETE ON %I.%I TO runtime_validator',t.schemaname,t.tablename);
        END IF;
      END LOOP;
    END $$;`);
  assert.equal(dc('exec','-T','postgres','psql','-U','derp','-d','derp_runtime','-Atc',
    "SELECT has_database_privilege('runtime_validator','derp_runtime','CREATE'),has_schema_privilege('runtime_validator','runtime','CREATE')"),'f|f');
  console.log('Runtime credentials have DML authority but no database/schema CREATE privilege.');
  dc('--profile', 'combined', 'up', '-d', '--no-build', 'all');
  const combinedUrl = address('all'); await ready(combinedUrl);
  const combined = session(combinedUrl); await combined.init();
  const diagnostic = await create(combined, 'Topology diagnostic');
  const initial = await run(combined, diagnostic); await succeeded(combined, initial.executionId);
  dc('run', '--rm', '-T', '--no-deps', '--entrypoint', 'dotnet', 'all', '/app/cli/DERP.CLI.dll', '--actor', 'topology-test', '--json', 'customer', 'create', '--name', 'Topology customer');
  assert.ok((await (await fetch(combinedUrl + '/master-data/customers')).text()).includes('Topology customer'));
  console.log('Combined roles: diagnostic executed and shared customer workflow rendered.');
  dc('stop', 'all');

  dc('--profile', 'split', 'up', '-d', '--no-build', 'ui', 'api');
  const uiUrl = address('ui'), apiUrl = address('api'); await ready(uiUrl); await ready(apiUrl);
  const api = session(apiUrl); await api.init();
  assert.equal((await fetch(uiUrl + '/api/jobs/schedules')).status, 404);
  assert.equal((await fetch(apiUrl + '/administration/runtime')).status, 404);
  assert.ok((await (await fetch(uiUrl + '/master-data/customers')).text()).includes('Topology customer'));
  const requestId = randomUUID(); const queued = await run(api, diagnostic, requestId);
  assert.equal((await run(api, diagnostic, requestId)).executionId, queued.executionId);
  await sleep(600); assert.equal(state((await execution(api, queued.executionId)).status), 'Pending');
  console.log('Split UI/API: durable deduplicated request remains Pending without a scheduler.');

  dc('--profile', 'split', 'up', '-d', '--no-build', '--scale', 'scheduler=2', 'scheduler', 'events');
  assertSameImage(); await succeeded(api, queued.executionId);
  for (const service of ['scheduler', 'events']) {
    for (const id of dc('ps', '-q', service).split('\n').filter(Boolean)) {
      const ports = JSON.parse(docker('inspect', id))[0].NetworkSettings.Ports ?? {};
      assert.ok(Object.values(ports).every(value => !value?.length), `${service} must not publish a port`);
    }
    let refused = false;
    try { dc('exec', '-T', service, 'curl', '-fsS', '--max-time', '2', 'http://localhost:8080/livez'); }
    catch (error) { refused = error.status === 7; }
    assert.ok(refused, `${service} must not listen on inherited ASP.NET port 8080`);
  }
  const serial = await create(api, 'No overlap', 2);
  const runs = await Promise.all([run(api, serial), run(api, serial)]);
  await Promise.all(runs.map(r => succeeded(api, r.executionId)));
  const serialRows = (await history(api, serial)).sort((a,b) => Date.parse(a.startedAt)-Date.parse(b.startedAt));
  assert.equal(serialRows.length, 2);
  assert.ok(Date.parse(serialRows[0].completedAt) <= Date.parse(serialRows[1].startedAt), 'Same schedule overlapped');
  console.log('Two scheduler processes: queued requests processed once and same-schedule executions serialized.');

  const interrupt = await create(api, 'Hard-kill recovery', 30);
  const interrupted = await run(api, interrupt);
  let running;
  await until(async () => { running = await execution(api, interrupted.executionId); return state(running.status) === 'Running'; }, 'claim before hard kill');
  const killed = dc('ps', '-q', 'scheduler').split('\n').find(id => running.runtimeInstanceId.startsWith(JSON.parse(docker('inspect', id))[0].Config.Hostname + '-'));
  assert.ok(killed, 'Could not identify owning scheduler container');
  docker('kill', '--signal=KILL', killed);
  await until(async () => state((await execution(api, interrupted.executionId)).status) === 'Interrupted', 'Quartz conservative recovery', 100);
  assert.equal((await history(api, interrupt)).length, 1, 'Interrupted work was replayed');
  docker('start', killed);
  const afterRecovery = await run(api, diagnostic); await succeeded(api, afterRecovery.executionId);
  console.log('Hard kill: interrupted evidence retained, no automatic business replay, future work resumes.');

  const skip = await create(api, 'Skip misfires', 0, true, 0);
  const fireOnce = await create(api, 'Fire once misfires', 0, true, 1);
  await until(async () => (await history(api, skip)).some(e => state(e.status) === 'Succeeded') &&
    (await history(api, fireOnce)).some(e => state(e.status) === 'Succeeded'), 'cron activation');
  dc('stop', 'scheduler');
  const offline = Date.now(); await sleep(12000);
  const restart = Date.now(); dc('--profile', 'split', 'up', '-d', '--no-build', '--scale', 'scheduler=2', 'scheduler');
  await until(async () => (await history(api, skip)).some(e => Date.parse(e.startedAt) >= restart && state(e.status) === 'Succeeded') &&
    (await history(api, fireOnce)).some(e => Date.parse(e.startedAt) >= restart && state(e.status) === 'Succeeded'), 'cron after restart');
  const skipped = (await history(api, skip)).filter(e => Date.parse(e.startedAt) >= restart);
  assert.ok(skipped.every(e => Date.parse(e.scheduledAt) >= restart - 2500), 'Skip caught up an occurrence older than the configured misfire grace');
  assert.ok((await history(api, fireOnce)).filter(e => Date.parse(e.startedAt) >= restart).length <= 4, 'FireOnce expanded an unbounded backlog');
  assert.ok(restart - offline >= 12000);
  await sleep(6500);
  const instances = (await api.request('/api/runtime/instances')).rows;
  assert.ok(instances.some(i => !i.available), 'Expired process lifetimes must be unavailable');
  for (const role of ['ui', 'api', 'scheduler', 'events']) assert.ok(instances.some(i => i.available && i.activeRoles.includes(role)), role);
  console.log('Restart/misfires/heartbeats: Skip has no backlog, FireOnce is bounded, stopped lifetimes expire, all roles are available.');
  const outageSchedule = await create(api, 'Database outage outcome', 30);
  const outage = await run(api, outageSchedule);
  await until(async () => state((await execution(api, outage.executionId)).status) === 'Running', 'claim before database loss');
  dc('stop', 'postgres');
  await sleep(12000); // Exceed the ownership observation interval and fail terminal persistence.
  dc('start', 'postgres');
  await ready(apiUrl); await ready(uiUrl);
  await until(async () => ['Interrupted', 'Cancelled'].includes(state((await execution(api, outage.executionId)).status)),
    'database-loss outcome recovery', 100);
  assert.equal((await history(api, outageSchedule)).length, 1, 'Database recovery replayed ambiguous business work');
  await succeeded(api, (await run(api, outageSchedule)).executionId, 60);
  console.log('Database outage: ambiguous outcome retained without replay; native ownership reconciliation and later work recover.');
  console.log('Runtime topology validation passed.');
} finally {
  assert.match(project, /^derp-runtime-validation-[a-f0-9]{10}$/);
  dc('--profile', 'combined', '--profile', 'split', '--profile', 'migrate', 'down', '--volumes', '--remove-orphans');
}

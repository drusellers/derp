import { spawn } from 'node:child_process';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { browserSpecs, lanes, validateManifest } from './browser-suite-manifest.ts';

const directory = dirname(fileURLToPath(import.meta.url));
const cli = fileURLToPath(new URL('./node_modules/@playwright/test/cli.js', import.meta.url));
const valueOptions = new Set(['--project', '--grep', '-g', '--grep-invert', '--timeout', '--global-timeout', '--retries', '--repeat-each', '--max-failures', '--trace', '--reporter']);
const flagOptions = new Set(['--headed', '--debug', '--forbid-only', '--quiet', '-x']);

export function parseArguments(args) {
  const forwarded = [];
  const discovery = [];
  let workers = 4;
  let list = false;
  let debug = false;
  for (let index = 0; index < args.length; index++) {
    const argument = args[index];
    const equals = argument.indexOf('=');
    let option = argument;
    let value;
    if (equals !== -1) {
      option = argument.slice(0, equals);
      value = argument.slice(equals + 1);
    }
    if (option === '-g') option = '--grep';
    if (option === '--list' && equals === -1) { list = true; continue; }
    if (option === '--workers' || option === '-j' || valueOptions.has(option)) {
      if (value === undefined) value = args[++index];
      if (!value || (value.startsWith('-') && equals === -1)) throw new Error(`${option} requires a value (use = for values starting with '-').`);
      if (option === '--workers' || option === '-j') {
        if (!/^[1-9]\d*$/.test(value)) throw new Error('--workers must be a positive integer.');
        workers = Number(value);
        if (!Number.isSafeInteger(workers)) throw new Error('--workers is too large.');
      } else {
        forwarded.push(`${option}=${value}`);
        // Discovery is selection only: no inspector, reporting destination or execution controls.
        if (['--project', '--grep', '-g', '--grep-invert'].includes(option)) discovery.push(`${option}=${value}`);
      }
      continue;
    }
    if (flagOptions.has(option) && equals === -1) {
      forwarded.push(argument);
      if (option === '--debug') debug = true;
      continue;
    }
    if (argument.startsWith('-')) throw new Error(`Unsupported browser-runner option: ${argument}. Use --help for supported options.`);
    forwarded.push(argument);
    discovery.push(argument);
  }
  if (debug) workers = 1;
  return { forwarded, discovery, workers, list };
}

export function selectedSpecs(report) {
  const files = new Set();
  function visit(suite) {
    for (const spec of suite.specs ?? []) files.add(spec.file.replaceAll('\\', '/'));
    for (const child of suite.suites ?? []) visit(child);
  }
  visit(report);
  if (report.errors?.length) throw new Error(report.errors.map(error => error.message).join('\n'));
  if (files.size === 0) throw new Error('No tests matched the browser selection.');
  for (const file of files) {
    if (!browserSpecs.some(spec => spec.file === file)) throw new Error(`Unclassified selected browser spec: ${file}`);
  }
  return browserSpecs.filter(spec => files.has(spec.file));
}

export function requireDisposableDatabase(specs, env) {
  if (!specs.some(spec => spec.requiresDatabase)) return;
  if (!env.ConnectionStrings__Derp?.trim() || env.DERP_BROWSER_DISPOSABLE !== '1') {
    throw new Error('Database-backed browser tests require ConnectionStrings__Derp pointing to a migrated disposable database and DERP_BROWSER_DISPOSABLE=1. Working company data is not safe. See docs/browser-testing.md.');
  }
}

// A detached POSIX process group lets cancellation reach Playwright's host/browser descendants.
export function runChild(command, args, { cwd = directory, env = process.env, capture = false, signal, interruptTimeout = 5000, killTimeout = 10000 } = {}) {
  return new Promise((resolveResult, reject) => {
    if (signal?.aborted) { resolveResult({ code: 130, stdout: '' }); return; }
    const grouped = process.platform !== 'win32';
    const child = spawn(command, args, { cwd, env, detached: grouped, stdio: ['inherit', 'pipe', 'pipe'] });
    let stdout = '';
    let interruptTimer;
    let killTimer;
    function kill(childSignal) {
      try {
        if (grouped) process.kill(-child.pid, childSignal);
        else child.kill(childSignal);
      } catch (error) { if (error.code !== 'ESRCH') throw error; }
    }
    function abort() {
      // Notify the coordinator only: signaling workers as well can race its teardown.
      child.kill('SIGINT');
      // A second interrupt cancels stuck Playwright worker teardown while still
      // allowing its exit handlers to terminate detached webServer/browser groups.
      interruptTimer = setTimeout(() => child.kill('SIGINT'), interruptTimeout);
      killTimer = setTimeout(() => kill('SIGKILL'), killTimeout);
      interruptTimer.unref();
      killTimer.unref();
    }
    signal?.addEventListener('abort', abort, { once: true });
    child.stdout.on('data', data => {
      if (capture) stdout += data;
      else process.stdout.write(data);
    });
    child.stderr.on('data', data => process.stderr.write(data));
    function cleanup() {
      clearTimeout(interruptTimer);
      clearTimeout(killTimer);
      signal?.removeEventListener('abort', abort);
    }
    child.on('error', error => { cleanup(); reject(error); });
    child.on('close', code => {
      cleanup();
      if (signal?.aborted) code = 130;
      resolveResult({ code: code ?? 1, stdout });
    });
  });
}

export async function executeLanes(options, specs, { env = process.env, invoke = runChild, signal, log = console.log } = {}) {
  requireDisposableDatabase(specs, env);
  const results = [];
  let failed = false;
  for (const lane of lanes) {
    if (signal?.aborted) return { code: 130, results };
    if (!specs.some(spec => spec.lane === lane)) continue;
    let workers = 1;
    if (lane === 'safe') workers = options.workers;
    log(`\nBrowser lane: ${lane} (${workers} workers)`);
    let noServer = '0';
    if (specs.filter(spec => spec.lane === lane).every(spec => !spec.requiresDatabase)) noServer = '1';
    const started = performance.now();
    const result = await invoke(process.execPath, [cli, 'test', ...options.forwarded, `--workers=${workers}`], {
      env: {
        ...env,
        DERP_BROWSER_RUNNER: '1',
        DERP_BROWSER_LANE: lane,
        DERP_BROWSER_NO_SERVER: noServer,
        PLAYWRIGHT_JSON_OUTPUT_NAME: resolve(directory, `test-results/${lane}/results.json`),
        PLAYWRIGHT_JSON_OUTPUT_FILE: resolve(directory, `test-results/${lane}/results.json`),
        PLAYWRIGHT_HTML_OUTPUT_DIR: resolve(directory, `playwright-report/${lane}`),
        PLAYWRIGHT_BLOB_OUTPUT_DIR: resolve(directory, `test-results/${lane}/blob`),
        PLAYWRIGHT_BLOB_OUTPUT_FILE: resolve(directory, `test-results/${lane}/blob/report.zip`),
      },
      signal,
    });
    results.push({ lane, workers, code: result.code, durationMs: Math.round(performance.now() - started) });
    if (result.code !== 0) failed = true;
    if (signal?.aborted) return { code: 130, results };
  }
  let code = 0;
  if (failed) code = 1;
  return { code, results };
}

async function main() {
  if (process.argv.slice(2).includes('--help')) {
    console.log('Usage: npm run test:browser -- [file filters] [--project=oms --project=pms] [--workers=4] [--list]\nSupported: --grep/-g, --grep-invert, --headed, --debug, --trace, --timeout, --global-timeout, --max-failures/-x, --retries, --repeat-each, --forbid-only, --quiet, --reporter.\nLanes are always exclusive; --workers applies only to safe files. See docs/browser-testing.md.');
    return;
  }
  validateManifest();
  const options = parseArguments(process.argv.slice(2));
  const controller = new AbortController();
  let interrupted = 0;
  const onInt = () => { interrupted = 130; controller.abort(); };
  const onTerm = () => { interrupted = 143; controller.abort(); };
  process.once('SIGINT', onInt);
  process.once('SIGTERM', onTerm);
  try {
    const discoveryEnv = { ...process.env, DERP_BROWSER_RUNNER: '1', DERP_BROWSER_LANE: 'all' };
    // A caller's reporter paths must not redirect the captured inventory to a file.
    for (const key of Object.keys(discoveryEnv)) {
      if (key.startsWith('PLAYWRIGHT_JSON_OUTPUT_')) delete discoveryEnv[key];
    }
    const discovered = await runChild(process.execPath, [cli, 'test', ...options.discovery, '--list', '--reporter=json'], {
      env: discoveryEnv, capture: true, signal: controller.signal,
    });
    if (discovered.code !== 0) {
      let message = discovered.stdout;
      try {
        const failedReport = JSON.parse(discovered.stdout);
        if (failedReport.errors?.length) message = failedReport.errors.map(error => error.message).join('\n') + '\n';
      } catch { /* Non-JSON startup errors are already human-readable. */ }
      process.stderr.write(message);
      process.exitCode = interrupted || discovered.code;
      return;
    }
    const report = JSON.parse(discovered.stdout);
    const specs = selectedSpecs(report);
    if (options.list) {
      // Return the original Playwright inventory once, including project identities.
      console.log(JSON.stringify(report, null, 2));
      return;
    }
    const result = await executeLanes(options, specs, { signal: controller.signal });
    if (interrupted) result.code = interrupted;
    mkdirSync(resolve(directory, 'test-results'), { recursive: true });
    writeFileSync(resolve(directory, 'test-results/browser-run.json'), JSON.stringify(result, null, 2) + '\n');
    console.log('\nBrowser lane summary:', result.results);
    process.exitCode = interrupted || result.code;
  } finally {
    process.removeListener('SIGINT', onInt);
    process.removeListener('SIGTERM', onTerm);
  }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main().catch(error => { console.error(error.message); process.exitCode = 1; });
}

// Bounded VSTest processes avoid accumulating hundreds of independent WebApplicationFactory lifetimes.
// Run after dotnet build. Optional --resume <blame-sequence.xml> --failed-log <console.log> rechecks
// unfinished/new/failed methods without discarding any remaining parameterized cases.
import { execFileSync, spawn } from 'node:child_process';
import { readFileSync, createWriteStream, mkdtempSync } from 'node:fs';
import { join } from 'node:path';
import { tmpdir } from 'node:os';
import assert from 'node:assert/strict';
const assembly = 'tests/DERP.Web.Tests/bin/Debug/net10.0/DERP.Web.Tests.dll';
const directory = mkdtempSync(join(tmpdir(), 'derp-web-regression-'));
const list = join(directory, 'tests.list');
execFileSync('dotnet', ['vstest', assembly, '/ListFullyQualifiedTests', '/ListTestsTargetPath:' + list], { stdio: 'inherit' });
const tests = readFileSync(list, 'utf8').split(/\r?\n/).filter(line => line.startsWith('DERP.Web.Tests.'));
const method = name => name.split('(')[0];
const args = process.argv.slice(2);
const value = flag => { const i = args.indexOf(flag); return i < 0 ? null : args[i + 1]; };
const decode = text => text.replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&amp;/g, '&');
let completed = new Set(), failures = new Set();
if (value('--resume')) {
  const sequence = readFileSync(value('--resume'), 'utf8');
  for (const row of sequence.matchAll(/<Test\b[^>]*>/g))
    if (/Completed="True"/i.test(row[0])) completed.add(decode(row[0].match(/\bName="([^"]*)"/)[1]));
  assert.ok(value('--failed-log'), 'Resume requires the failed-test log, not just Completed flags.');
  for (const row of readFileSync(value('--failed-log'), 'utf8').matchAll(/^\s+Failed\s+([^\s(]+)/gm)) failures.add(row[1]);
}
const allMethods = [...new Set(tests.map(method))];
const selected = allMethods.filter(key => failures.has(key.split('.').at(-1)) || tests.some(test => method(test) === key && !completed.has(test)));
console.log(`Discovered ${tests.length} cases; selecting ${selected.length}/${allMethods.length} methods. Logs: ${directory}`);
let count = 0;
for (let start = 0; start < selected.length; start += 30) {
  const filter = selected.slice(start, start + 30).map(name => 'FullyQualifiedName~' + name).join('|');
  const batch = String(start / 30 + 1).padStart(2, '0');
  const logPath = join(directory, `batch-${batch}.log`);
  console.log(`Batch ${batch} starting; live log: ${logPath}`);
  const log = createWriteStream(logPath);
  const child = spawn('mise', ['run', 'test', '--', 'tests/DERP.Web.Tests', '--no-build', '--filter', filter,
    '--logger', `trx;LogFileName=batch-${batch}.trx`, '--logger', 'console;verbosity=normal', '--results-directory', directory,
    '--blame-hang-timeout', '120s', '--blame-hang-dump-type', 'mini']);
  let tail = '';
  const capture = chunk => { log.write(chunk); tail = (tail + chunk.toString()).slice(-12000); };
  child.stdout.on('data', capture); child.stderr.on('data', capture);
  const began = Date.now();
  const progress = setInterval(() => console.log(`Batch ${batch} active for ${Math.round((Date.now()-began)/1000)}s; watchdog is 120s of test inactivity.`), 15000);
  const stop = () => child.kill('SIGTERM');
  process.once('SIGINT', stop); process.once('SIGTERM', stop);
  let status;
  try { status = await new Promise((resolve,reject) => { child.once('error',reject); child.once('close',resolve); }); }
  finally {
    clearInterval(progress); process.removeListener('SIGINT',stop); process.removeListener('SIGTERM',stop);
    await new Promise(resolve => log.end(resolve));
  }
  if (status !== 0) {
    console.error(tail);
    throw new Error(`Web batch ${batch} failed. Inspect ${directory}; no tests are treated as passed by a resume flag.`);
  }
  const trx = readFileSync(join(directory, `batch-${batch}.trx`), 'utf8');
  const rows = [...trx.matchAll(/<UnitTestResult\b[^>]*>/g)];
  assert.ok(rows.length, `No results for batch ${batch}`);
  assert.ok(rows.every(row => /outcome="Passed"/.test(row[0])), `Non-passing result in batch ${batch}`);
  count += rows.length;
  console.log(`Batch ${batch}: ${rows.length} cases passed.`);
}
console.log(`Web batches passed: ${count} case executions across ${selected.length} selected methods (${tests.length} discovered cases).`);

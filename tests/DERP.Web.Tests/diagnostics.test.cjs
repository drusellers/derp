const { test } = require('node:test');
const assert = require('node:assert/strict');
const { timeline, waterfall, poll, render } = require('../../src/hosts/DERP.Web/wwwroot/js/diagnostics.js');
const span = (spanId, parentSpanId, ms, durationMs = 1) =>
    ({ spanId, parentSpanId, startTimeUtc: new Date(ms).toISOString(), durationMs, name: spanId, status: 'Unset' });

test('waterfall orders parents before children and preserves missing parents and zero durations', () => {
    const rows = waterfall({ rootSpanId: 'root', spans: [span('child', 'root', 5, 0), span('root', null, 0, 10), span('orphan', 'missing', 2)] });
    assert.deepEqual(rows.map(s => s.spanId), ['root', 'child', 'orphan']);
    assert.equal(rows[1].depth, 1);
    assert.equal(rows[1].left, 50);
    assert.equal(rows[1].width, 0);
    assert.equal(waterfall({ spans: [] }).length, 0);
});
test('no shell means no automatic retrieval', () => {
    const { readFileSync } = require('node:fs');
    const { runInNewContext } = require('node:vm');
    const source = readFileSync(require.resolve('../../src/hosts/DERP.Web/wwwroot/js/diagnostics.js'), 'utf8');
    runInNewContext(source, {
        document: { readyState: 'complete', getElementById: () => null },
        window: { fetch: () => assert.fail('must not fetch without an enabled shell') }
    });
});
test('malformed cycles cannot hang the waterfall', () => {
    assert.equal(waterfall({ spans: [span('a', 'b', 0), span('b', 'a', 0)] }).length, 2);
});
test('poll transitions from pending to completed using credentialed no-store requests', async () => {
    let calls = 0;
    const actual = await poll('/trace', async (_, options) => {
        assert.equal(options.credentials, 'same-origin');
        assert.equal(options.cache, 'no-store');
        return ++calls === 1 ? { status: 202 } : { status: 200, json: async () => ({ completed: true }) };
    }, async () => {}, new AbortController().signal);
    assert.equal(actual.completed, true);
    assert.equal(calls, 2);
});
test('polling is bounded, stops on denial, and does not fetch after cancellation', async () => {
    let calls = 0;
    await assert.rejects(poll('/', async () => { calls++; return { status: 202 }; }, async () => {}, new AbortController().signal));
    assert.equal(calls, 20);
    calls = 0;
    await assert.rejects(poll('/', async () => { calls++; return { status: 404 }; }, async () => {}, new AbortController().signal));
    assert.equal(calls, 1);
    const abort = new AbortController();
    abort.abort();
    assert.equal(await poll('/', () => assert.fail(), async () => {}, abort.signal), null);
});
function renderer() {
    const nodes = [], slots = new Map();
    const element = () => ({
        style: {}, dataset: {}, attributes: {}, events: {}, children: [], textContent: '', hidden: false,
        setAttribute(key, value) { this.attributes[key] = value; },
        addEventListener(key, value) { this.events[key] = value; },
        append(...values) { this.children.push(...values); },
        replaceChildren() { this.children = []; }
    });
    const shell = { querySelector(key) { if (!slots.has(key)) slots.set(key, element()); return slots.get(key); } };
    let copied;
    const document = {
        createElement: () => { const node = element(); nodes.push(node); return node; },
        defaultView: { navigator: { clipboard: { async writeText(value) { copied = value; } } } }
    };
    return { shell, document, nodes, get: key => shell.querySelector('[data-diagnostic-' + key + ']'), copied: () => copied };
}
test('render uses textContent and provides aligned ticks, grid lines, and real span categories', () => {
    const app = renderer();
    render(app.shell, { screenKey: '<img src=x>', traceId: 'trace', truncated: true, spans: [span('<script>', 'missing', 0, 0)] }, app.document);
    assert.match(app.get('summary').textContent, /<img src=x>/);
    assert.match(app.get('status').textContent, /limit reached/);
    assert.equal(app.get('waterfall').hidden, false);
    assert.equal(app.get('axis').children.length, 5);
    assert.deepEqual(app.get('axis').children.map(n => n.style.insetInlineStart), app.get('grid').children.map(n => n.style.insetInlineStart));
    assert.ok(app.nodes.some(n => n.textContent.includes('<script>')));
    assert.ok(app.nodes.every(n => !Object.hasOwn(n, 'innerHTML')));
});
test('selection exposes exact raw span metadata, switches between spans, and can be closed', async () => {
    const app = renderer();
    const root = { ...span('root', null, 0, 20), name: 'HTTP request' };
    const db = { ...span('db', 'root', 5, 10), name: 'db.customer.get', tags: { 'screen.key': '<unsafe>' } };
    const failed = { ...span('failed', 'root', 15, 1), name: 'screen.render', status: 'Error' };
    render(app.shell, { screenKey: 'sales.customers.detail', traceId: 'trace', rootSpanId: 'root', spans: [root, db, failed] }, app.document);
    const buttons = app.nodes.filter(n => n.className === 'diagnostics-row');
    assert.deepEqual(buttons.map(n => n.dataset.kind), ['request', 'data', 'error']);
    buttons[1].events.click();
    assert.equal(app.get('detail').hidden, false);
    assert.equal(buttons[1].attributes['aria-expanded'], 'true');
    assert.equal(app.get('detail-name').textContent, 'db.customer.get');
    assert.ok(app.get('detail-values').children.some(n => n.textContent === '<unsafe>'));
    buttons[2].events.click();
    assert.equal(buttons[1].attributes['aria-expanded'], 'false');
    assert.equal(buttons[2].attributes['aria-expanded'], 'true');
    buttons[2].events.click();
    assert.equal(app.get('detail').hidden, true);
    await app.get('copy').onclick();
    assert.match(app.copied(), /Trace ID: trace/);
    assert.match(app.copied(), /  db.customer.get · \+5 ms · 10 ms/);
    app.document.defaultView.navigator.clipboard = undefined;
    await app.get('copy').onclick();
    assert.match(app.get('copy-status').textContent, /Copy unavailable/);
});
test('one nice time domain covers the longest span, including children extending beyond the root', () => {
    const trace = { rootSpanId: 'root', spans: [span('root', null, 0, 84), span('late', 'root', 80, 30)] };
    const scale = timeline(trace);
    assert.equal(scale.elapsed, 110);
    assert.deepEqual(scale.ticks, [0, 25, 50, 75, 100]);
    const rows = waterfall(trace);
    assert.equal(rows[0].width, 84 / 110 * 100);
    assert.equal(rows[1].left, 80 / 110 * 100);
    assert.ok(Math.abs(rows[1].width - 30 / 110 * 100) < 1e-9);
});
test('fractional .NET timestamps keep sub-millisecond operations distinct', () => {
    const rows = waterfall({ spans: [
        { ...span('a', null, 0, 0.1), startTimeUtc: '2026-12-02T12:00:00.0001000Z' },
        { ...span('b', 'a', 0, 0.01), startTimeUtc: '2026-12-02T12:00:00.0006000Z' }
    ] });
    assert.ok(rows[1].offset > 0.49 && rows[1].offset < 0.51);
    assert.ok(rows[1].left > rows[0].left);
});
test('deep traces, empty traces and non-finite durations produce bounded valid geometry', () => {
    assert.equal(waterfall({ spans: [] }).length, 0);
    const spans = Array.from({ length: 5000 }, (_, i) => span(String(i), i ? String(i - 1) : null, 0, i ? 0 : 10));
    spans.push(span('invalid', null, 0, NaN));
    const rows = waterfall({ spans });
    assert.equal(rows.length, 5001);
    assert.ok(rows.every(s => Number.isFinite(s.left) && Number.isFinite(s.width) && s.depth <= 12));
});

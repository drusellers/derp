const { test } = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { resolve } = require('node:path');
const { runInNewContext } = require('node:vm');
const source = readFileSync(resolve(__dirname, '../../src/hosts/DERP.Host/wwwroot/js/learning-panel.js'), 'utf8');

function setup({ open = true, count = 1, blocked = false, protocol = 'http:' } = {}) {
    const writes = [];
    const panels = Array.from({ length: count }, () => ({
        open,
        addEventListener(name, handler) {
            assert.equal(name, 'toggle');
            this.toggle = handler;
        }
    }));
    const document = {
        querySelectorAll: selector => {
            assert.equal(selector, '[data-learning-panel]');
            return panels;
        },
        set cookie(value) {
            if (blocked) throw new Error('Cookies blocked');
            writes.push(value);
        }
    };
    runInNewContext(source, { document, window: { location: { protocol } } });
    return { panels, writes };
}

test('initial render and native initial toggle do not overwrite a preference', () => {
    for (const open of [true, false]) {
        const app = setup({ open });
        app.panels[0].toggle();
        assert.deepEqual(app.writes, []);
        assert.equal(app.panels[0].open, open);
    }
});

test('hide and reopen persist the shared preference with a one-year same-site cookie', () => {
    const app = setup();
    const panel = app.panels[0];
    panel.open = false;
    panel.toggle();
    assert.equal(app.writes[0], 'derp.learning=hidden; Path=/; Max-Age=31536000; SameSite=Lax');
    panel.open = true;
    panel.toggle();
    assert.equal(app.writes[1], 'derp.learning=visible; Path=/; Max-Age=31536000; SameSite=Lax');
});

test('HTTPS preferences use Secure', () => {
    const app = setup({ protocol: 'https:' });
    app.panels[0].open = false;
    app.panels[0].toggle();
    assert.match(app.writes[0], /; Secure$/);
});

test('blocked cookies do not prevent local toggling', () => {
    const app = setup({ blocked: true });
    const panel = app.panels[0];
    panel.open = false;
    assert.doesNotThrow(() => panel.toggle());
    assert.equal(panel.open, false);
    panel.open = true;
    assert.doesNotThrow(() => panel.toggle());
    assert.equal(panel.open, true);
});

test('multiple panels synchronize without rewriting cookies for generated toggle events', () => {
    const app = setup({ count: 2 });
    app.panels[0].open = false;
    app.panels[0].toggle();
    assert.equal(app.panels[1].open, false);
    app.panels[1].toggle();
    assert.equal(app.writes.length, 1);
});

test('pages without panels do not write cookies', () => {
    assert.deepEqual(setup({ count: 0 }).writes, []);
});

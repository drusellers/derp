const { test } = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { resolve } = require('node:path');
const { runInNewContext } = require('node:vm');

const source = readFileSync(resolve(__dirname, '../../src/hosts/DERP.Host/wwwroot/js/theme.js'), 'utf8');

function setup({ saved = null, dark = false, blockedStorage = false } = {}) {
    const dataset = {};
    const attributes = {};
    const events = {};
    const toggle = {
        hidden: true,
        setAttribute: (name, value) => { attributes[name] = value; },
        addEventListener: (name, handler) => { events[name] = handler; }
    };
    const media = {
        matches: dark,
        addEventListener: (name, handler) => { events.systemChange = handler; }
    };
    let stored = saved;
    const document = {
        documentElement: { dataset },
        addEventListener: (name, handler) => { events[name] = handler; },
        getElementById: () => toggle
    };
    const window = {
        matchMedia: () => media,
        localStorage: {
            getItem: () => {
                if (blockedStorage) throw new Error('Storage blocked');
                return stored;
            },
            setItem: (key, value) => {
                assert.equal(key, 'derp.theme');
                if (blockedStorage) throw new Error('Storage blocked');
                stored = value;
            }
        }
    };
    runInNewContext(source, { window, document });
    return { dataset, attributes, events, toggle, media, stored: () => stored };
}

test('restores a valid preference before DOMContentLoaded', () => {
    for (const saved of ['light', 'dark']) {
        const app = setup({ saved });
        assert.equal(app.dataset.theme, saved);
        assert.equal(app.toggle.hidden, true);
        app.events.DOMContentLoaded();
        assert.equal(app.attributes['aria-pressed'], String(saved === 'dark'));
        assert.equal(app.attributes.title, saved === 'dark' ? 'Switch to light mode' : 'Switch to dark mode');
        assert.equal(app.toggle.hidden, false);
    }
});

test('follows live system changes until an explicit choice', () => {
    const app = setup();
    app.events.DOMContentLoaded();
    assert.equal(app.attributes['aria-pressed'], 'false');
    app.media.matches = true;
    app.events.systemChange();
    assert.equal(app.attributes['aria-pressed'], 'true');
    assert.equal(app.attributes.title, 'Switch to light mode');
    assert.equal(app.dataset.theme, undefined);
    app.events.click();
    assert.equal(app.dataset.theme, 'light');
    assert.equal(app.stored(), 'light');
    assert.equal(app.attributes.title, 'Switch to dark mode');
    app.events.systemChange();
    assert.equal(app.attributes['aria-pressed'], 'false');
    app.events.click();
    assert.equal(app.dataset.theme, 'dark');
    assert.equal(app.stored(), 'dark');
});

test('ignores invalid persisted values', () => {
    const app = setup({ saved: 'invalid', dark: true });
    assert.equal(app.dataset.theme, undefined);
    app.events.DOMContentLoaded();
    assert.equal(app.attributes['aria-pressed'], 'true');
});

test('storage failure does not break toggling', () => {
    const app = setup({ blockedStorage: true });
    app.events.DOMContentLoaded();
    app.events.click();
    assert.equal(app.dataset.theme, 'dark');
    assert.equal(app.attributes['aria-pressed'], 'true');
    app.events.click();
    assert.equal(app.dataset.theme, 'light');
});

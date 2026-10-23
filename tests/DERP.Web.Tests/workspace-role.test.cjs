const { test } = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { runInNewContext } = require('node:vm');
const source = readFileSync(require('node:path').resolve(__dirname, '../../src/hosts/DERP.Web/wwwroot/js/workspace-role.js'), 'utf8');
test('submits only the dedicated role form on change, never on load', () => {
    let submitted = 0, changed;
    const form = { requestSubmit() { submitted++; } };
    const select = { addEventListener(name, handler) { assert.equal(name, 'change'); changed = handler; } };
    runInNewContext(source, { document: { getElementById: id => id === 'workspace-role-form' ? form : select } });
    assert.equal(submitted, 0);
    changed();
    assert.equal(submitted, 1);
});
test('leaves native submit usable without enhancement', () => {
    for (const value of [null, {}]) {
        runInNewContext(source, { document: { getElementById: () => value } });
    }
});

const { test } = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { runInNewContext } = require('node:vm');
const source = readFileSync(require('node:path').resolve(__dirname, '../../src/hosts/DERP.Host/wwwroot/js/workspace-role.js'), 'utf8');
test('submits only the dedicated role form on change, never on load', () => {
    let submitted = 0, changed;
    const form = { requestSubmit() { submitted++; }, addEventListener(name) { assert.equal(name, 'submit'); } };
    const select = { addEventListener(name, handler) { assert.equal(name, 'change'); changed = handler; } };
    runInNewContext(source, { document: { getElementById: id => id === 'workspace-role-form' ? form : select } });
    assert.equal(submitted, 0);
    changed();
    assert.equal(submitted, 1);
});
test('native role submission preserves the current query and fragment without posting document fields', () => {
    let submit;
    const target = { value: '' };
    const form = { requestSubmit() {}, querySelector: () => target, addEventListener(name, handler) { if (name === 'submit') submit = handler; } };
    const select = { addEventListener() {} };
    runInNewContext(source, {
        document: { getElementById: id => id === 'workspace-role-form' ? form : select },
        window: { location: { pathname: '/master-data/customers/id/detail', search: '?debug&filter=a&filter=b', hash: '#orders' } }
    });
    submit();
    assert.equal(target.value, '/master-data/customers/id/detail?debug&filter=a&filter=b#orders');
});
test('canonical editor return target does not replay a POST handler query when changing roles', () => {
    let submit;
    const target = { value: '/customer/detail/layout', dataset: { canonicalReturnUrl: 'true' } };
    const form = { requestSubmit() {}, querySelector: () => target, addEventListener(name, handler) { if (name === 'submit') submit = handler; } };
    runInNewContext(source, {
        document: { getElementById: id => id === 'workspace-role-form' ? form : { addEventListener() {} } },
        window: { location: { pathname: '/customer/detail/layout', search: '?handler=Change', hash: '#widgets' } }
    });
    submit();
    assert.equal(target.value, '/customer/detail/layout#widgets');
});
test('uses rich option children only for customizable rendering and keeps native labels elsewhere', () => {
    for (const appearance of ['base-select', 'auto']) {
        let removed = 0;
        const form = { requestSubmit() {}, addEventListener() {} };
        const select = { addEventListener() {}, options: [{ removeAttribute(name) { assert.equal(name, 'label'); removed++; } }] };
        runInNewContext(source, {
            document: { getElementById: id => id === 'workspace-role-form' ? form : select },
            getComputedStyle: () => ({ appearance })
        });
        assert.equal(removed, appearance === 'base-select' ? 1 : 0);
    }
});
test('hides Apply only after change submission is wired', () => {
    const apply = { hidden: false }; let wired = false;
    const form = { requestSubmit() {}, addEventListener() {}, querySelector(selector) {
        assert.equal(selector, '[data-role-apply]'); assert.equal(wired, true); return apply;
    } };
    const select = { addEventListener(name) { assert.equal(name, 'change'); wired = true; } };
    runInNewContext(source, { document: { getElementById: id => id === 'workspace-role-form' ? form : select } });
    assert.equal(apply.hidden, true);
});
test('leaves native submit usable without enhancement', () => {
    for (const value of [null, {}]) {
        runInNewContext(source, { document: { getElementById: () => value } });
    }
});

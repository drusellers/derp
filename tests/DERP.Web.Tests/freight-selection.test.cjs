const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');

function option(value, carrier, charge, timing) {
    return { value, dataset: { carrier, charge, timing }, cloneNode() { return option(value, carrier, charge, timing); } };
}

test('carrier changes filter levels, clear a foreign selection, and render charge/timing as text', () => {
    const events = {};
    const charge = { textContent: '' };
    const service = {
        value: 'three-day',
        options: [option(''), option('one-day', 'demo-express', '30.00 USD', '1 calendar days'),
            option('three-day', 'demo-express', '10.00 USD', '3 calendar days'),
            option('first-class', 'demo-postal', '5.00 USD', 'No promised delivery date')],
        get selectedOptions() { return this.options.filter(o => o.value === this.value); },
        replaceChildren(...options) { this.options = options; },
        addEventListener(event, handler) { events['service-' + event] = handler; },
    };
    const carrier = {
        value: 'demo-express',
        closest() { return { querySelector: selector => selector === '[data-freight-service]' ? service : charge }; },
        addEventListener(event, handler) { events['carrier-' + event] = handler; },
    };
    const source = fs.readFileSync(path.join(__dirname, '../../src/hosts/DERP.Host/wwwroot/js/freight-selection.js'), 'utf8');
    vm.runInNewContext(source, { document: { querySelectorAll: () => [carrier] } });
    assert.deepEqual(service.options.map(o => o.value), ['', 'one-day', 'three-day']);
    assert.equal(service.value, 'three-day');
    assert.match(charge.textContent, /10.00 USD per order/);
    carrier.value = 'demo-postal';
    events['carrier-change']();
    assert.deepEqual(service.options.map(o => o.value), ['', 'first-class']);
    assert.equal(service.value, '');
    assert.doesNotMatch(charge.textContent, /10.00/);
    service.value = 'first-class';
    events['service-change']();
    assert.match(charge.textContent, /5.00 USD per order/);
    assert.match(charge.textContent, /No promised delivery date/);
    carrier.value = '';
    events['carrier-change']();
    assert.deepEqual(service.options.map(o => o.value), ['']);
    assert.equal(service.value, '');
});

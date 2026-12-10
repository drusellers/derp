const { test } = require('node:test');
const assert = require('node:assert/strict');
const { resizedSpan, beforePoint } = require('../../src/hosts/DERP.Host/wwwroot/js/layout-editor.js');

test('width snaps to twelve-column tracks including the gap', () => {
    assert.equal(resizedSpan(12, -306, 604, 8), 6);
    assert.equal(resizedSpan(6, 22, 604, 8), 6);
    assert.equal(resizedSpan(6, 26, 604, 8), 7);
    assert.equal(resizedSpan(6, -26, 604, 8), 5);
});
test('resizing is bounded and fits an explicit column start', () => {
    assert.equal(resizedSpan(6, -10000, 604, 8), 1);
    assert.equal(resizedSpan(6, 10000, 604, 8), 12);
    assert.equal(resizedSpan(4, 10000, 604, 8, 5), 5);
});
test('small touch layouts use their own region track width', () => {
    assert.equal(resizedSpan(12, -114, 220, 8), 6);
    assert.equal(resizedSpan(6, 19, 220, 8), 7);
});
test('drop order follows vertical rows and horizontal position within a row', () => {
    const rect = { top: 100, bottom: 200, left: 20, width: 200, height: 100 };
    assert.equal(beforePoint(180, 110, rect), true);
    assert.equal(beforePoint(30, 150, rect), true);
    assert.equal(beforePoint(180, 150, rect), false);
    assert.equal(beforePoint(30, 190, rect), false);
});

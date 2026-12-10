const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

function fixture() {
    const selector = { value: "FIRST", addEventListener(_, fn) { this.change = fn; } };
    const untouched = { value: "5", dataset: { buyerEdited: "false" }, addEventListener(_, fn) { this.input = fn; } };
    const override = { value: "7.25", dataset: { buyerEdited: "true" }, addEventListener(_, fn) { this.input = fn; } };
    const notice = { textContent: "" };
    const document = {
        querySelector: query => query.includes("selector") ? selector : notice,
        getElementById: () => ({ textContent: JSON.stringify({ FIRST: 5, SECOND: 0 }) }),
        querySelectorAll: () => [untouched, override]
    };
    vm.runInNewContext(fs.readFileSync(path.join(__dirname, "../../src/hosts/DERP.Host/wwwroot/js/supplier-prices.js"), "utf8"), { document });
    return { selector, untouched, override, notice };
}

test("vendor changes apply explicit zero defaults without overwriting buyer costs", () => {
    const f = fixture();
    f.selector.value = "SECOND";
    f.selector.change();
    assert.equal(f.untouched.value, 0);
    assert.equal(f.override.value, "7.25");
    assert.match(f.notice.textContent, /Manually edited costs were kept/);
});

test("typing an explicit zero makes it a buyer override across source changes", () => {
    const f = fixture();
    f.untouched.value = "0";
    f.untouched.input();
    f.selector.value = "SECOND";
    f.selector.change();
    f.selector.value = "FIRST";
    f.selector.change();
    assert.equal(f.untouched.value, "0");
});

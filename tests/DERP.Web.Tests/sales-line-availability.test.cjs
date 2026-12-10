const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const script = fs.readFileSync(path.join(__dirname,
    "../../src/hosts/DERP.Host/wwwroot/js/sales-line-availability.js"), "utf8");
function fixture(atpNow = "2") {
    const item = {
        selectedOptions: [{ dataset: { availability: "10 EA on hand", atpNow,
            atpDates: JSON.stringify([{ Date: "2026-11-02", Quantity: 8 }]) } }],
        addEventListener(_, handler) { this.change = handler; }
    };
    const quantity = { value: "1", addEventListener(_, handler) { this.input = handler; } };
    const summary = { textContent: "" };
    vm.runInNewContext(script, { document: { getElementById(id) {
        return ({ "add-line-item": item, "add-line-quantity": quantity, "add-line-availability": summary })[id];
    } } });
    return { item, quantity, summary };
}
test("shows current ATP then the first receipt date covering the requested quantity", () => {
    const { quantity, summary } = fixture();
    assert.match(summary.textContent, /available to promise now/);
    quantity.value = "5"; quantity.input();
    assert.match(summary.textContent, /after receipt on 2026-11-02/);
    quantity.value = "9"; quantity.input();
    assert.match(summary.textContent, /not covered/);
});
test("zero ATP differs from unknown; clearing selection clears summary", () => {
    assert.match(fixture("0").summary.textContent, /after receipt/);
    const { item, summary } = fixture("");
    assert.match(summary.textContent, /ATP unknown/);
    item.selectedOptions = [{ dataset: {} }]; item.change();
    assert.equal(summary.textContent, "");
});
test("invalid quantity is not promised and non-draft pages are safe", () => {
    const { quantity, summary } = fixture();
    quantity.value = "-1"; quantity.input();
    assert.equal(summary.textContent, "10 EA on hand");
    vm.runInNewContext(script, { document: { getElementById() { return null; } } });
});

const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

function fixture(value = "") {
    const item = {
        selectedOptions: [{ dataset: { unitPrice: "12.3456" } }],
        addEventListener(_, handler) { this.change = handler; }
    };
    const price = { value };
    const document = {
        getElementById(id) {
            if (id === "add-line-item") return item;
            return price;
        }
    };
    vm.runInNewContext(fs.readFileSync(path.join(__dirname,
        "../../src/hosts/DERP.Host/wwwroot/js/sales-line-prices.js"), "utf8"), { document });
    return { item, price };
}

test("selecting an item fills its standard price and replaces the previous price", () => {
    const { item, price } = fixture("7");
    item.change();
    assert.equal(price.value, "12.3456");
    item.selectedOptions = [{ dataset: { unitPrice: "0" } }];
    item.change();
    assert.equal(price.value, "0");
});

test("clearing the item clears the price", () => {
    const { item, price } = fixture("7");
    item.selectedOptions = [{ dataset: {} }];
    item.change();
    assert.equal(price.value, "");
});

test("loading the form preserves a posted override, including free prices", () => {
    assert.equal(fixture("7.25").price.value, "7.25");
    assert.equal(fixture("0").price.value, "0");
});

test("non-draft pages without an add-line form are safe", () => {
    vm.runInNewContext(fs.readFileSync(path.join(__dirname,
        "../../src/hosts/DERP.Host/wwwroot/js/sales-line-prices.js"), "utf8"),
        { document: { getElementById() { return null; } } });
});

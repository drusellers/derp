const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

function fixture(fetch) {
    let timer;
    const list = { rows: ["initial"], replaceChildren(...rows) { this.rows = rows; } };
    const input = {
        value: "", dataset: { inventoryLookup: "items", lookupUrl: "/planning/shortages?handler=Lookup" },
        getAttribute: () => "items", addEventListener(_, fn) { this.input = fn; }
    };
    const document = {
        querySelectorAll: () => [input], getElementById: () => list, createElement: () => ({})
    };
    vm.runInNewContext(fs.readFileSync(path.join(__dirname, "../../src/hosts/DERP.Host/wwwroot/js/inventory-filters.js"), "utf8"), {
        document, window: { location: { href: "http://localhost:5263/inventory" } }, URL, AbortController, fetch,
        setTimeout: fn => { timer = fn; return 1; }, clearTimeout: () => { timer = null; }
    });
    return { input, list, flush: () => timer() };
}

test("picker searches names without changing the exact code entered in the filter", async () => {
    let request;
    const f = fixture(async url => {
        request = url;
        return { ok: true, json: async () => [{ value: "WIDGET", label: "WIDGET · Inventory widget" }] };
    });
    f.input.value = "widget"; f.input.input(); await f.flush();
    assert.equal(request.searchParams.get("handler"), "Lookup");
    assert.equal(request.searchParams.get("query"), "widget");
    assert.equal(request.searchParams.get("kind"), "items");
    assert.equal(f.input.value, "widget");
    assert.equal(f.list.rows[0].value, "WIDGET");
    assert.equal(f.list.rows[0].textContent, "WIDGET · Inventory widget");
});

test("lookup failure keeps native suggestions and exact-code entry usable", async () => {
    const f = fixture(async () => { throw new Error("offline"); });
    f.input.value = "WIDGET"; f.input.input(); await f.flush();
    assert.equal(f.input.value, "WIDGET");
    assert.deepEqual(f.list.rows, ["initial"]);
});

test("stale lookup responses cannot replace newer suggestions", async () => {
    let resolveOld;
    const old = new Promise(resolve => { resolveOld = resolve; });
    const f = fixture(async url => url.searchParams.get("query") === "old" ? old :
        { ok: true, json: async () => [{ value: "NEW", label: "New item" }] });
    f.input.value = "old"; f.input.input(); const pending = f.flush();
    f.input.value = "new"; f.input.input(); await f.flush();
    resolveOld({ ok: true, json: async () => [{ value: "OLD", label: "Old item" }] });
    await pending;
    assert.equal(f.list.rows[0].value, "NEW");
    assert.equal(f.input.value, "new");
});

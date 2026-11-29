(() => {
    const item = document.getElementById("add-line-item");
    const quantity = document.getElementById("add-line-quantity");
    const summary = document.getElementById("add-line-availability");
    if (!item || !quantity || !summary) return;
    const show = () => {
        const facts = item.selectedOptions[0]?.dataset;
        if (!facts?.availability) { summary.textContent = ""; return; }
        let promise = "";
        const requested = Number(quantity.value);
        if (requested > 0 && Number.isFinite(requested)) {
            if (!facts.atpNow) promise = "ATP unknown: schedule outstanding sales demand first.";
            else if (Number(facts.atpNow) >= requested) promise = "Requested quantity is available to promise now across active warehouses.";
            else {
                const date = (JSON.parse(facts.atpDates || "null") ?? []).find(d => d.Quantity >= requested);
                promise = date ? `Requested quantity is expected to be available after receipt on ${date.Date} across active warehouses.`
                    : "Requested quantity is not covered by current stock and eligible incoming purchases.";
            }
        }
        summary.textContent = facts.availability + (promise ? " — " + promise : "");
    };
    item.addEventListener("change", show);
    quantity.addEventListener("input", show);
    show(); // Restore facts after validation without changing agreed price or quantity.
})();

// Supplier defaults are suggestions. A buyer edit (including explicit zero) always wins.
(() => {
    const selector = document.querySelector("[data-supplier-price-selector]");
    const source = document.getElementById("supplier-prices");
    if (!selector || !source) return;
    const prices = JSON.parse(source.textContent);
    const costs = [...document.querySelectorAll("[data-supplier-cost]")];
    costs.forEach(input => input.addEventListener("input", () => { input.dataset.buyerEdited = "true"; }));
    selector.addEventListener("change", () => {
        let kept = 0;
        costs.forEach(input => {
            if (input.dataset.buyerEdited === "true") { kept++; return; }
            input.value = prices[selector.value] ?? "";
        });
        const notice = document.querySelector("[data-supplier-price-notice]");
        if (notice) notice.textContent = kept
            ? "Supplier changed. Manually edited costs were kept; review them for this vendor."
            : "Costs updated from the selected supplier. You may override them.";
    });
})();

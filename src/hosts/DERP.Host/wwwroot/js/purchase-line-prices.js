(() => {
    const item = document.getElementById("add-line-item");
    const cost = document.getElementById("add-line-price");
    const updateDefault = () => {
        const price = item?.selectedOptions[0]?.dataset.unitPrice;
        if (cost) cost.placeholder = price === undefined ? "Supplier default" : "Default: " + price;
    };
    item?.addEventListener("change", updateDefault);
    updateDefault(); // Do not replace a buyer override when changing the selected item.

    const action = document.querySelector('form input[name="Input.Action"][value="ChangeLine"]');
    const form = action?.form;
    const line = form?.querySelector('[name="Input.LineNumber"]');
    line?.addEventListener("change", () => {
        const selected = line.selectedOptions[0];
        const quantity = form.querySelector('[name="Input.Quantity"]');
        const price = form.querySelector('[name="Input.Price"]');
        if (quantity) quantity.value = selected?.dataset.quantity ?? "";
        if (price) price.value = selected?.dataset.cost ?? "";
    });
})();

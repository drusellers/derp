(() => {
    const item = document.getElementById("add-line-item");
    const price = document.getElementById("add-line-price");
    item?.addEventListener("change", () => {
        if (price) price.value = item.selectedOptions[0]?.dataset.unitPrice ?? "";
    });
    // Keep the posted agreed price when a validation error redisplays the form.
})();

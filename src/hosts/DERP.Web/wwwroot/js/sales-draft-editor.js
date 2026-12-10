// Selecting a new item suggests its catalog price; the agreed price remains editable.
// No initialization writes: preserve submitted overrides and saved historical prices.
document.addEventListener('change', (event) => {
    const picker = event.target;
    if (!(picker instanceof HTMLSelectElement) || !picker.matches('.item-picker')) return;
    const price = picker.closest('tr')?.querySelector('input[name$=".Price"]');
    const suggested = picker.selectedOptions[0]?.dataset.unitPrice;
    if (price instanceof HTMLInputElement && suggested !== undefined) {
        price.value = suggested;
        price.dispatchEvent(new Event('input', { bubbles: true }));
    }
});

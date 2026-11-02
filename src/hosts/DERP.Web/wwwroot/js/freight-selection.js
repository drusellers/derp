(() => {
    for (const carrier of document.querySelectorAll('[data-freight-carrier]')) {
        const form = carrier.closest('form');
        const service = form.querySelector('[data-freight-service]');
        const charge = form.querySelector('[data-freight-charge]');
        if (!service) continue;
        const options = [...service.options].map(option => option.cloneNode(true));
        function updateCarrier() {
            const previous = service.value;
            service.replaceChildren(...options.filter(option => !option.value || option.dataset.carrier === carrier.value)
                .map(option => option.cloneNode(true)));
            service.value = [...service.options].some(option => option.value === previous) ? previous : '';
            updateCharge();
        }
        function updateCharge() {
            const selected = service.selectedOptions[0];
            if (charge) charge.textContent = selected?.value
                ? `Freight charge: ${selected.dataset.charge} per order · ${selected.dataset.timing}. The server confirms the saved charge.`
                : 'Select a service level. The server calculates the saved charge.';
        }
        carrier.addEventListener('change', updateCarrier);
        service.addEventListener('change', updateCharge);
        updateCarrier();
    }
})();

(() => {
    document.querySelectorAll('[data-account-picker]').forEach(picker => {
        const mode = picker.querySelector('[data-account-mode]');
        const existing = picker.querySelector('[data-account-existing]');
        const creation = picker.querySelector('[data-account-create]');
        function update() {
            const creating = mode.value === 'create';
            existing.hidden = creating;
            creation.hidden = !creating;
            existing.querySelector('select').required = !creating && existing.dataset.accountRequired === 'true';
            creation.querySelectorAll('input').forEach(input => { input.required = creating; });
        }
        mode.addEventListener('change', update);
        update();
    });
    document.querySelectorAll('[data-account-type]').forEach(type => {
        function update() {
            document.querySelectorAll('[data-account-range-type]').forEach(hint => {
                hint.hidden = hint.dataset.accountRangeType !== type.value;
            });
        }
        type.addEventListener('change', update);
        update();
    });
})();

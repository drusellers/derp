(() => {
    const form = document.getElementById('workspace-role-form');
    const select = document.getElementById('workspace-role');
    if (!form || !select || typeof form.requestSubmit !== 'function') return;
    form.addEventListener('submit', () => {
        const target = form.querySelector('input[name="returnUrl"]');
        if (target) {
            const path = target.dataset?.canonicalReturnUrl === 'true'
                ? target.value.split('#')[0] : window.location.pathname + window.location.search;
            target.value = path + window.location.hash;
        }
    });
    select.addEventListener('change', () => form.requestSubmit());
})();

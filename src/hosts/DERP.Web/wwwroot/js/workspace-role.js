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
    // HTML option labels keep older/native controls name-only. Customizable selects
    // render those labels instead of their rich children, so remove them only in that mode.
    if (typeof getComputedStyle === 'function' && getComputedStyle(select).appearance === 'base-select') {
        for (const option of select.options) option.removeAttribute('label');
    }
    // Hide the explicit submit only after onchange is wired; keep the native no-JS fallback.
    const apply = form.querySelector?.('[data-role-apply]');
    if (apply) apply.hidden = true;
})();

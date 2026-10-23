(() => {
    const form = document.getElementById('workspace-role-form');
    const select = document.getElementById('workspace-role');
    if (!form || !select || typeof form.requestSubmit !== 'function') return;
    select.addEventListener('change', () => form.requestSubmit());
})();

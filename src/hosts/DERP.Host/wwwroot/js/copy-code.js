for (const example of document.querySelectorAll('[data-copy-code]')) {
    const code = example.querySelector('pre > code');
    const button = example.querySelector('[data-copy-code-button]');
    const status = example.querySelector('[data-copy-code-status]');
    if (!code || !button || !status) continue;

    button.hidden = false;
    button.addEventListener('click', async () => {
        status.textContent = '';
        try {
            await navigator.clipboard.writeText(code.textContent);
            status.textContent = 'Copied.';
        } catch {
            status.textContent = 'Could not copy. Select and copy the code manually.';
        }
    });
}

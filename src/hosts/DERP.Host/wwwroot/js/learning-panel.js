(() => {
    const panels = [...document.querySelectorAll('[data-learning-panel]')];
    const states = new Map(panels.map(panel => [panel, panel.open]));

    panels.forEach(panel => {
        panel.addEventListener('toggle', () => {
            // Initial native toggle events are not a new preference.
            if (states.get(panel) === panel.open) return;
            const open = panel.open;
            panels.forEach(other => {
                states.set(other, open);
                other.open = open;
            });
            try {
                const secure = window.location.protocol === 'https:' ? '; Secure' : '';
                document.cookie = 'derp.learning=' + (open ? 'visible' : 'hidden')
                    + '; Path=/; Max-Age=31536000; SameSite=Lax' + secure;
            } catch {
                // Native disclosure still works when browser storage is unavailable.
            }
        });
    });
})();

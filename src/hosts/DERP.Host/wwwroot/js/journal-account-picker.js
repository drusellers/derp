// Replace native datalist presentation only when JavaScript is available.
for (const picker of document.querySelectorAll('[data-journal-account-picker]')) {
    const input = picker.querySelector('input');
    const toggle = picker.querySelector('[data-account-toggle]');
    const popup = picker.querySelector('[data-account-popup]');
    const list = popup.querySelector('[role="listbox"]');
    const groups = [...list.querySelectorAll('[role="group"]')];
    const options = [...list.querySelectorAll('[role="option"]')];
    const empty = popup.querySelector('[data-account-empty]');
    let visible = [];
    let active = -1;

    function position() {
        const rect = input.getBoundingClientRect();
        const width = Math.min(Math.max(rect.width, 560), window.innerWidth - 32);
        const below = window.innerHeight - rect.bottom - 16;
        const above = rect.top - 16;
        const up = below < 240 && above > below;
        popup.style.width = width + 'px';
        popup.style.left = Math.max(16, Math.min(rect.left, window.innerWidth - width - 16)) + 'px';
        popup.style.maxHeight = Math.max(0, Math.min(384, up ? above : below)) + 'px';
        popup.style.top = up ? 'auto' : rect.bottom + 4 + 'px';
        popup.style.bottom = up ? window.innerHeight - rect.top + 4 + 'px' : 'auto';
    }
    function close() {
        popup.hidden = true;
        input.setAttribute('aria-expanded', 'false');
        input.removeAttribute('aria-activedescendant');
        active = -1;
    }
    function highlight(index) {
        active = index;
        options.forEach(option => option.classList.remove('is-active'));
        const option = visible[active];
        if (option) {
            option.classList.add('is-active');
            input.setAttribute('aria-activedescendant', option.id);
            option.scrollIntoView({ block: 'nearest' });
        } else input.removeAttribute('aria-activedescendant');
    }
    function open() {
        const term = input.value.trim().toLocaleLowerCase();
        options.forEach(option => {
            option.hidden = !option.dataset.accountSearch.toLocaleLowerCase().includes(term);
            option.setAttribute('aria-selected', String(option.dataset.accountNumber === input.value));
        });
        groups.forEach(group => { group.hidden = ![...group.querySelectorAll('[role="option"]')].some(option => !option.hidden); });
        visible = options.filter(option => !option.hidden);
        empty.hidden = visible.length > 0;
        popup.hidden = false;
        input.setAttribute('aria-expanded', 'true');
        position();
        highlight(-1);
    }
    function choose(option) {
        input.value = option.dataset.accountNumber;
        input.dispatchEvent(new Event('change', { bubbles: true }));
        close();
        input.focus({ preventScroll: true });
    }

    input.removeAttribute('list');
    input.setAttribute('role', 'combobox');
    input.setAttribute('aria-autocomplete', 'list');
    input.setAttribute('aria-haspopup', 'listbox');
    input.setAttribute('aria-controls', list.id);
    input.setAttribute('aria-expanded', 'false');
    toggle.hidden = false;
    input.addEventListener('focus', open);
    input.addEventListener('click', () => { if (popup.hidden) open(); });
    input.addEventListener('input', open);
    input.addEventListener('keydown', event => {
        if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
            event.preventDefault();
            if (popup.hidden) open();
            if (visible.length) highlight((active + (event.key === 'ArrowDown' ? 1 : active < 0 ? 0 : -1) + visible.length) % visible.length);
        } else if (event.key === 'Enter' && !popup.hidden) {
            event.preventDefault();
            if (visible[active]) choose(visible[active]);
        } else if (event.key === 'Escape' && !popup.hidden) {
            event.preventDefault();
            close();
        } else if (event.key === 'Tab') close();
    });
    toggle.addEventListener('mousedown', event => event.preventDefault());
    toggle.addEventListener('click', () => {
        const wasOpen = !popup.hidden;
        input.focus({ preventScroll: true });
        if (wasOpen) close(); else open();
    });
    popup.addEventListener('mousedown', event => event.preventDefault());
    popup.addEventListener('click', event => {
        const option = event.target.closest('[role="option"]');
        if (option && !option.hidden) choose(option);
    });
    picker.addEventListener('focusout', event => { if (!picker.contains(event.relatedTarget)) close(); });
    document.addEventListener('pointerdown', event => { if (!picker.contains(event.target)) close(); });
    window.addEventListener('resize', () => { if (!popup.hidden) position(); });
    window.addEventListener('scroll', event => {
        if (!popup.hidden && !popup.contains(event.target)) position();
    }, true);
}

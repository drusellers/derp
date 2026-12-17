(() => {
    for (const picker of document.querySelectorAll('[data-destination-picker]')) {
        const native = picker.querySelector('[data-destination-native]');
        const select = native.querySelector('select');
        const enhanced = picker.querySelector('[data-destination-enhanced]');
        const input = enhanced.querySelector('input');
        const popup = picker.querySelector('[data-destination-popup]');
        const list = popup.querySelector('[role="listbox"]');
        const empty = popup.querySelector('[data-destination-empty]');
        const status = picker.querySelector('[data-destination-status]');
        const add = picker.querySelector('[data-destination-add]');
        const entries = [];
        let matches = [];
        let active = null;

        function addDetail(card, tag, text) {
            if (!text) return;
            const detail = document.createElement(tag);
            detail.textContent = text;
            card.append(detail);
        }

        for (const option of select.options) {
            if (!option.value) continue;
            const category = option.parentElement.label;
            const { path, description } = option.dataset;
            const card = document.createElement('div');
            card.id = `${list.id}-${option.index}`;
            card.setAttribute('role', 'option');
            card.setAttribute('aria-selected', 'false');
            addDetail(card, 'strong', option.label);
            addDetail(card, 'span', category);
            addDetail(card, 'span', description);
            addDetail(card, 'code', path);
            card.addEventListener('mousedown', event => event.preventDefault());
            card.addEventListener('click', () => choose(option));
            entries.push({ card, option, search: [option.label, category, description, path].join(' ').toLowerCase() });
        }

        function highlight(entry, scroll = false) {
            active?.card.setAttribute('aria-selected', 'false');
            active = entry;
            if (entry) {
                entry.card.setAttribute('aria-selected', 'true');
                input.setAttribute('aria-activedescendant', entry.card.id);
                if (scroll) entry.card.scrollIntoView({ block: 'nearest' });
            } else input.removeAttribute('aria-activedescendant');
        }

        function open() {
            const terms = select.value ? [] : input.value.trim().toLowerCase().split(/\s+/).filter(Boolean);
            highlight(null);
            matches = entries.filter(entry => terms.every(term => entry.search.includes(term)));
            list.replaceChildren(...matches.map(entry => entry.card));
            empty.hidden = matches.length > 0;
            popup.hidden = false;
            popup.scrollTop = 0;
            input.setAttribute('aria-expanded', 'true');
            status.textContent = matches.length === 0 ? 'No matching destinations.' : `${matches.length} destinations found.`;
        }

        function close() {
            highlight(null);
            popup.hidden = true;
            input.setAttribute('aria-expanded', 'false');
            status.textContent = '';
        }

        function choose(option) {
            select.value = option.value;
            input.value = option.label;
            add.disabled = false;
            close();
        }

        input.addEventListener('focus', open);
        input.addEventListener('click', () => { if (popup.hidden) open(); });
        input.addEventListener('blur', close);
        input.addEventListener('input', () => {
            select.value = '';
            add.disabled = true;
            open();
        });
        input.addEventListener('keydown', event => {
            if (event.isComposing) return;
            if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
                event.preventDefault();
                if (popup.hidden) open();
                const direction = event.key === 'ArrowDown' ? 1 : -1;
                const index = active ? matches.indexOf(active) + direction : direction === 1 ? 0 : matches.length - 1;
                if (matches[index]) highlight(matches[index], true);
            } else if (event.key === 'Enter') {
                event.preventDefault();
                if (!popup.hidden) {
                    const choice = active ?? (matches.length === 1 ? matches[0] : null);
                    if (choice) choose(choice.option);
                }
            } else if (event.key === 'Escape' && !popup.hidden) {
                event.preventDefault();
                close();
            }
        });

        input.value = select.value ? select.selectedOptions[0].label : '';
        add.disabled = !select.value;
        native.hidden = true;
        enhanced.hidden = false;
    }
})();

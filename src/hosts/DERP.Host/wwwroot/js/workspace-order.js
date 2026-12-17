(() => {
    const help = document.querySelector('[data-order-help]');
    const form = help.closest('form');
    const status = form.querySelector('[data-order-status]');
    const draft = form.querySelector('[data-order-draft]');
    const handles = form.querySelectorAll('[data-order-handle]');
    const itemFor = element => element.closest('[data-order-item]');
    const listFor = handle => itemFor(handle).parentElement;

    function dropDestination(element) {
        if (!dragged) return null;
        const source = itemFor(dragged);
        // A group can be dropped over its nested links, but a link cannot leave its list.
        for (let item = itemFor(element); item; item = itemFor(item.parentElement)) {
            if (item.parentElement === source.parentElement) return item === source ? null : item;
        }
        return null;
    }
    let saving = false;
    let picked = null;
    let dragged = null;
    let target = null;

    function pick(handle) {
        picked?.setAttribute('aria-pressed', 'false');
        picked = handle;
        picked?.setAttribute('aria-pressed', 'true');
    }

    function markTarget(row) {
        target?.removeAttribute('data-order-target');
        target = row;
        target?.setAttribute('data-order-target', '');
    }

    function move(handle, destination) {
        const item = itemFor(handle);
        if (saving || item === destination || !form.reportValidity()) return;
        const list = listFor(handle);
        if (destination.parentElement !== list) return;
        const items = Array.from(list.children);
        const from = items.indexOf(item);
        const to = items.indexOf(destination);
        saving = true;
        if (draft) {
            const group = list.dataset.orderGroup;
            draft.value = group === undefined ? `move-group:${from}:${to}` : `move-link:${group}:${from}:${to}`;
            status.textContent = 'Reordering draft…';
            form.requestSubmit(draft);
            return;
        }
        if (from < to) destination.after(item);
        else destination.before(item);
        status.textContent = 'Saving workspace order…';
        form.requestSubmit();
    }

    for (const handle of handles) {
        handle.hidden = false;
        handle.addEventListener('click', () => {
            if (saving) return;
            if (!picked || listFor(picked) !== listFor(handle)) {
                pick(handle);
                status.textContent = 'Activate another handle in this list to choose its position, or activate this handle again to cancel.';
            } else {
                const source = picked;
                pick(null);
                if (source === handle) status.textContent = 'Move canceled.';
                else move(source, itemFor(handle));
            }
        });
        handle.addEventListener('dragstart', event => {
            if (saving) {
                event.preventDefault();
                return;
            }
            pick(null);
            dragged = handle;
            event.dataTransfer.setData('text/plain', handle.getAttribute('aria-label'));
            event.dataTransfer.effectAllowed = 'move';
        });
        handle.addEventListener('dragend', () => {
            dragged = null;
            markTarget(null);
        });
    }
    form.addEventListener('dragover', event => {
        const destination = dropDestination(event.target);
        if (destination !== target) markTarget(destination);
        if (!destination) return;
        event.preventDefault();
        event.dataTransfer.dropEffect = 'move';
    });
    form.addEventListener('dragleave', event => {
        if (target && !target.contains(event.relatedTarget)) markTarget(null);
    });
    form.addEventListener('drop', event => {
        const destination = dropDestination(event.target);
        if (!destination) return;
        event.preventDefault();
        markTarget(null);
        move(dragged, destination);
        dragged = null;
    });

    for (const cell of form.querySelectorAll('[data-order-column]')) cell.hidden = false;
    help.hidden = false;
    form.querySelector('[data-order-focus="true"]')?.focus();
})();

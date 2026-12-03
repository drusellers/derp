(() => {
    'use strict';
    const clamp = (value, min, max) => Math.max(min, Math.min(max, value));
    const resizedSpan = (span, delta, width, gap, maximum = 12) =>
        clamp(span + Math.round(delta / ((width + gap) / 12)), 1, maximum);
    const beforePoint = (x, y, rect) => y < rect.top + rect.height / 4
        || (y <= rect.bottom - rect.height / 4 && x < rect.left + rect.width / 2);
    if (typeof module !== 'undefined') module.exports = { resizedSpan, beforePoint };
    if (typeof document === 'undefined') return;

    for (const form of document.querySelectorAll('[data-layout-editor]')) {
        const canvas = form.querySelector('[data-layout-canvas]');
        const inspector = form.querySelector('[data-layout-inspector]');
        const body = form.querySelector('[data-layout-inspector-body]');
        const status = form.querySelector('[data-layout-status]');
        if (!canvas || !inspector || !body || !status) continue;
        const zones = new Map([...canvas.querySelectorAll('[data-layout-zone]')].map(z => [z.dataset.layoutZone, z]));
        const controls = [...form.querySelectorAll('[name]')];
        const rows = [...form.querySelectorAll('[data-editor-widget]')].map(card => {
            const prefix = `Input.Rows[${card.dataset.layoutIndex}].`;
            return { card, settings: card.querySelector('[data-layout-settings]'),
                controls: controls.filter(c => c.name.startsWith(prefix)),
                title: card.querySelector('[data-layout-select]').textContent.trim(),
                regions: card.dataset.layoutRegions.split(' ').filter(Boolean) };
        });
        const field = (row, name) => row.controls.find(c => c.name.endsWith('.' + name) && c.type !== 'hidden')
            ?? row.controls.find(c => c.name.endsWith('.' + name));
        const arrangeable = row => field(row, 'ConfigurationValid').value.toLowerCase() === 'true';
        const ordered = () => [...zones.values()].flatMap(zone => [...zone.children]
            .map(card => rows.find(row => row.card === card)).filter(Boolean));
        let selected = null;
        let gesture = null;
        const announce = message => { status.textContent = message; };
        function select(row) {
            selected = row;
            for (const item of rows) {
                item.settings.hidden = item !== row;
                item.card.classList.toggle('is-selected', item === row);
                item.card.querySelector('[data-layout-select]').setAttribute('aria-pressed', String(item === row));
            }
            inspector.querySelector('[data-layout-inspector-title]').textContent = row.title + ' settings';
        }
        function render(row) {
            const span = clamp(Number(field(row, 'ColumnSpan').value) || 12, 1, 12);
            const start = Number(field(row, 'ColumnStart').value);
            row.card.style.gridColumn = start >= 1 && start + span <= 13 ? `${start} / span ${span}` : `span ${span}`;
            row.card.querySelector('[data-layout-width]').textContent = `${span} / 12`;
            const visible = field(row, 'IsVisible').checked;
            row.card.dataset.visible = String(visible);
            row.card.querySelector('[data-layout-visibility]').hidden = visible;
            const resize = row.card.querySelector('[data-layout-resize]');
            resize.setAttribute('aria-valuenow', String(span));
            resize.setAttribute('aria-valuemin', '1');
            resize.setAttribute('aria-valuemax', String(start >= 1 ? 13 - start : 12));
            resize.title = `Width ${span} of 12 columns. Drag or use Left and Right to resize.`;
        }
        // Keep one set of native inputs. Include checkbox false inputs emitted at the end of the form.
        function syncOrder() {
            ordered().forEach((row, index) => {
                const ids = new Map();
                for (const control of row.controls) {
                    control.name = control.name.replace(/^Input\.Rows\[\d+\]/, `Input.Rows[${index}]`);
                    if (control.id) {
                        const id = control.id.replace(/^Input_Rows_\d+__/, `Input_Rows_${index}__`);
                        ids.set(control.id, id); control.id = id;
                    }
                }
                for (const label of row.settings.querySelectorAll('label[for]')) {
                    if (ids.has(label.htmlFor)) label.htmlFor = ids.get(label.htmlFor);
                }
                row.card.dataset.layoutIndex = String(index);
                const peers = [...row.card.parentElement.children];
                for (const button of row.settings.querySelectorAll('button[name="change"]')) {
                    const action = button.value.split(':')[0];
                    button.value = `${action}:${index}`;
                    if (action === 'up') button.disabled = peers.indexOf(row.card) === 0;
                    if (action === 'down') button.disabled = peers.indexOf(row.card) === peers.length - 1;
                }
            });
            canvas.querySelector('[data-layout-unavailable]').hidden = !zones.get('unavailable').children.length;
        }
        function move(row, zone, target = null, before = true) {
            const region = zone.dataset.layoutZone;
            if (!arrangeable(row) || !row.regions.includes(region)) {
                announce(`${row.title} does not support that region. Its placement is unchanged.`); return;
            }
            zone.insertBefore(row.card, target ? (before ? target : target.nextSibling) : null);
            field(row, 'RegionKey').value = region;
            field(row, 'ColumnStart').value = '';
            field(row, 'RowStart').value = '';
            render(row); syncOrder(); select(row);
            announce(`${row.title} moved to ${region}. Save to apply this draft.`);
        }
        function step(row, direction) {
            const zone = row.card.parentElement;
            const peer = direction < 0 ? row.card.previousElementSibling : row.card.nextElementSibling;
            if (peer) move(row, zone, peer, direction < 0);
        }
        function setWidth(row, span) {
            field(row, 'ColumnSpan').value = String(span);
            render(row);
        }
        function clearDrop() {
            for (const zone of zones.values()) zone.classList.remove('is-drop-target');
            for (const row of rows) { delete row.card.dataset.dropBefore; }
        }
        function dropAt(x, y) {
            const zone = document.elementFromPoint(x, y)?.closest('[data-layout-zone]');
            if (!zone || !canvas.contains(zone) || !gesture.row.regions.includes(zone.dataset.layoutZone)) return null;
            const target = document.elementFromPoint(x, y)?.closest('[data-editor-widget]');
            if (target === gesture.row.card) return null;
            const card = target && zone.contains(target) ? target : null;
            return { zone, card, before: card ? beforePoint(x, y, card.getBoundingClientRect()) : true };
        }
        function paintDrop(x, y) {
            clearDrop();
            const drop = dropAt(x, y);
            if (drop) {
                drop.zone.classList.add('is-drop-target');
                if (drop.card) drop.card.dataset.dropBefore = String(drop.before);
            }
            return drop;
        }
        function finish(cancelled) {
            if (!gesture) return;
            const active = gesture;
            // Resolve the drop before removing the ghost; it never participates in hit testing.
            const drop = active.kind === 'move' && active.started && !cancelled ? dropAt(active.x, active.y) : null;
            gesture = null;
            cancelAnimationFrame(active.frame);
            active.ghost?.remove(); clearDrop();
            active.row.card.classList.remove('is-dragging', 'is-resizing');
            form.classList.remove('is-arranging');
            if (active.handle.hasPointerCapture(active.id)) active.handle.releasePointerCapture(active.id);
            if (active.kind === 'resize') {
                if (cancelled) { field(active.row, 'ColumnSpan').value = active.original; render(active.row); }
                announce(cancelled ? 'Resize cancelled.' : `${active.row.title} width ${field(active.row, 'ColumnSpan').value} of 12 columns. Save to apply.`);
            } else if (drop) move(active.row, drop.zone, drop.card, drop.before);
            else if (active.started) announce('Move cancelled. The placement is unchanged.');
        }
        function begin(event, row, kind, handle) {
            if (gesture || event.button !== 0 || !event.isPrimary || !arrangeable(row)) return;
            event.preventDefault(); select(row); handle.focus({ preventScroll: true });
            const zone = row.card.parentElement;
            const start = Number(field(row, 'ColumnStart').value) || 1;
            const style = getComputedStyle(zone);
            gesture = { row, kind, handle, id: event.pointerId, x: event.clientX, y: event.clientY,
                startX: event.clientX, startY: event.clientY, original: field(row, 'ColumnSpan').value,
                span: Number(field(row, 'ColumnSpan').value) || 12, maximum: 13 - start,
                width: zone.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight),
                gap: parseFloat(style.columnGap) || 0,
                started: false, frame: 0 };
            handle.setPointerCapture(event.pointerId);
        }
        function pointerMove(event) {
            if (!gesture || event.pointerId !== gesture.id) return;
            event.preventDefault();
            gesture.x = event.clientX; gesture.y = event.clientY;
            const delta = event.clientX - gesture.startX;
            if (gesture.kind === 'resize') {
                gesture.row.card.classList.add('is-resizing');
                setWidth(gesture.row, resizedSpan(gesture.span, delta, gesture.width, gesture.gap, gesture.maximum));
                return;
            }
            if (!gesture.started && Math.hypot(delta, event.clientY - gesture.startY) < 5) return;
            if (!gesture.started) {
                gesture.started = true;
                gesture.row.card.classList.add('is-dragging'); form.classList.add('is-arranging');
                gesture.ghost = document.createElement('div');
                gesture.ghost.className = 'layout-widget-ghost'; gesture.ghost.textContent = gesture.row.title;
                gesture.ghost.setAttribute('aria-hidden', 'true'); document.body.append(gesture.ghost);
                const scroll = () => {
                    if (!gesture) return;
                    const amount = gesture.y < 72 ? -16 : gesture.y > innerHeight - 72 ? 16 : 0;
                    if (amount) { window.scrollBy(0, amount); paintDrop(gesture.x, gesture.y); }
                    gesture.frame = requestAnimationFrame(scroll);
                };
                gesture.frame = requestAnimationFrame(scroll);
            }
            gesture.ghost.style.left = `${event.clientX + 12}px`;
            gesture.ghost.style.top = `${event.clientY + 12}px`;
            paintDrop(event.clientX, event.clientY);
        }

        for (const row of rows) {
            const region = field(row, 'RegionKey').value;
            (zones.get(region) ?? zones.get('unavailable')).append(row.card);
            body.append(row.settings); row.settings.hidden = true;
            row.card.querySelector('.layout-widget-face').hidden = false;
            const resize = row.card.querySelector('[data-layout-resize]');
            const grip = row.card.querySelector('[data-layout-move]');
            grip.disabled = resize.disabled = !arrangeable(row);
            resize.hidden = false;
            row.card.querySelector('[data-layout-select]').addEventListener('click', () => select(row));
            grip.addEventListener('click', () => select(row));
            grip.addEventListener('pointerdown', event => begin(event, row, 'move', grip));
            resize.addEventListener('pointerdown', event => begin(event, row, 'resize', resize));
            grip.addEventListener('keydown', event => {
                if (!['ArrowUp', 'ArrowDown'].includes(event.key) || !arrangeable(row)) return;
                event.preventDefault(); step(row, event.key === 'ArrowUp' ? -1 : 1);
            });
            resize.addEventListener('keydown', event => {
                if (!['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key) || !arrangeable(row)) return;
                event.preventDefault(); select(row);
                const max = 13 - (Number(field(row, 'ColumnStart').value) || 1);
                const current = Number(field(row, 'ColumnSpan').value) || 12;
                const span = event.key === 'Home' ? 1 : event.key === 'End' ? max
                    : clamp(current + (event.key === 'ArrowLeft' ? -1 : 1), 1, max);
                setWidth(row, span); announce(`${row.title} width ${span} of 12 columns. Save to apply.`);
            });
            row.settings.addEventListener('input', () => render(row));
            row.settings.addEventListener('change', event => {
                if (event.target === field(row, 'RegionKey')) {
                    const zone = zones.get(event.target.value);
                    if (zone) move(row, zone);
                }
                render(row);
            });
            row.settings.addEventListener('click', event => {
                const button = event.target.closest('button[name="change"]');
                if (!button || !arrangeable(row)) return;
                const action = button.value.split(':')[0];
                if (action === 'up' || action === 'down') {
                    event.preventDefault(); step(row, action === 'up' ? -1 : 1);
                }
            });
            render(row);
        }
        form.addEventListener('invalid', () => {
            // Native validation visits every invalid control. Keep the first one visible/focusable,
            // even when several widgets have invalid settings in otherwise hidden panels.
            const first = [...form.elements].find(control => control.willValidate && !control.validity.valid);
            const row = rows.find(r => r.controls.includes(first));
            if (row) {
                select(row);
                const details = first.closest('details');
                if (details) details.open = true;
            }
        }, true);
        form.addEventListener('submit', () => { finish(true); syncOrder(); });
        form.addEventListener('pointermove', pointerMove);
        form.addEventListener('pointerup', event => { if (gesture?.id === event.pointerId) finish(false); });
        form.addEventListener('pointercancel', event => { if (gesture?.id === event.pointerId) finish(true); });
        form.addEventListener('lostpointercapture', () => finish(true));
        document.addEventListener('keydown', event => { if (event.key === 'Escape' && gesture) { event.preventDefault(); finish(true); } });
        window.addEventListener('blur', () => finish(true));
        canvas.hidden = false; inspector.hidden = !rows.length;
        form.classList.add('layout-editor--visual');
        syncOrder(); if (rows.length) select(rows[0]);
    }
})();

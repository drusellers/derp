(() => {
    const documentText = document.querySelector('[data-document-text]');
    const separator = document.querySelector('[data-newline-separator]');
    if (documentText && separator) {
        const canonicalText = documentText.textContent;
        document.querySelector('[data-document-toolbar]').hidden = false;
        separator.addEventListener('change', () => {
            documentText.textContent = separator.value
                ? canonicalText.split(separator.value).join('\n')
                : canonicalText;
        });
    }

    const form = document.querySelector('[data-edi-upload]');
    if (!form) return;
    const zone = form.querySelector('[data-drop-zone]');
    const input = form.querySelector('input[type="file"]');
    const title = form.querySelector('[data-drop-title]');
    const status = form.querySelector('[data-file-status]');
    const error = form.querySelector('[data-file-error]');
    let dragDepth = 0;
    let submitting = false;

    form.addEventListener('submit', event => {
        if (submitting) {
            event.preventDefault();
            return;
        }
        submitting = true;
        form.setAttribute('aria-busy', 'true');
        status.textContent = 'Uploading and inspecting document…';
        form.querySelector('button[type="submit"]').disabled = true;
    });

    function update(message = '') {
        const file = input.files[0];
        if (!message && file && (file.size === 0 || file.size > 256_000)) {
            message = 'Choose a non-empty X12 text file up to 256 KB.';
        }
        input.setCustomValidity(message);
        input.setAttribute('aria-invalid', String(Boolean(message)));
        error.textContent = message;
        error.hidden = !message;
        title.textContent = file ? 'Drop another document to replace it' : 'Drop an X12 document here';
        status.textContent = file
            ? `${file.name} · ${file.size.toLocaleString()} bytes${message ? '' : ' · Ready to view'}`
            : 'No file selected.';
    }

    input.addEventListener('change', () => update());
    zone.addEventListener('dragenter', event => {
        event.preventDefault();
        dragDepth++;
        zone.classList.add('is-dragging');
    });
    zone.addEventListener('dragover', event => {
        event.preventDefault();
        event.dataTransfer.dropEffect = 'copy';
    });
    zone.addEventListener('dragleave', () => {
        if (--dragDepth <= 0) {
            dragDepth = 0;
            zone.classList.remove('is-dragging');
        }
    });
    zone.addEventListener('drop', event => {
        event.preventDefault();
        dragDepth = 0;
        zone.classList.remove('is-dragging');
        const files = event.dataTransfer.files;
        if (files.length !== 1) {
            update('Drop one X12 text file at a time, or browse to choose a file.');
            return;
        }
        if (submitting) return;
        input.files = files;
        update();
        if (input.checkValidity()) form.requestSubmit();
    });
})();

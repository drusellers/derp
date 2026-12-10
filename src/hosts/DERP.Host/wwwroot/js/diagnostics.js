/* Native, opt-in developer tooling. Trace IDs are identifiers, never credentials. */
(function () {
    'use strict';
    function timestamp(value) {
        // Date.parse truncates .NET's fractional seconds to milliseconds. Preserve the remainder.
        const parsed = Date.parse(value);
        const fraction = /\.(\d+)/.exec(value)?.[1] || '';
        return Number.isFinite(parsed) ? parsed + (fraction.length > 3 ? Number('0.' + fraction.slice(3)) : 0) : 0;
    }
    const durationMs = span => Number.isFinite(span.durationMs) ? Math.max(0, span.durationMs) : 0;
    const number = (value, digits = 3) => value.toLocaleString('en-US', { maximumFractionDigits: digits });
    const milliseconds = value => value > 0 && value < 0.001 ? '<0.001 ms' : number(value) + ' ms';
    const labels = {
        'screen.execute': 'Screen execute', 'screen.resolve': 'Screen resolve',
        'context.resolve': 'Context resolve', 'db.customer.get': 'Customer.Get', 'screen.render': 'Razor render',
        'screen.compose': 'Screen compose', 'widget.discover': 'Widget discover', 'widget.authorize': 'Widget authorize',
        'widget.load': 'Widget load', 'region.render': 'Region render', 'widget.render': 'Widget render',
        'layout.resolve': 'Layout resolve', 'db.command': 'EF command', 'data.read': 'Data read'
    };
    function kind(span, rootId) {
        if (span.status === 'Error') return 'error';
        if (span.spanId === rootId) return 'request';
        return span.name.startsWith('db.') || span.name === 'data.read' ? 'data' : 'screen';
    }
    function timeline(trace) {
        const spans = trace.spans;
        const start = spans.length ? Math.min(...spans.map(s => timestamp(s.startTimeUtc))) : 0;
        const elapsed = Math.max(0, ...spans.map(s => timestamp(s.startTimeUtc) - start + durationMs(s)));
        const target = Math.max(0.001, elapsed) / 4;
        const magnitude = 10 ** Math.floor(Math.log10(target));
        const step = [1, 2, 2.5, 5, 10].map(n => n * magnitude)
            .reduce((best, candidate) => Math.abs(candidate - target) < Math.abs(best - target) ? candidate : best);
        const total = Math.max(0.001, elapsed);
        return { start, elapsed, total, ticks: Array.from({ length: Math.floor(total / step + 1e-9) + 1 }, (_, n) => n * step) };
    }
    function waterfall(trace, scale = timeline(trace)) {
        const spans = [...trace.spans].sort((a, b) => timestamp(a.startTimeUtc) - timestamp(b.startTimeUtc));
        const ids = new Set(spans.map(s => s.spanId));
        const children = new Map();
        for (const span of spans) {
            const parent = ids.has(span.parentSpanId) ? span.parentSpanId : null;
            if (!children.has(parent)) children.set(parent, []);
            children.get(parent).push(span);
        }
        const rows = [], seen = new Set();
        // Iterative traversal also handles deeply nested traces without overflowing the call stack.
        function visit(first) {
            const stack = [{ span: first, depth: 0 }];
            while (stack.length) {
                const { span, depth } = stack.pop();
                if (seen.has(span.spanId)) continue;
                seen.add(span.spanId);
                const offset = Math.max(0, timestamp(span.startTimeUtc) - scale.start);
                const left = Math.min(100, offset / scale.total * 100);
                rows.push({ ...span, durationMs: durationMs(span), depth: Math.min(depth, 12), offset,
                    left, width: Math.max(0, Math.min(100 - left, durationMs(span) / scale.total * 100)) });
                for (const child of [...(children.get(span.spanId) || [])].reverse()) stack.push({ span: child, depth: depth + 1 });
            }
        }
        for (const span of children.get(null) || []) visit(span);
        for (const span of spans) if (!seen.has(span.spanId)) visit(span); // Missing parents/cycles cannot hide spans.
        return rows;
    }

    async function poll(url, fetcher, pause, signal) {
        for (let attempt = 0; attempt < 20; attempt++) {
            if (signal.aborted) return null;
            const response = await fetcher(url, { credentials: 'same-origin', cache: 'no-store', signal });
            if (response.status === 200) return response.json();
            if (response.status !== 202) throw new Error('Trace unavailable for this session.');
            await pause(signal);
        }
        throw new Error('Trace is still pending. Reload with ?debug to try again.');
    }

    function metrics(trace) {
        const sql = trace.sql;
        const reads = trace.dataReads;
        const parts = sql
            ? [sql.commandCount + ' EF commands', milliseconds(sql.durationMs) + ' EF execute', sql.potentialDuplicates + ' potential repeats']
            : ['EF commands not collected'];
        if (sql?.truncated || sql?.incompleteCount) parts.push('SQL detail incomplete');
        if (reads) parts.push(reads.hits + ' read cache hit' + (reads.hits === 1 ? '' : 's'), reads.misses + ' miss' + (reads.misses === 1 ? '' : 'es'));
        if (reads?.capacityExceeded) parts.push('Read cache capacity reached');
        return parts.join(' · ');
    }

    function render(shell, trace, document) {
        const find = selector => shell.querySelector(selector);
        const make = (tag, className, text) => {
            const node = document.createElement(tag);
            node.className = className;
            if (text !== undefined) node.textContent = text;
            return node;
        };
        const scale = timeline(trace);
        const rows = waterfall(trace, scale);
        const root = rows.find(s => s.spanId === trace.rootSpanId);
        const total = milliseconds(root?.durationMs ?? scale.elapsed);
        find('[data-diagnostic-total]').textContent = total;
        find('[data-diagnostic-status]').textContent = trace.truncated ? 'Completed trace · span limit reached' : 'Completed trace';
        find('[data-diagnostic-summary]').textContent = trace.screenKey + ' · ' + rows.length + ' spans';
        find('[data-diagnostic-trace-id]').textContent = trace.traceId;
        find('[data-diagnostic-metrics]').textContent = metrics(trace);
        find('[data-diagnostic-composition]').hidden = false;
        find('[data-diagnostic-layout]').textContent = (trace.layoutKey ? 'Layout · ' + trace.layoutKey : 'Layout not recorded')
            + (trace.tabKey ? ' · View ' + trace.tabKey : '')
            + (trace.workspaceRole ? ' · Work as ' + trace.workspaceRole : '')
            + (trace.layoutSource ? ' · Source ' + trace.layoutSource : '')
            + (trace.layoutVersion ? ' · Revision ' + trace.layoutVersion : '')
            + (trace.layoutKey?.startsWith('database.') ? ' · Payload cache ' + (trace.layoutCacheHit === true ? 'hit' : trace.layoutCacheHit === false ? 'miss' : 'not recorded') : '')
            + (trace.decisionsTruncated ? ' · Decision details limited' : '');
        const decisions = find('[data-diagnostic-decisions]');
        decisions.replaceChildren();
        for (const decision of trace.decisions || []) {
            const item = make('li', 'diagnostics-decision');
            item.dataset.code = decision.code;
            item.append(make('strong', '', decision.code), make('code', '', decision.widgetKey),
                make('span', '', '#' + decision.placementIndex + ' · Region ' + decision.regionKey + ' · Module ' + decision.moduleKey
                    + (decision.featureKey ? ' · Feature ' + decision.featureKey : '')
                    + (decision.processKey ? ' · Process ' + decision.processKey : '')));
            decisions.append(item);
        }
        if (!trace.decisions?.length) decisions.append(make('li', '', 'No composition decisions recorded.'));
        find('[data-diagnostic-waterfall]').hidden = false;
        const axis = find('[data-diagnostic-axis]');
        const grid = find('[data-diagnostic-grid]');
        axis.replaceChildren();
        grid.replaceChildren();
        for (const tick of scale.ticks) {
            const label = make('span', 'diagnostics-tick', number(tick, 6));
            label.style.insetInlineStart = tick / scale.total * 100 + '%';
            label.dataset.edge = tick === 0 ? 'start' : Math.abs(tick - scale.total) < 1e-9 ? 'end' : 'middle';
            axis.append(label);
            const line = make('span', 'diagnostics-gridline');
            line.style.insetInlineStart = tick / scale.total * 100 + '%';
            grid.append(line);
        }
        const list = find('[data-diagnostic-spans]');
        const detail = find('[data-diagnostic-detail]');
        detail.hidden = true;
        list.replaceChildren();
        let selected;
        for (const span of rows) {
            const item = make('li', 'diagnostics-item');
            const row = make('button', 'diagnostics-row');
            row.type = 'button';
            row.dataset.kind = kind(span, trace.rootSpanId);
            const operationName = labels[span.name] || span.name;
            const identity = span.tags?.['widget.key'] || span.tags?.['region.key'] || span.tags?.['data.query.key'];
            const name = identity ? operationName + ' · ' + identity : operationName;
            row.title = span.name + ' · start +' + milliseconds(span.offset) + ' · duration ' + milliseconds(span.durationMs) + ' · status ' + span.status;
            row.setAttribute('aria-label', name + ', start +' + milliseconds(span.offset) + ', duration ' + milliseconds(span.durationMs) + (span.status === 'Error' ? ', error' : '') + '. Inspect span');
            row.setAttribute('aria-expanded', 'false');
            row.setAttribute('aria-controls', 'derp-diagnostic-span-detail');
            const label = make('span', 'diagnostics-span-label');
            const operation = make('span', 'diagnostics-operation', name);
            operation.style.paddingInlineStart = span.depth * 1.1 + 'rem';
            label.append(operation, make('span', 'diagnostics-duration', milliseconds(span.durationMs)));
            const track = make('span', 'diagnostics-track');
            track.setAttribute('aria-hidden', 'true');
            const bar = make('span', 'diagnostics-bar');
            bar.style.insetInlineStart = 'min(' + span.left + '%, calc(100% - 3px))';
            bar.style.width = span.width + '%';
            track.append(bar);
            row.append(label, track);
            row.addEventListener('click', () => {
                const close = selected === row;
                selected?.setAttribute('aria-expanded', 'false');
                selected = close ? undefined : row;
                detail.hidden = close;
                if (close) return;
                row.setAttribute('aria-expanded', 'true');
                find('[data-diagnostic-detail-name]').textContent = span.name;
                const values = find('[data-diagnostic-detail-values]');
                values.replaceChildren();
                for (const [key, value] of [['Start', '+' + milliseconds(span.offset)], ['Duration', milliseconds(span.durationMs)],
                    ['Status', span.status], ['Span ID', span.spanId], ['Parent span ID', span.parentSpanId || 'None'],
                    ...Object.entries(span.tags || {})]) {
                    values.append(make('dt', '', key), make('dd', '', String(value)));
                }
            });
            item.append(row);
            list.append(item);
        }
        const copy = find('[data-diagnostic-copy]');
        copy.hidden = false;
        copy.onclick = async () => {
            const text = ['Screen: ' + trace.screenKey, 'Trace ID: ' + trace.traceId, 'Server: ' + total,
                metrics(trace), 'Layout: ' + (trace.layoutKey || 'not recorded'),
                ...(trace.workspaceRole ? ['Work as: ' + trace.workspaceRole] : []),
                ...(trace.layoutSource ? ['Layout source: ' + trace.layoutSource] : []),
                ...(trace.decisions || []).map(d => '#' + d.placementIndex + ' ' + d.widgetKey + ' → ' + d.regionKey + ': ' + d.code),
                ...rows.map(s => '  '.repeat(s.depth) + s.name + ' · +' + milliseconds(s.offset) + ' · ' + milliseconds(s.durationMs))].join('\n');
            try {
                await document.defaultView.navigator.clipboard.writeText(text);
                find('[data-diagnostic-copy-status]').textContent = 'Summary copied.';
            } catch (_) { find('[data-diagnostic-copy-status]').textContent = 'Copy unavailable. Select the trace ID below to copy it.'; }
        };
    }

    async function activate(shell) {
        const controller = new AbortController();
        const stop = () => controller.abort();
        window.addEventListener('pagehide', stop, { once: true });
        const timeout = setTimeout(stop, 8000);
        const pause = signal => new Promise((resolve, reject) => {
            const abort = () => { clearTimeout(timer); reject(new Error('Trace request cancelled.')); };
            const timer = setTimeout(() => { signal.removeEventListener('abort', abort); resolve(); }, 250);
            signal.addEventListener('abort', abort, { once: true });
            if (signal.aborted) abort();
        });
        try {
            const trace = await poll(shell.dataset.endpoint + encodeURIComponent(shell.dataset.traceId),
                window.fetch.bind(window), pause, controller.signal);
            if (trace && !controller.signal.aborted) render(shell, trace, document);
        } catch (_) {
            shell.querySelector('[data-diagnostic-status]').textContent = controller.signal.aborted
                ? 'Trace retrieval stopped.' : 'Trace unavailable or still pending. Reload with ?debug to try again.';
        } finally {
            clearTimeout(timeout);
            window.removeEventListener('pagehide', stop);
        }
    }
    if (typeof module !== 'undefined') module.exports = { timeline, waterfall, poll, render, metrics };
    if (typeof document !== 'undefined') {
        const start = () => {
            const shell = document.getElementById('derp-diagnostics');
            if (shell) activate(shell);
        };
        if (document.readyState === 'complete') start();
        else window.addEventListener('load', start, { once: true });
    }
})();

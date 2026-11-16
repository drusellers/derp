import mermaid from 'mermaid';

const source = document.querySelector('#erd-source');
const diagram = document.querySelector<HTMLElement>('#erd-diagram');
const viewport = document.querySelector<HTMLElement>('#erd-viewport');
const controls = document.querySelector<HTMLElement>('#erd-controls');
const status = document.querySelector<HTMLElement>('#erd-status');

async function render() {
  if (!source || !diagram || !viewport || !controls || !status) return;
  try {
    mermaid.initialize({
      startOnLoad: false,
      securityLevel: 'strict',
      theme: 'base',
      maxTextSize: 200000,
      maxEdges: 2000,
      er: { useMaxWidth: false },
    });
    const { svg } = await mermaid.render('erd-svg', source.textContent ?? '');
    diagram.innerHTML = svg;
    const graphic = diagram.querySelector('svg');
    if (!graphic) throw new Error('Missing diagram');
    // Mermaid's ER grammar stays type-first; reorder only the rendered columns.
    // Keep each column's measured width so long names and types never overlap.
    for (const node of Array.from(graphic.querySelectorAll<SVGGElement>('.node'))) {
      const types = Array.from(node.querySelectorAll<SVGGElement>('.attribute-type'));
      const names = Array.from(node.querySelectorAll<SVGGElement>('.attribute-name'));
      const keys = node.querySelector<SVGGElement>('.attribute-keys');
      if (!types.length || !names.length || !keys) continue;
      const position = (cell: SVGGElement) => cell.transform.baseVal.consolidate()!.matrix;
      const typeX = position(types[0]).e;
      const nameX = position(names[0]).e;
      const keyX = position(keys).e;
      const typeWidth = nameX - typeX;
      const nameWidth = keyX - nameX;
      for (const cell of names) {
        const { e, f } = position(cell);
        cell.setAttribute('transform', `translate(${e - typeWidth}, ${f})`);
      }
      for (const cell of types) {
        const { e, f } = position(cell);
        cell.setAttribute('transform', `translate(${e + nameWidth}, ${f})`);
      }
      // The first divider is horizontal; the second separates the first two columns.
      node.querySelectorAll('.divider')[1]?.setAttribute('transform', `translate(${nameWidth - typeWidth}, 0)`);
    }
    // Keep Mermaid in strict mode; add native SVG links from Razor-generated destinations.
    for (const entry of Array.from(document.querySelectorAll<HTMLElement>('[data-erd-node]'))) {
      const destination = entry.querySelector<HTMLAnchorElement>('h2 a');
      const node = graphic.querySelector<SVGGElement>(`.node[id*="entity-${entry.dataset.erdNode}-"]`);
      if (!destination || !node) continue;
      const link = document.createElementNS('http://www.w3.org/2000/svg', 'a');
      link.setAttribute('href', destination.getAttribute('href')!);
      link.setAttribute('aria-label', `Table definition: ${destination.textContent}`);
      link.setAttribute('tabindex', '0');
      node.before(link);
      link.append(node);
    }
    // Link only the cluster title, never the container holding independently linked tables.
    for (const destination of Array.from(document.querySelectorAll<HTMLAnchorElement>('[data-erd-assembly]'))) {
      const title = graphic.querySelector<SVGGElement>(`[id="erd-svg-${destination.dataset.erdAssembly}"] > .cluster-label`);
      if (!title) continue;
      const link = document.createElementNS('http://www.w3.org/2000/svg', 'a');
      link.setAttribute('href', destination.getAttribute('href')!);
      link.setAttribute('aria-label', `Assembly diagram: ${destination.textContent}`);
      link.setAttribute('tabindex', '0');
      link.classList.add('erd-assembly-link');
      title.before(link);
      link.append(title);
    }
    const naturalWidth = graphic.viewBox.baseVal.width;
    let width = 0;
    const fit = () => { width = Math.min(naturalWidth, viewport.clientWidth); resize(); };
    const resize = () => {
      graphic.style.width = `${width}px`;
      graphic.style.height = 'auto';
      graphic.style.maxWidth = 'none';
    };
    controls.addEventListener('click', (event) => {
      const action = (event.target as HTMLElement).closest<HTMLButtonElement>('[data-erd-zoom]')?.dataset.erdZoom;
      if (action === 'fit') fit();
      else if (action) {
        width = Math.max(200, Math.min(naturalWidth * 2, width * (action === 'in' ? 1.25 : 0.8)));
        resize();
      }
    });
    viewport.hidden = false;
    controls.hidden = false;
    fit();
    status.textContent = diagram.dataset.showColumns === 'true'
      ? 'Select a table to open its definition. Rows show columns and PK/FK keys; ? marks nullable types. Zoom in and scroll the page to explore.'
      : 'Select a table to open its definition. Select a subgraph title for its assembly diagram. Zoom in and scroll the page to explore.';
  } catch {
    status.textContent = 'The diagram could not be rendered. Table definitions and Mermaid source remain available below.';
  }
}
void render();

async function render() {
  const source = document.querySelector('#modules-source');
  const diagram = document.querySelector<HTMLElement>('#modules-diagram');
  const viewport = document.querySelector<HTMLElement>('#modules-viewport');
  const controls = document.querySelector<HTMLElement>('#modules-controls');
  const status = document.querySelector<HTMLElement>('#modules-status');
  if (!source || !diagram || !viewport || !controls || !status) return;
  try {
    const { default: mermaid } = await import('mermaid');
    mermaid.initialize({
      startOnLoad: false,
      securityLevel: 'strict',
      theme: 'base',
      flowchart: { useMaxWidth: false, htmlLabels: false },
    });
    const { svg } = await mermaid.render('modules-svg', source.textContent ?? '');
    diagram.innerHTML = svg;
    const graphic = diagram.querySelector('svg');
    if (!graphic) throw new Error('Missing module graph');
    const naturalWidth = graphic.viewBox.baseVal.width;
    let width = naturalWidth;
    const resize = () => {
      graphic.style.width = `${width}px`;
      graphic.style.height = 'auto';
      graphic.style.maxWidth = 'none';
    };
    const fit = () => { width = Math.min(naturalWidth, viewport.clientWidth); resize(); };
    controls.addEventListener('click', event => {
      const action = (event.target as HTMLElement).closest<HTMLElement>('[data-modules-zoom]')?.dataset.modulesZoom;
      if (action === 'fit') fit();
      else if (action === 'in' || action === 'out') {
        width = Math.max(200, Math.min(naturalWidth * 3, width * (action === 'in' ? 1.25 : 0.8)));
        resize();
      }
    });
    viewport.hidden = false;
    controls.hidden = false;
    fit();
    status.textContent = 'Arrows mean “depends on.” Zoom in to explore; the Modules page lists every direct dependency.';
  } catch {
    status.textContent = 'The diagram could not be rendered. Descriptions, direct dependencies and Mermaid source remain available below.';
  }
}
function setupDirectoryLinks() {
  const directory = document.querySelector<HTMLElement>('#modules-list');
  if (!directory) return;
  const reveal = (target: HTMLElement) => {
    for (let element: HTMLElement | null = target; element; element = element.parentElement)
      if (element instanceof HTMLDetailsElement) element.open = true;
  };
  const fromHash = () => {
    const target = document.getElementById(location.hash.slice(1));
    if (target && directory.contains(target)) { reveal(target); target.scrollIntoView(); }
  };
  // A dependency fragment may already be current after its group was collapsed.
  directory.addEventListener('click', event => {
    const link = (event.target as HTMLElement).closest<HTMLAnchorElement>('a[href^="#"]');
    const target = link ? document.getElementById(link.hash.slice(1)) : null;
    if (target && directory.contains(target)) reveal(target);
  });
  window.addEventListener('hashchange', fromHash);
  fromHash();
}
function setupDirectoryControls() {
  const controls = document.querySelector<HTMLElement>('#modules-directory-controls');
  if (!controls) return;
  controls.hidden = false;
  controls.addEventListener('click', event => {
    const action = (event.target as HTMLElement).closest<HTMLElement>('[data-module-groups]')?.dataset.moduleGroups;
    if (action !== 'expand' && action !== 'collapse') return;
    document.querySelectorAll<HTMLDetailsElement>('details.module-category').forEach(group => {
      group.open = action === 'expand';
    });
  });
}
setupDirectoryControls();
setupDirectoryLinks();
void render();

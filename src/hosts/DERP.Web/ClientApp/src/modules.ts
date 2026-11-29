import mermaid from 'mermaid';

async function render() {
  const source = document.querySelector('#modules-source');
  const diagram = document.querySelector<HTMLElement>('#modules-diagram');
  const viewport = document.querySelector<HTMLElement>('#modules-viewport');
  const controls = document.querySelector<HTMLElement>('#modules-controls');
  const status = document.querySelector<HTMLElement>('#modules-status');
  if (!source || !diagram || !viewport || !controls || !status) return;
  try {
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
    status.textContent = 'Arrows mean “depends on.” Zoom in to explore; the Modules tab lists every direct dependency.';
  } catch {
    status.textContent = 'The diagram could not be rendered. Descriptions, direct dependencies and Mermaid source remain available below.';
  }
}
function setupTabs() {
  const list = document.querySelector<HTMLElement>('[data-modules-tabs]');
  if (!list) return;
  const tabs = Array.from(list.querySelectorAll<HTMLAnchorElement>('a'));
  const panels = tabs.map(tab => document.querySelector<HTMLElement>(tab.hash)!);
  list.setAttribute('role', 'tablist');
  tabs.forEach((tab, index) => {
    tab.setAttribute('role', 'tab');
    tab.setAttribute('aria-controls', panels[index].id);
    panels[index].setAttribute('role', 'tabpanel');
    panels[index].tabIndex = 0;
  });
  const select = (index: number) => {
    tabs.forEach((tab, i) => {
      tab.setAttribute('aria-selected', String(i === index));
      tab.tabIndex = i === index ? 0 : -1;
      panels[i].hidden = i !== index;
    });
  };
  const fromHash = () => {
    const target = document.getElementById(location.hash.slice(1));
    const index = panels.findIndex(panel => panel === target || (target !== null && panel.contains(target)));
    select(index < 0 ? 0 : index);
    if (target && index >= 0) target.scrollIntoView();
  };
  tabs.forEach((tab, index) => {
    tab.addEventListener('click', event => {
      event.preventDefault();
      select(index);
      history.replaceState(null, '', tab.hash);
    });
    tab.addEventListener('keydown', event => {
      let next: number;
      if (event.key === 'ArrowRight') next = (index + 1) % tabs.length;
      else if (event.key === 'ArrowLeft') next = (index + tabs.length - 1) % tabs.length;
      else if (event.key === 'Home') next = 0;
      else if (event.key === 'End') next = tabs.length - 1;
      else return;
      event.preventDefault();
      tabs[next].click();
      tabs[next].focus();
    });
  });
  window.addEventListener('hashchange', fromHash);
  fromHash();
}
void render().then(setupTabs);

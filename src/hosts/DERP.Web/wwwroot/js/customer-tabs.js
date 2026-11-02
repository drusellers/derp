(() => {
    const root = document.querySelector("[data-customer-tabs]");
    const list = root?.querySelector("[data-tab-list]");
    if (!list) return;
    const tabs = [...list.querySelectorAll("[data-tab]")];
    const panels = [...root.querySelectorAll("[data-tab-panel]")];
    if (!tabs.length || tabs.some(tab => !panels.some(panel => panel.id === tab.hash.slice(1)))) return;
    list.setAttribute("role", "tablist");
    tabs.forEach(tab => {
        tab.setAttribute("role", "tab");
        tab.setAttribute("aria-controls", tab.hash.slice(1));
    });
    panels.forEach(panel => {
        panel.setAttribute("role", "tabpanel");
        panel.setAttribute("aria-labelledby", tabs.find(tab => tab.dataset.tab === panel.dataset.tabPanel).id);
        panel.tabIndex = 0;
    });
    const select = (tab, updateHash = true) => {
        tabs.forEach(candidate => {
            const active = candidate === tab;
            candidate.setAttribute("aria-selected", String(active));
            candidate.tabIndex = active ? 0 : -1;
        });
        panels.forEach(panel => { panel.hidden = panel.id !== tab.hash.slice(1); });
        if (updateHash) history.replaceState(null, "", tab.hash);
    };
    const fromHash = () => tabs.find(tab => tab.hash === location.hash);
    // A failed POST must reopen its own form, even if an old fragment names another tab.
    const initial = root.dataset.saveAttempt === "true" ? null : fromHash();
    select(initial ?? tabs.find(tab => tab.dataset.tab === root.dataset.activeTab) ?? tabs[0], false);
    tabs.forEach((tab, index) => {
        tab.addEventListener("click", event => { event.preventDefault(); select(tab); });
        tab.addEventListener("keydown", event => {
            let next;
            if (event.key === "ArrowRight") next = (index + 1) % tabs.length;
            else if (event.key === "ArrowLeft") next = (index + tabs.length - 1) % tabs.length;
            else if (event.key === "Home") next = 0;
            else if (event.key === "End") next = tabs.length - 1;
            else return;
            event.preventDefault();
            select(tabs[next]);
            tabs[next].focus();
        });
    });
    window.addEventListener("hashchange", () => { const tab = fromHash(); if (tab) select(tab, false); });
})();

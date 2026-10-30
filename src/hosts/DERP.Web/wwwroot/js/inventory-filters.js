// Native datalists remain usable without JavaScript; typing an exact code always works.
for (const input of document.querySelectorAll("[data-inventory-lookup]")) {
    const list = document.getElementById(input.getAttribute("list"));
    if (!list) continue;
    let timer;
    let pending;
    input.addEventListener("input", () => {
        clearTimeout(timer);
        pending?.abort();
        const query = input.value;
        timer = setTimeout(async () => {
            const controller = new AbortController();
            pending = controller;
            const url = new URL(input.dataset.lookupUrl, window.location.href);
            url.searchParams.set("kind", input.dataset.inventoryLookup);
            url.searchParams.set("query", query);
            try {
                const response = await fetch(url, { signal: controller.signal, cache: "no-store" });
                if (!response.ok || input.value !== query || controller.signal.aborted) return;
                const rows = await response.json();
                if (input.value !== query || controller.signal.aborted) return;
                list.replaceChildren(...rows.map(row => {
                    const option = document.createElement("option");
                    option.value = row.value;
                    option.textContent = row.label;
                    return option;
                }));
            } catch {
                // Keep the current suggestions and exact-code entry available after lookup failures.
            }
        }, 200);
    });
}

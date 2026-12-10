// Enhance native disclosure only; never persist state, move focus, or touch form values.
document.querySelectorAll(".process-drawer").forEach((drawer) => {
    drawer.addEventListener("toggle", () => {
        if (!drawer.open) return;
        const region = drawer.querySelector(".process-map");
        const current = region?.querySelector('[aria-current="step"]');
        if (!current) return;
        const bounds = region.getBoundingClientRect();
        const node = current.getBoundingClientRect();
        const labelWidth = 112;
        if (node.left < bounds.left + labelWidth || node.right > bounds.right) {
            region.scrollLeft += node.left - bounds.left - labelWidth - 20;
        }
    });
});

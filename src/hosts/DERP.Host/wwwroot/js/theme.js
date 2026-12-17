(() => {
    const storageKey = "derp.theme";
    const root = document.documentElement;
    const systemTheme = window.matchMedia("(prefers-color-scheme: dark)");
    let preference = null;

    try {
        const saved = window.localStorage.getItem(storageKey);
        if (saved === "light" || saved === "dark") {
            preference = saved;
            root.dataset.theme = saved;
        }
    } catch {
        // Storage may be disabled. The toggle still works for this page.
    }

    document.addEventListener("DOMContentLoaded", () => {
        const toggle = document.getElementById("theme-toggle");
        if (!toggle) return;

        function isDark() {
            if (preference !== null) return preference === "dark";
            return systemTheme.matches;
        }

        function updateToggle() {
            const dark = isDark();
            toggle.setAttribute("aria-pressed", String(dark));
            toggle.setAttribute("title", dark ? "Switch to light mode" : "Switch to dark mode");
        }

        toggle.addEventListener("click", () => {
            preference = isDark() ? "light" : "dark";
            root.dataset.theme = preference;
            updateToggle();
            try {
                window.localStorage.setItem(storageKey, preference);
            } catch {
                // Keep the in-memory choice even if persistence is unavailable.
            }
        });
        systemTheme.addEventListener("change", updateToggle);
        updateToggle();
        toggle.hidden = false;
    });
})();

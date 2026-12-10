// Enhance the posted select with HTML options; retain it as the no-JS fallback.
for (const picker of document.querySelectorAll("[data-stock-warehouse]")) {
    const form = picker.closest("form");
    const line = form.querySelector('[name="Input.LineNumber"]');
    const select = picker.querySelector("select");
    const trigger = picker.querySelector('[role="combobox"]');
    const value = picker.querySelector("#stock-warehouse-value");
    const list = picker.querySelector('[role="listbox"]');
    const help = picker.querySelector("#stock-warehouse-help");
    const stock = JSON.parse(picker.querySelector("[data-line-stock]").textContent);
    const number = new Intl.NumberFormat(undefined, { maximumFractionDigits: 4 });
    let options = [];
    let active = -1;

    function close() {
        list.hidden = true;
        trigger.setAttribute("aria-expanded", "false");
        trigger.removeAttribute("aria-activedescendant");
    }
    function highlight(index) {
        active = index;
        for (const [i, option] of options.entries()) option.classList.toggle("is-active", i === active);
        if (options[active]) {
            trigger.setAttribute("aria-activedescendant", options[active].id);
            options[active].scrollIntoView({ block: "nearest" });
        }
    }
    function open(index) {
        if (trigger.disabled || !options.length) return;
        list.hidden = false;
        trigger.setAttribute("aria-expanded", "true");
        highlight(index ?? Math.max(0, options.findIndex(option => option.dataset.code === select.value)));
    }
    function choose(index) {
        if (!options[index]) return;
        select.value = options[index].dataset.code;
        select.dispatchEvent(new Event("change", { bubbles: true }));
        render();
        trigger.focus();
    }
    function render() {
        close();
        const rows = stock[line.value] ?? [];
        trigger.disabled = !line.value || !rows.length;
        list.replaceChildren();
        for (const [i, row] of rows.entries()) {
            const option = document.createElement("div");
            option.id = "stock-warehouse-option-" + i;
            option.role = "option";
            option.dataset.code = row.Code;
            option.setAttribute("aria-selected", String(row.Code === select.value));
            const label = document.createElement("span");
            label.textContent = row.Label;
            const count = document.createElement("strong");
            count.className = "stock-warehouse__count";
            count.textContent = number.format(row.OnHand) + " " + row.Unit + " on hand";
            option.append(label, count);
            option.addEventListener("click", () => choose(i));
            list.append(option);
        }
        options = Array.from(list.children);
        const selected = rows.find(row => row.Code === select.value);
        value.textContent = selected
            ? selected.Label + " · " + number.format(selected.OnHand) + " " + selected.Unit + " on hand"
            : line.value ? "Select a warehouse" : "Select a line first";
        help.textContent = !line.value ? "Select an order line to see on-hand inventory. Counts are not reservations."
            : !rows.length ? "No warehouses are configured."
            : "Current on-hand inventory for this item. Counts are not reservations; shipping rechecks stock.";
    }
    // Keep focus on the combobox while clicking a non-focusable option.
    // Otherwise focusout hides the list before the option receives its click.
    list.addEventListener("mousedown", event => event.preventDefault());
    trigger.addEventListener("click", () => list.hidden ? open() : close());
    trigger.addEventListener("keydown", event => {
        if (["ArrowDown", "ArrowUp", "Home", "End", "Escape", "Enter", " "].includes(event.key)) {
            event.preventDefault();
            if (event.key === "Escape") close();
            else if (event.key === "Enter" || event.key === " ") list.hidden ? open() : choose(active);
            else if (event.key === "Home") open(0);
            else if (event.key === "End") open(options.length - 1);
            else if (list.hidden) open(event.key === "ArrowUp" ? options.length - 1 : undefined);
            else highlight((active + (event.key === "ArrowDown" ? 1 : -1) + options.length) % options.length);
        } else if (event.key === "Tab") close();
        else if (event.key.length === 1 && !event.ctrlKey && !event.metaKey) {
            const index = options.findIndex(option => option.textContent.toLowerCase().startsWith(event.key.toLowerCase()));
            if (index >= 0) open(index);
        }
    });
    line.addEventListener("change", () => {
        select.value = "";
        render();
    });
    document.addEventListener("pointerdown", event => { if (!picker.contains(event.target)) close(); });
    picker.addEventListener("focusout", event => { if (!picker.contains(event.relatedTarget)) close(); });
    // Hidden selects still submit. Move required validation to the visible control.
    select.addEventListener("invalid", event => {
        event.preventDefault();
        trigger.focus();
        help.textContent = "Select an order line and a warehouse before continuing.";
        trigger.setAttribute("aria-invalid", "true");
    });
    select.addEventListener("change", () => trigger.removeAttribute("aria-invalid"));
    select.hidden = true;
    trigger.hidden = false;
    render();
}

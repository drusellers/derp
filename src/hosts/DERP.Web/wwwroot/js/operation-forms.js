// The selector only navigates to a focused form; it never executes a command.
// Without JavaScript the explicit "Show form" button provides the same GET.
const selector = document.querySelector("[data-operation-selector]");
if (selector) {
    selector.querySelector("[data-operation-load]").hidden = true;
    selector.querySelector("select").addEventListener("change", () => selector.requestSubmit());
}

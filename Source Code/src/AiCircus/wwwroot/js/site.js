// Progressive enhancement only: every page works without this file.
(() => {
    const relative = new Intl.RelativeTimeFormat("ar-EG-u-nu-latn", { numeric: "auto" });
    const full = new Intl.DateTimeFormat("ar-EG-u-nu-latn", { dateStyle: "medium", timeStyle: "short" });
    const units = [["year", 31536000], ["month", 2592000], ["day", 86400], ["hour", 3600], ["minute", 60]];

    window.formatTimes = (root = document) => {
        for (const el of root.querySelectorAll("time[datetime]")) {
            const date = new Date(el.dateTime);
            const seconds = (date - Date.now()) / 1000;
            const unit = units.find(([, size]) => Math.abs(seconds) >= size);
            el.title = full.format(date);
            el.textContent = unit ? relative.format(Math.round(seconds / unit[1]), unit[0]) : "الآن";
        }
    };
    formatTimes();

    for (const form of document.querySelectorAll("form[data-autosubmit]"))
        form.addEventListener("change", event => { if (event.target.matches("select")) form.requestSubmit(); });

    // "/" jumps to search.
    document.addEventListener("keydown", event => {
        const search = document.querySelector("input[type=search]");
        if (event.key !== "/" || !search || event.target.closest("input, textarea, select")) return;
        event.preventDefault();
        search.focus();
    });

    for (const button of document.querySelectorAll("[data-copy]"))
        button.addEventListener("click", async () => {
            const label = button.querySelector("span");
            const before = label.textContent;
            try {
                await navigator.clipboard.writeText(button.dataset.copy);
                label.textContent = "تم النسخ";
            } catch {
                // Plain http on another machine has no clipboard API.
                label.textContent = "تعذّر النسخ";
            }
            setTimeout(() => label.textContent = before, 1500);
        });

    for (const input of document.querySelectorAll("[data-remember]")) {
        const key = input.dataset.remember;
        try {
            if (!input.value) input.value = localStorage.getItem(key) ?? "";
            input.form.addEventListener("submit", () => localStorage.setItem(key, input.value));
        } catch { /* storage can be blocked */ }
    }

    // The CSP forbids inline handlers, so destructive forms ask here.
    for (const form of document.querySelectorAll("form[data-confirm]"))
        form.addEventListener("submit", event => { if (!confirm(form.dataset.confirm)) event.preventDefault(); });

    for (const form of document.querySelectorAll("form[data-once]"))
        form.addEventListener("submit", () => form.querySelector("button[type=submit]").disabled = true);
    window.addEventListener("pageshow", () => {
        for (const button of document.querySelectorAll("form[data-once] button")) button.disabled = false;
    });

    const drop = document.querySelector(".drop");
    if (drop) {
        const file = drop.querySelector("input[type=file]");
        for (const name of ["dragenter", "dragover"])
            drop.addEventListener(name, event => { event.preventDefault(); drop.classList.add("over"); });
        for (const name of ["dragleave", "drop"])
            drop.addEventListener(name, () => drop.classList.remove("over"));
        drop.addEventListener("drop", event => { event.preventDefault(); file.files = event.dataTransfer.files; });
    }

    // Outline entries scroll to their heading in the rendered content.
    const content = document.getElementById("content");
    if (content) {
        // A block with any Arabic is right-to-left, even when it starts with an English word.
        for (const block of content.querySelectorAll("p, li, h1, h2, h3, h4, h5, h6, td, th"))
            block.dir = /[؀-ۿ]/.test(block.textContent) ? "rtl" : "ltr";
        const headings = [...content.querySelectorAll("h1, h2, h3, h4, h5, h6")];
        for (const entry of document.querySelectorAll("#outline li")) {
            const text = entry.firstChild?.textContent.trim() ?? "";
            const heading = headings.find(h => h.textContent.trim() !== "" && text.endsWith(h.textContent.trim()));
            if (!heading) continue;
            const link = document.createElement("button");
            link.type = "button";
            link.textContent = text;
            link.dir = "auto";
            link.addEventListener("click", () => heading.scrollIntoView({ behavior: "smooth" }));
            entry.firstChild.replaceWith(link, " ");
        }
    }
})();

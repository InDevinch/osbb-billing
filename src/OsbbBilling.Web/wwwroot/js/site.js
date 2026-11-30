(() => {
    // Видимі поля приймають звичний формат, а сервер отримує початкові імена та значення.
    function proxyFor(original, type) {
        const field = document.createElement("input");
        field.type = type;
        if (field.type !== type) return null;
        field.id = original.id;
        field.className = original.className;
        field.required = original.required;
        field.disabled = original.disabled;
        field.readOnly = original.readOnly;
        field.dataset.uiProxy = "true";
        field.dataset.fieldName = original.name;
        for (const attribute of ["aria-invalid", "aria-describedby", "autocomplete"])
            if (original.hasAttribute(attribute)) field.setAttribute(attribute, original.getAttribute(attribute));
        original.id += "-value";
        original.type = "hidden";
        original.before(field);
        return field;
    }

    document.querySelectorAll("input[data-month-start]").forEach(original => {
        const initial = original.value || original.getAttribute("value") || "";
        const field = proxyFor(original, "month");
        if (!field) return;
        field.value = initial.slice(0, 7);
        for (const bound of ["min", "max"])
            if (original.hasAttribute(bound)) field.setAttribute(bound, original.getAttribute(bound).slice(0, 7));
        const sync = () => { original.value = field.value ? field.value + "-01" : ""; field.setCustomValidity(""); };
        field.addEventListener("input", sync);
        field.addEventListener("change", sync);
        sync();
    });

    document.querySelectorAll('input[type="number"][step]').forEach(original => {
        const step = original.getAttribute("step");
        if (!step.includes(".")) return; // Кількість мешканців залишається цілим числом.
        const initial = original.value || original.getAttribute("value") || "";
        const field = proxyFor(original, "text");
        field.inputMode = "decimal";
        field.value = initial.replace(".", ",");
        const precision = step.split(".")[1].length;
        const sync = () => {
            const value = field.value.trim().replace(",", ".");
            original.value = value;
            let message = "";
            if (value) {
                if (!/^-?\d+(?:\.\d+)?$/.test(value)) message = "Вкажіть число з комою або крапкою, без розділювачів тисяч.";
                else if ((value.split(".")[1] || "").replace(/0+$/, "").length > precision)
                    message = `Допустима кількість знаків після коми: ${precision}.`;
                else if (original.hasAttribute("min") && Number(value) < Number(original.min))
                    message = `Мінімальне значення: ${original.min.replace(".", ",")}.`;
                else if (original.hasAttribute("max") && Number(value) > Number(original.max))
                    message = `Максимальне значення: ${original.max.replace(".", ",")}.`;
            }
            field.setCustomValidity(message);
        };
        field.addEventListener("input", sync);
        field.addEventListener("change", sync);
        sync();
    });

    document.querySelectorAll("[data-valmsg-for]").forEach((message, index) => {
        message.id ||= "field-error-" + index;
        message.setAttribute("aria-live", "polite");
        const name = message.getAttribute("data-valmsg-for");
        document.querySelectorAll("input, select, textarea").forEach(field => {
            if (field.name === name || field.dataset.fieldName === name) {
                const ids = new Set((field.getAttribute("aria-describedby") || "").split(" ").filter(Boolean));
                ids.add(message.id);
                field.setAttribute("aria-describedby", [...ids].join(" "));
            }
        });
    });

    document.querySelectorAll("form").forEach(form => {
        const clearError = event => {
            const field = event.target;
            if (!field.matches("input, select, textarea")) return;
            if (!field.dataset.uiProxy) field.setCustomValidity("");
            field.classList.remove("input-validation-error");
            field.removeAttribute("aria-invalid");
            const name = field.dataset.fieldName || field.name;
            form.querySelectorAll("[data-valmsg-for]").forEach(message => {
                if (message.getAttribute("data-valmsg-for") === name) {
                    message.textContent = "";
                    message.classList.remove("field-validation-error");
                }
            });
        };
        form.addEventListener("input", clearError);
        form.addEventListener("change", clearError);
        form.addEventListener("invalid", event => {
            event.target.setAttribute("aria-invalid", "true");
            if (event.target.validity.valueMissing)
                event.target.setCustomValidity(event.target.tagName === "SELECT" ? "Оберіть значення зі списку." : "Заповніть це поле.");
            else if (event.target.validity.typeMismatch)
                event.target.setCustomValidity("Перевірте формат цього значення.");
            else if (event.target.validity.stepMismatch)
                event.target.setCustomValidity("Вкажіть ціле число.");
            else if (event.target.validity.rangeUnderflow)
                event.target.setCustomValidity(`Мінімальне значення: ${event.target.min}.`);
            else if (event.target.validity.rangeOverflow)
                event.target.setCustomValidity(`Максимальне значення: ${event.target.max}.`);
        }, true);
        form.addEventListener("submit", event => {
            if (form.method.toLowerCase() !== "post" || event.defaultPrevented) return;
            if (form.dataset.submitting) { event.preventDefault(); return; }
            form.dataset.submitting = "true";
            form.setAttribute("aria-busy", "true");
            const button = event.submitter;
            if (button) {
                button.dataset.originalText = button.textContent;
                button.textContent = "Виконується…";
                button.disabled = true;
            }
        });
    });
    window.addEventListener("pageshow", () => {
        document.querySelectorAll("form[data-submitting]").forEach(form => {
            delete form.dataset.submitting;
            form.removeAttribute("aria-busy");
            form.querySelectorAll("[data-original-text]").forEach(button => {
                button.textContent = button.dataset.originalText;
                button.disabled = false;
                delete button.dataset.originalText;
            });
        });
    });

    const summary = document.querySelector(".validation-summary-errors");
    if (summary) { summary.tabIndex = -1; summary.focus(); }
    const current = location.pathname.replace(/\/Index\/?$/i, "").replace(/\/$/, "") || "/";
    document.querySelectorAll("nav").forEach(nav => {
        let selected = null;
        let longest = -1;
        nav.querySelectorAll("a[href]").forEach(link => {
            const path = new URL(link.href).pathname.replace(/\/$/, "") || "/";
            if ((current === path || path !== "/" && current.startsWith(path + "/")) && path.length > longest) {
                selected = link;
                longest = path.length;
            }
        });
        selected?.setAttribute("aria-current", "page");
    });
    document.addEventListener("click", event => {
        document.querySelectorAll("details.nav-group[open]").forEach(group => {
            if (!group.contains(event.target)) group.open = false;
        });
    });
    document.addEventListener("keydown", event => {
        if (event.key !== "Escape") return;
        document.querySelectorAll("details.nav-group[open]").forEach(group => {
            group.open = false;
            group.querySelector("summary").focus();
        });
    });
})();

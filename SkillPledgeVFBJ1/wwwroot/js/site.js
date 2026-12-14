(() => {
    document.addEventListener("click", (event) => {
        if (!(event.target instanceof Element)) {
            return;
        }

        const dismissButton = event.target.closest("[data-dismiss-alert]");
        if (dismissButton) {
            dismissButton.closest(".alert")?.remove();
        }

        if (event.target.closest("[data-print-page]")) {
            window.print();
        }
    });

    document.addEventListener("submit", (event) => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || !form.dataset.confirm) {
            return;
        }

        if (!window.confirm(form.dataset.confirm)) {
            event.preventDefault();
        }
    });

    const sidebar = document.getElementById("wp-sidebar");
    const menuToggle = document.getElementById("wp-menu-toggle");
    const backdrop = document.getElementById("wp-sidebar-backdrop");

    if (!sidebar || !menuToggle || !backdrop) {
        return;
    }

    const menuIcon = menuToggle.querySelector("use");
    const mobileLayout = window.matchMedia("(max-width: 991.98px)");

    const updateSidebarVisibility = () => {
        const hidden = mobileLayout.matches && !sidebar.classList.contains("is-open");
        sidebar.inert = hidden;
        sidebar.setAttribute("aria-hidden", String(hidden));
    };

    const closeMenu = (restoreFocus = false) => {
        sidebar.classList.remove("is-open");
        backdrop.classList.remove("is-visible");
        document.body.classList.remove("wp-menu-open");
        menuToggle.setAttribute("aria-expanded", "false");
        menuToggle.setAttribute("aria-label", "Open navigation");
        menuIcon?.setAttribute("href", "#wp-icon-menu");
        updateSidebarVisibility();
        if (restoreFocus) {
            menuToggle.focus();
        }
    };

    const openMenu = () => {
        sidebar.classList.add("is-open");
        backdrop.classList.add("is-visible");
        document.body.classList.add("wp-menu-open");
        menuToggle.setAttribute("aria-expanded", "true");
        menuToggle.setAttribute("aria-label", "Close navigation");
        menuIcon?.setAttribute("href", "#wp-icon-close");
        updateSidebarVisibility();
        sidebar.querySelector("a[href]")?.focus();
    };

    menuToggle.addEventListener("click", () => {
        if (sidebar.classList.contains("is-open")) {
            closeMenu(true);
        } else {
            openMenu();
        }
    });

    backdrop.addEventListener("click", () => closeMenu(true));

    sidebar.addEventListener("click", (event) => {
        if (event.target instanceof Element && event.target.closest("a[href]")) {
            closeMenu();
        }
    });

    document.addEventListener("keydown", (event) => {
        if (event.key === "Escape" && sidebar.classList.contains("is-open")) {
            closeMenu(true);
            return;
        }

        if (event.key === "Tab" && sidebar.classList.contains("is-open")) {
            const focusableItems = sidebar.querySelectorAll("a[href], button:not(:disabled), [tabindex]:not([tabindex='-1'])");
            const first = focusableItems[0];
            const last = focusableItems[focusableItems.length - 1];
            if (event.shiftKey && document.activeElement === first) {
                event.preventDefault();
                last?.focus();
            } else if (!event.shiftKey && document.activeElement === last) {
                event.preventDefault();
                first?.focus();
            }
        }
    });

    mobileLayout.addEventListener("change", (event) => {
        if (!event.matches) {
            closeMenu();
        } else {
            updateSidebarVisibility();
        }
    });

    updateSidebarVisibility();
})();

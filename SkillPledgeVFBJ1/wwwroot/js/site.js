(() => {
    const root = document.documentElement;
    const seasonalThemeAvailable = root.dataset.seasonalThemeAvailable === "true";
    const seasonalThemeToggle = document.querySelector("[data-seasonal-theme-toggle]");
    const seasonalThemeState = document.querySelector("[data-seasonal-theme-state]");
    const seasonalThemePreferenceKey = "skillpledge-seasonal-theme";
    let preferenceStorage = null;
    let seasonalThemeEnabled = seasonalThemeAvailable;

    try {
        preferenceStorage = window.localStorage;
        seasonalThemeEnabled = seasonalThemeAvailable &&
            preferenceStorage.getItem(seasonalThemePreferenceKey) !== "disabled";
    } catch {
        preferenceStorage = null;
    }

    const applySeasonalTheme = (enabled, persistPreference = false) => {
        seasonalThemeEnabled = seasonalThemeAvailable && enabled;
        if (seasonalThemeEnabled) {
            root.dataset.theme = "seasonal";
        } else {
            delete root.dataset.theme;
        }

        if (seasonalThemeToggle) {
            seasonalThemeToggle.setAttribute("aria-pressed", String(seasonalThemeEnabled));
            seasonalThemeToggle.setAttribute(
                "aria-label",
                `Seasonal theme, currently ${seasonalThemeEnabled ? "on" : "off"}`);
            if (seasonalThemeState) {
                seasonalThemeState.textContent = seasonalThemeEnabled ? "On" : "Off";
            }
            seasonalThemeToggle.disabled = false;
        }

        if (persistPreference && preferenceStorage) {
            try {
                preferenceStorage.setItem(
                    seasonalThemePreferenceKey,
                    seasonalThemeEnabled ? "enabled" : "disabled");
            } catch {
                preferenceStorage = null;
            }
        }
    };

    applySeasonalTheme(seasonalThemeEnabled);
    seasonalThemeToggle?.addEventListener("click", () => {
        applySeasonalTheme(!seasonalThemeEnabled, true);
    });

    document.querySelectorAll("[data-trim-whitespace]").forEach(input => {
        input.addEventListener("input", () => {
            input.value = input.value.trim();
        });
    });

    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    if (seasonalThemeEnabled && !reducedMotion) {
        document.querySelectorAll("[data-seasonal-snow]").forEach(snowScene => {
            for (let index = 0; index < 32; index += 1) {
                const duration = 5 + Math.random() * 8;
                const snowflake = document.createElement("span");
                snowflake.className = "wp-seasonal-snowflake";
                snowflake.style.left = `${Math.random() * 100}%`;
                snowflake.style.setProperty("--snow-duration", `${duration}s`);
                snowflake.style.setProperty("--snow-delay", `${-Math.random() * duration}s`);
                snowflake.style.setProperty("--snow-size", `${0.45 + Math.random() * 0.65}rem`);
                snowflake.style.color = index % 3 === 0
                    ? "rgba(201, 224, 242, .82)"
                    : "rgba(250, 248, 243, .76)";
                snowScene.appendChild(snowflake);
            }
        });
    }

    const liveClock = document.getElementById("live-clock");
    const elapsedTimer = document.getElementById("elapsed-shift-time");
    if (liveClock || elapsedTimer) {
        const updateShiftClock = () => {
            if (liveClock) {
                liveClock.textContent = new Date().toLocaleTimeString([], {
                    hour: "2-digit",
                    minute: "2-digit",
                    second: "2-digit",
                    hour12: false
                });
            }

            if (elapsedTimer) {
                const startedAt = Number(elapsedTimer.dataset.startedAt);
                if (!Number.isFinite(startedAt)) {
                    return;
                }

                const elapsedSeconds = Math.max(0, Math.floor((Date.now() - startedAt) / 1000));
                const hours = String(Math.floor(elapsedSeconds / 3600)).padStart(2, "0");
                const minutes = String(Math.floor((elapsedSeconds % 3600) / 60)).padStart(2, "0");
                const seconds = String(elapsedSeconds % 60).padStart(2, "0");
                elapsedTimer.textContent = `${hours}:${minutes}:${seconds}`;
            }
        };

        updateShiftClock();
        window.setInterval(updateShiftClock, 1000);
    }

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
        if (!(form instanceof HTMLFormElement)) {
            return;
        }

        if (form.dataset.confirm && !window.confirm(form.dataset.confirm)) {
            event.preventDefault();
            return;
        }

        if (event.defaultPrevented) {
            return;
        }

        const submitButton = event.submitter instanceof HTMLButtonElement
            ? event.submitter
            : form.querySelector("button[type='submit'], button:not([type]), input[type='submit']");
        if (submitButton) {
            submitButton.disabled = true;
            submitButton.setAttribute("aria-busy", "true");
            if (submitButton instanceof HTMLButtonElement) {
                submitButton.textContent = submitButton.dataset.loadingLabel || "Submitting…";
                submitButton.insertAdjacentHTML(
                    "beforeend",
                    '<span class="spinner-border spinner-border-sm ms-2" aria-hidden="true"></span>');
            } else {
                submitButton.value = submitButton.dataset.loadingLabel || "Submitting…";
            }
        }

        form.setAttribute("aria-busy", "true");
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

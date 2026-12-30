// The button for light and dark mode. Without a choice, the site follows the system.
(() => {
  const root = document.documentElement;
  const system = matchMedia("(prefers-color-scheme: dark)");
  const themes = ["light", "dark"];
  let choice = null;
  try { choice = localStorage.getItem("theme"); } catch { /* Storage can be blocked. The button still works on this page. */ }
  if (!themes.includes(choice)) choice = null;

  const isDark = () => (choice ? choice === "dark" : system.matches);

  function apply() {
    if (choice) root.dataset.theme = choice;
    else delete root.dataset.theme;
    for (const source of document.querySelectorAll("picture source[srcset*='-dark']")) {
      source.media = choice ? (choice === "dark" ? "all" : "not all") : system.media;
    }
    document.querySelector(".theme")?.setAttribute("aria-pressed", String(isDark()));
  }

  apply();
  system.addEventListener("change", apply);
  document.addEventListener("DOMContentLoaded", () => {
    const button = document.querySelector(".theme");
    button.hidden = false;
    button.addEventListener("click", () => {
      const next = isDark() ? "light" : "dark";
      // Choosing what the system has means following it again.
      choice = (next === "dark") === system.matches ? null : next;
      try {
        if (choice) localStorage.setItem("theme", choice);
        else localStorage.removeItem("theme");
      } catch { /* See above. */ }
      apply();
    });
    apply();
  });
})();

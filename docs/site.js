// Movement on the home page. Without this script everything is simply there.
(() => {
  const still = matchMedia("(prefers-reduced-motion: reduce)");

  // The archive opens as it moves up the window. Whoever takes the zip keeps it.
  const zipper = document.querySelector(".zipper");
  const slider = zipper.querySelector("input");
  const files = [...document.querySelectorAll(".zip li")];
  const thumb = 28;
  let isTaken = still.matches;

  function open(share) {
    zipper.style.setProperty("--at", `calc(${thumb / 2}px + (100% - ${thumb}px) * ${share})`);
    files.forEach((file, i) => file.classList.toggle("in", share < (i + 0.5) / files.length));
  }

  function follow() {
    if (isTaken) return;
    const top = zipper.getBoundingClientRect().top / innerHeight;
    const share = Math.min(1, Math.max(0, (0.8 - top) / 0.5));
    slider.value = share * 100;
    open(share);
  }

  slider.hidden = false;
  document.querySelector(".hint").hidden = false;
  slider.addEventListener("input", () => {
    isTaken = true;
    open(slider.value / 100);
  });
  let isAsked = false;
  function ask() {
    if (isAsked) return;
    isAsked = true;
    requestAnimationFrame(() => { isAsked = false; follow(); });
  }
  addEventListener("scroll", ask, { passive: true });
  addEventListener("resize", ask);
  slider.step = "any";
  if (isTaken) open(1);
  else follow();

  // Four programs beside each other do not fit on a phone.
  if (matchMedia("(max-width: 800px)").matches && document.querySelector("#vs0").checked) document.querySelector("#vs1").checked = true;

  // The rest comes in once. Things beside each other follow one after the other.
  const seen = new IntersectionObserver((entries) => {
    entries.filter((e) => e.isIntersecting).forEach((entry, i) => {
      entry.target.style.transitionDelay = `${i * 60}ms`;
      entry.target.classList.remove("wait");
      seen.unobserve(entry.target);
    });
  }, { rootMargin: "0px 0px -8% 0px" });
  for (const part of document.querySelectorAll(".intro, .zip, .hint, .split > *:not(.layers), .layer, .more article, .versus > *, #formats")) {
    if (part.getBoundingClientRect().top < innerHeight) continue;
    part.classList.add("reveal", "wait");
    seen.observe(part);
  }
})();

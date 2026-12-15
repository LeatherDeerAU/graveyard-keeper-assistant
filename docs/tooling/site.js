const modal = document.querySelector("dialog");
document.addEventListener("click", (e) => {
  const target = e.target.closest("[data-zoom]");
  if (!target || e.ctrlKey || e.metaKey || e.shiftKey) return;
  e.preventDefault();
  const pic = modal.querySelector("img");
  pic.src = target.href;
  pic.alt = target.querySelector("img").alt;
  modal.querySelector("a").href = target.href;
  modal.showModal();
});
modal.querySelector("button").onclick = () => modal.close();
modal.addEventListener("click", (e) => {
  if (e.target === modal) modal.close();
});
const filters = document.querySelector(".filters");
if (filters) {
  const entries = [...document.querySelectorAll(".ref")];
  let limit = 6;
  const more = document.querySelector("#more");
  const apply = () => {
    const word = document
      .querySelector("#search")
      .value.toLocaleLowerCase()
      .trim();
    let total = 0;
    for (const entry of entries) {
      entry.hidden =
        !entry.textContent.toLocaleLowerCase().includes(word) ||
        ["kind", "mechanic", "need"].some((k) => {
          const v = document.getElementById(k).value;
          return v && !entry.dataset[k].split("|").includes(v);
        });
      if (!entry.hidden) {
        total++;
        entry.hidden = total > limit;
      }
    }
    more.hidden = total <= limit;
    document.querySelector("#count").textContent = total
      ? "Показано " + Math.min(limit, total) + " из " + total + " подходящих"
      : "Совпадений нет. Измени запрос или сбрось фильтры.";
  };
  more.onclick = () => {
    limit += 12;
    apply();
  };
  filters.oninput = filters.onchange = () => {
    limit = 6;
    apply();
  };
  document.querySelector("#reset").onclick = () => {
    filters.querySelectorAll("input,select").forEach((el) => (el.value = ""));
    apply();
  };
  apply();
  const reveal = () => {
    const target = document.getElementById(location.hash.slice(1));
    const card = target && target.closest(".ref");
    if (!card) return;
    if (card.hidden) {
      filters.querySelectorAll("input,select").forEach((el) => (el.value = ""));
      limit = Math.max(limit, entries.indexOf(card) + 1);
      apply();
    }
    requestAnimationFrame(() => target.scrollIntoView());
  };
  window.addEventListener("hashchange", reveal);
  reveal();
}
const episodes = document.querySelector(".episodes");
if (episodes)
  episodes.addEventListener("click", () =>
    episodes.setAttribute(
      "aria-expanded",
      episodes.getAttribute("aria-expanded") === "false",
    ),
  );

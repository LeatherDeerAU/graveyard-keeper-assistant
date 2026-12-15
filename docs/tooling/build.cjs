// Build both offline atlases from the matching USER_FLOWS.md pages.
const fs = require("node:fs");
const path = require("node:path");
const docs = path.resolve(__dirname, "..");
const esc = (s) => s.replaceAll("&", "&amp;").replaceAll('"', "&quot;")
  .replaceAll("<", "&lt;").replaceAll(">", "&gt;");
const slug = (s) => s.toLowerCase().replace(/[^\p{L}\d]+/gu, "-").replace(/^-|-$/g, "");
const locales = {
  ru: {
    index: "index.ru.html", source: "ru/", other: "en", switchTo: "English",
    title: "Блокнот хранителя", contents: "Оглавление", routes: "Маршруты игрока",
    skip: "К содержанию", nav: "Разделы", top: "Наверх", markdown: "Версия Markdown",
    close: "Закрыть", open: "Открыть оригинал", pick: "Выбрать маршрут",
    intro: "Пошаговые примеры от поиска вещей до закрепления цели.",
    gallery: "Демо Nexus", teaser: "Возможности блокнота и поручение Звездочёта на русском.",
  },
  en: {
    index: "index.html", source: "", other: "ru", switchTo: "Русский",
    title: "Keeper Assistant", contents: "Contents", routes: "Player walkthroughs",
    skip: "Skip to content", nav: "Sections", top: "Back to top", markdown: "Markdown version",
    close: "Close", open: "Open original", pick: "Choose a walkthrough",
    intro: "Step-by-step examples from finding items to pinning a goal.",
    gallery: "Nexus gallery", teaser: "Explore the notebook and follow the Astrologer’s request in English.",
  },
};

function page(lang, product, content) {
  const t = locales[lang];
  const file = (product ? "product/" : "") + t.index;
  const title = product ? t.routes : t.title;
  const prefix = product ? "../" : "";
  const nav = [[t.index, t.contents], ["product/" + t.index, t.routes]]
    .map(([url, label]) => `<a ${url === file ? 'aria-current="page"' : ""} href="${prefix + url}">${label}</a>`)
    .join("");
  const html = `<!doctype html>
<html lang="${lang}"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>${title} · Graveyard Keeper</title><link rel="stylesheet" href="${prefix}tooling/site.css">
<a class="skip" href="#main">${t.skip}</a><header><nav aria-label="${t.nav}">${nav}
<a lang="${t.other}" hreflang="${t.other}" href="${locales[t.other].index}">${t.switchTo}</a></nav></header>
<main id="main"><div class="mast"><p>Graveyard Keeper</p><h1>${title}</h1></div>
${content}</main><footer><a href="#main">${t.top} ↑</a> ·
<a href="${prefix + t.source + (product ? "USER_FLOWS.md" : "README.md")}">${t.markdown}</a></footer>
<dialog><button autofocus>${t.close} ×</button><img alt=""><a target="_blank" rel="noopener">${t.open} ↗</a></dialog>
<script src="${prefix}tooling/site.js"></script></html>\n`;
  fs.writeFileSync(path.join(docs, file), html);
}

function home(lang) {
  const t = locales[lang];
  const cards = [[t.routes, "product/" + t.index, "product/screenshots/carrot-detail.webp", t.intro]];
  for (const code of [lang, t.other]) {
    const base = "nexus/" + code + "/";
    cards.push([locales[code].gallery, base + "nexus-draft.html", base + "00.jpeg", locales[code].teaser]);
  }
  const entries = cards.map(([title, url, image, copy]) =>
    `<article><a class="cover" href="${url}"><img src="${image}" alt="${title}"></a>
<h2><a href="${url}">${title} ↗</a></h2><p>${copy}</p></article>`);
  page(lang, false, `<div class="doors">${entries.join("\n")}</div>`);
}

function figure(caption, src) {
  const preview = "product/previews/" + path.posix.parse(src).name + ".webp";
  const thumb = fs.existsSync(path.join(docs, preview)) ? preview : src;
  return `<figure><a href="../${esc(src)}" data-zoom><img src="../${esc(thumb)}" alt="${esc(caption)}" loading="lazy"></a>
<figcaption>${esc(caption)}</figcaption></figure>`;
}

function atlas(lang, marked) {
  const t = locales[lang];
  const source = t.source + "USER_FLOWS.md";
  const markdown = fs.readFileSync(path.join(docs, source), "utf8").replaceAll("\r\n", "\n");
  const render = (s) => marked.parse(s.trim()).replace(/href="(?!https?:|#|mailto:)([^"]+)"/gi,
    (_, url) => `href="${path.posix.join("..", t.source, url)}"`);
  const [intro, ...sections] = markdown.split(/^## /m);
  const links = new Map();
  const articles = sections.map((section) => {
    const [heading, ...lines] = section.trim().split("\n");
    const id = slug(heading);
    if (!id || links.has(id)) throw new Error("Missing or duplicate route ID for " + heading);
    links.set(id, `<a href="#${id}">${esc(heading)}</a>`);
    const images = [];
    const text = lines.join("\n").replace(/!\[([^\]]*)\]\(([^)]+)\)/g, (_, caption, src) => {
      images.push(figure(caption, path.posix.join(t.source, src)));
      return "";
    });
    return `<article id="${id}" class="entry"><h3>${esc(heading)}</h3>
${render(text)}<div class="pictures${images.length > 1 ? " pair" : ""}">${images.join("\n")}</div></article>`;
  });
  if (!articles.length) throw new Error("Missing routes in " + source);
  // The HTML header has its own language switch.
  const description = intro.split("\n").slice(1).filter(line => !line.includes("USER_FLOWS.md")).join("\n");
  page(lang, true, `<div id="routes" class="layout">
<nav class="rail" aria-label="${t.pick}"><button class="episodes" aria-expanded="false">${t.pick}</button>
${Array.from(links.values()).join("\n")}</nav>
<div class="content"><div class="version">${render(description)}</div>
${articles.join("\n")}</div></div>`);
}

import("marked").then(({ marked }) => {
  for (const lang of Object.keys(locales)) {
    home(lang);
    atlas(lang, marked);
  }
}).catch((e) => {
  console.error(e);
  process.exitCode = 1;
});

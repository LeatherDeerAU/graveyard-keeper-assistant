const assert = require("node:assert/strict");
const fs = require("node:fs/promises");
const path = require("node:path");
const sharp = require("sharp");
const { createCanvas, GlobalFonts, loadImage } = require("@napi-rs/canvas");
const { version, summary, slides } = require("./gallery.json");

const W = 1920, H = 1080;
const ink = "#0c2220", cream = "#fff1d2", gold = "#ffd081";
const ui = "Arial", display = "Georgia";
const read = file => fs.readFile(path.join(__dirname, file), "utf8");
const escape = s => s.replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;").replaceAll('"', "&quot;");
const pad = n => String(n).padStart(2, "0");

// Use the full screenshot only when the surrounding game UI is part of the story.
async function sources(root) {
  const direct = await fs.stat(path.join(root, "frames.jsonl")).catch(e => {
    if (e.code !== "ENOENT") throw e;
  });
  const dir = direct ? root : path.join(root, "originals", version);
  const rows = (await fs.readFile(path.join(dir, "frames.jsonl"), "utf8")).trim().split(/\r?\n/).map(line => JSON.parse(line));
  assert.equal(new Set(rows.map(r => r.sha256)).size, 1, "Mixed runtime revisions");
  const frames = new Map(rows.map(row => [row.id, row]));
  assert.equal(frames.size, rows.length, "Duplicate frame id");
  return async ([key, left, top, width, height, scope], lang) => {
    const id = key + "-" + lang;
    const row = frames.get(id);
    assert.ok(row && row.language === lang, "Missing localized frame " + id);
    assert.ok(!row.checks.some(c => !c.passed) && !row.textAudit?.identifiers.length, "Check frame " + id);
    const screen = scope === "screen";
    const image = sharp(path.join(dir, id + (screen ? ".png" : "-window.png")));
    const info = await image.metadata();
    assert.deepEqual([info.width, info.height], screen ? [2560, 1440] : [row.width, row.height], id);
    if (width) image.extract({ left, top, width, height });
    return loadImage(await image.png().toBuffer());
  };
}

function type(ctx, str, font, max, x, y, limit, color = cream, min = max) {
  const rows = str.split("\n");
  for (let size = max; size >= min; size--) {
    ctx.font = "bold " + size + "px " + font;
    if (rows.some(s => ctx.measureText(s).width > limit)) continue;
    ctx.fillStyle = color;
    for (const s of rows) {
      ctx.fillText(s, x, y);
      y += Math.round(size * 1.1);
    }
    return y;
  }
  throw Error("Text overflow: " + str);
}

function paragraph(ctx, str, x, y, width, size = 41) {
  ctx.font = size + "px " + ui;
  ctx.fillStyle = "#fff5e3";
  const lines = [];
  for (const part of str.split("\n")) {
    let line = "";
    for (const word of part.split(" ")) {
      const next = line ? line + " " + word : word;
      if (ctx.measureText(next).width > width) {
        lines.push(line);
        line = word;
      } else line = next;
    }
    lines.push(line);
  }
  for (const line of lines) {
    assert.ok(y < H - 55 && ctx.measureText(line).width <= width, str);
    ctx.fillText(line, x, y);
    y += Math.round(size * 1.32);
  }
  return y;
}

function section(ctx, label, y, limit = 850) {
  ctx.fillStyle = gold;
  for (let i = -3; i <= 3; i++) {
    const half = (4 - Math.abs(i)) * 4;
    ctx.fillRect(96 - half, y - 14 + i * 4, half * 2, 4);
  }
  ctx.fillRect(119, y - 13, 61, 2);
  type(ctx, label.toUpperCase(), ui, 31, 204, y, limit, gold, 27);
}

function fade(ctx, axis, stops) {
  const gradient = axis === "x" ? ctx.createLinearGradient(0, 0, W, 0) : ctx.createLinearGradient(0, 0, 0, H);
  for (const [pos, alpha] of stops) gradient.addColorStop(pos, ink + alpha);
  ctx.fillStyle = gradient;
  ctx.fillRect(0, 0, W, H);
}

// A frame always shows the original aspect ratio. Gold corners separate UI from scenery.
function panel(ctx, img, cx, cy, width, height) {
  const scale = Math.min(width / img.width, height / img.height);
  const w = Math.round(img.width * scale), h = Math.round(img.height * scale);
  const x = Math.round(cx - w / 2), y = Math.round(cy - h / 2);
  assert.ok(x > 0 && y > 0 && x + w < W && y + h < H);
  ctx.save();
  ctx.shadowColor = "#030d0bcb";
  ctx.shadowBlur = 44;
  ctx.shadowOffsetY = 18;
  ctx.fillStyle = "#171f24";
  ctx.fillRect(x, y, w, h);
  ctx.restore();
  ctx.drawImage(img, x, y, w, h);
  ctx.strokeStyle = "#f4d09785";
  ctx.strokeRect(x - 1, y - 1, w + 2, h + 2);
  ctx.fillStyle = "#e1b46c";
  for (const a of [0, 1]) for (const b of [0, 1]) {
    const u = x - 4 + a * (w + 8), v = y - 4 + b * (h + 8);
    ctx.fillRect(u, v, a ? -30 : 30, b ? -4 : 4);
    ctx.fillRect(u, v, a ? -4 : 4, b ? -30 : 30);
  }
}

function scene(ctx, image, x, y, w, h) {
  const k = Math.max(w / image.width, h / image.height);
  const sw = w / k, sh = h / k;
  ctx.drawImage(image, (image.width - sw) / 2, (image.height - sh) / 2, sw, sh, x, y, w, h);
}

async function slideImage(slide, lang, source) {
  const { title, body, labels, section: label } = slide[lang];
  const canvas = createCanvas(W, H), ctx = canvas.getContext("2d");
  const images = await Promise.all(slide.frames.map(frame => source(frame, lang)));
  const bg = slide.scene && await source(slide.scene, lang);
  ctx.fillStyle = ink;
  ctx.fillRect(0, 0, W, H);
  switch (slide.layout) {
    case "cover": {
      // Only the illustrated right page of the archived cover is used in either language.
      const art = await loadImage(path.join(__dirname, "cover-source.jpg"));
      ctx.drawImage(art, 884, 0, W - 884, H, 884, 0, W - 884, H);
      fade(ctx, "x", [[.461, "ff"], [.49, "00"]]);
      section(ctx, label, 263);
      type(ctx, title, display, 154, 72, 434, 802, cream, 115);
      paragraph(ctx, body, 80, 736, 800, 44);
      break;
    }
    case "feature": {
      scene(ctx, bg, 706, 0, 1214, H);
      fade(ctx, "x", [[.37, "ff"], [.59, "fe"], [.645, "00"]]);
      const multiline = title.includes("\n");
      section(ctx, label, multiline ? 66 : 109);
      const end = type(ctx, title, display, multiline ? 83 : 107, 76, multiline ? 155 : 240, 1040, cream, 70);
      assert.ok(end < 370, title);
      assert.ok(paragraph(ctx, body, 82, 323, 1082, 40) <= 460, body);
      if (images.length === 1) panel(ctx, images[0], 615, 708, 1066, 510);
      else {
        panel(ctx, images[0], 421, 555, 678, 220);
        panel(ctx, images[1], 615, 853, 1066, 259);
      }
      break;
    }
    case "pair": {
      scene(ctx, bg, 0, 0, W, H);
      fade(ctx, "y", [[0, "ff"], [.32, "f3"], [.68, "98"], [1, "ea"]]);
      section(ctx, label, 103);
      type(ctx, title, display, 96, 76, 223, 1770, cream, 68);
      type(ctx, body, ui, 40, 82, 309, 1760, cream, 33);
      const left = slide.leftWidth;
      const right = W - 230 - left;
      const heights = images.map((img, i) => Math.min(532, Math.round(img.height * (i ? right : left) / img.width)));
      const top = Math.round(710 - Math.max(...heights) / 2);
      for (const [i, width] of [left, right].entries()) {
        const x = i ? W - 82 - right : 82;
        type(ctx, labels[i], ui, 39, x, top - 35, width, gold, 30);
        const h = heights[i];
        panel(ctx, images[i], x + width / 2, top + h / 2, width, h + 1);
      }
      break;
    }
    case "wide":
      scene(ctx, bg, 0, 0, W, H);
      fade(ctx, "y", [[0, "ff"], [.32, "f1"], [.74, "94"], [1, "b8"]]);
      section(ctx, label, 90);
      type(ctx, title, display, 93, 76, 209, 1760, cream, 68);
      type(ctx, body, ui, 38, 82, 286, 1760, cream, 33);
      panel(ctx, images[0], 960, 677, 1580, 614);
      break;
    case "hud": {
      scene(ctx, bg, 0, 0, W, H);
      fade(ctx, "x", [[0, "48"], [.63, "00"]]);
      // Multiply horizontal and vertical falloff so the player remains fully visible.
      const shade = createCanvas(1210, 660), fog = shade.getContext("2d");
      fade(fog, "x", [[0, "ff"], [.47, "ef"], [.63, "00"]]);
      fog.globalCompositeOperation = "destination-in";
      fade(fog, "y", [[0, "ff"], [.37, "f1"], [.61, "00"]]);
      ctx.drawImage(shade, 0, 0);
      section(ctx, label, 105);
      type(ctx, title, display, 87, 76, 222, 960, cream, 65);
      assert.ok(paragraph(ctx, body, 82, 316, 865, 41) < 550, body);
      break;
    }
    case "world":
      scene(ctx, bg, 0, 280, W, 800);
      section(ctx, label, 74);
      type(ctx, title, display, 85, 76, 170, 1750, cream, 61);
      type(ctx, body, ui, 38, 82, 240, 1760, cream, 31);
      break;
    case "single":
    case "stack":
    case "field": {
      scene(ctx, bg, 0, 0, W, H);
      const field = slide.layout === "field";
      fade(ctx, "x", [[0, "ff"], [.34, "f8"], [.59, field ? "00" : "9f"], [1, field ? "00" : "77"]]);
      const start = title.split("\n").length > 2 ? 205 : 260;
      section(ctx, label, start, 510);
      const next = type(ctx, title, display, 92, 75, start + 130, 618, cream, 63);
      paragraph(ctx, body, 82, next + 12, 610);
      if (slide.layout === "single") panel(ctx, images[0], 1297, 540, 1082, 845);
      if (slide.layout === "stack") {
        for (const [i, img] of images.entries()) {
          const y = 521 + i * 363;
          const h = Math.round(img.height * 1082 / img.width);
          type(ctx, labels[i], ui, 37, 756, y - h - 32, 1082, gold);
          panel(ctx, img, 1297, y - h / 2, 1082, h + 1);
        }
      }
      break;
    }
    default: throw Error("Unknown slide layout " + slide.layout);
  }
  const raster = canvas.toBuffer("image/png");
  for (const quality of [95, 92, 89, 86, 82]) {
    const jpg = await sharp(raster).jpeg({ quality, chromaSubsampling: "4:4:4", mozjpeg: true }).toBuffer();
    if (jpg.length <= 850000) return jpg;
  }
  throw Error("Image exceeds limit: " + slide.file);
}

function preview(raw) {
  const formatted = escape(raw.trim()).replace(/\[(\/?)(b|i)\]/g, "<$1$2>")
    .replace(/\[url=(https:\/\/[^\]]+)\](.*?)\[\/url\]/g, '<a href="$1">$2</a>')
    .replace(/\[list\]\s*([\s\S]*?)\[\/list\]/g, (_, list) => "<ul>" +
      list.split("[*]").slice(1).map(s => "<li>" + s.trim() + "</li>").join("") + "</ul>");
  assert.doesNotMatch(formatted, /\[\/?(?:b|i|url|list|\*)[\]=]/);
  return formatted.split(/\r?\n\r?\n/).map(s => s.startsWith("<ul>") ? s :
    "<p>" + s.replace(/\r?\n/g, "<br>") + "</p>").join("\n");
}

async function build(dir, lang, getImage) {
  const description = await read(lang === "ru" ? "description.bbcode.txt" : "description.en.bbcode.txt");
  const order = [], images = [], figures = [];
  for (const [i, slide] of slides.entries()) {
    assert.match(slide.id, /^[\w-]+$/);
    assert.match(slide.file, /^(?:00\.jpeg|gallery\/[\w-]+\.jpg)$/);
    const jpg = await getImage(slide, lang);
    images.push(jpg);
    const { title, body } = slide[lang];
    const label = title.replaceAll("\n", " ");
    order.push([pad(i + 1), slide.file, label].join("\t"));
    figures.push('<figure id="' + slide.id + '"' + (i ? " hidden" : "") + '><img width="1920" height="1080" alt="' +
      escape(label + " · " + body.replaceAll("\n", " ")) + '" src="data:image/jpeg;base64,' + jpg.toString("base64") +
      '"><figcaption>' + escape(label) + "</figcaption></figure>");
  }
  const strings = lang === "ru"
    ? { prev: "Назад", next: "Дальше", zoom: "Увеличить", close: "Закрыть", about: "Описание", gallery: "Галерея" }
    : { prev: "Previous", next: "Next", zoom: "Zoom in", close: "Close", about: "Description", gallery: "Gallery" };
  const labels = { ...strings, lang, version, title: slides[0][lang].title.replace("\n", " "), summary: summary[lang] };
  const page = (await read("page.html")).replace(/\{\{(\w+)\}\}/g, (_, key) => {
    if (key === "figures") return figures.join("\n");
    if (key === "description") return preview(description);
    assert.ok(Object.hasOwn(labels, key), "Unknown field " + key);
    return escape(labels[key]);
  });
  assert.doesNotMatch(page, /\{\{/);
  assert.equal(summary[lang].length <= 250, true);
  await fs.mkdir(dir); // Exclusive creation protects archived and reviewed output.
  await fs.mkdir(path.join(dir, "gallery"));
  for (const [i, slide] of slides.entries()) await fs.writeFile(path.join(dir, slide.file), images[i]);
  await fs.writeFile(path.join(dir, "nexus-draft.html"), page);
  await fs.writeFile(path.join(dir, "description.bbcode.txt"), description);
  await fs.writeFile(path.join(dir, "summary.txt"), summary[lang] + "\n");
  await fs.writeFile(path.join(dir, "gallery-order.txt"), order.join("\n") + "\n");
  console.log(lang, images.length, "slides,", Buffer.byteLength(page), "HTML bytes");
}

async function main() {
  const args = process.argv.slice(2);
  const reuse = args[0] === "--from-jpegs";
  if (reuse) args.shift();
  const [root, out, locale = out ? "ru" : "both"] = args;
  assert.ok(root, "Usage: node build.cjs <nexus-release> [output] [ru|en|both]");
  assert.ok(["ru", "en", "both"].includes(locale));
  const loader = await read("../../src/Host/KeeperLoader.cs");
  assert.equal(version, loader.match(/const string ReleaseVersion = "([^"]+)"/)?.[1], "Gallery version differs from loader");
  assert.equal(new Set(slides.map(s => s.id)).size, slides.length);
  assert.equal(new Set(slides.map(s => s.file)).size, slides.length);
  if (!reuse) for (const family of [display, ui]) assert.ok(GlobalFonts.has(family), "Missing font " + family);
  const langs = locale === "both" ? ["ru", "en"] : [locale];
  const targets = langs.map(lang => [lang, locale === "both" ? path.join(out || root, lang) : out]);
  for (const [, dir] of targets) {
    await fs.mkdir(path.dirname(dir), { recursive: true });
    const exists = await fs.lstat(dir).catch(e => {
      if (e.code !== "ENOENT") throw e;
    });
    assert.ok(!exists, "Choose a fresh output directory: " + dir);
  }
  const source = reuse ? null : await sources(root);
  const getImage = reuse
    ? (slide, lang) => fs.readFile(path.join(root, lang, slide.file))
    : (slide, lang) => slideImage(slide, lang, source);
  for (const [lang, dir] of targets) await build(dir, lang, getImage);
}
main().catch(error => { console.error(error); process.exitCode = 1; });

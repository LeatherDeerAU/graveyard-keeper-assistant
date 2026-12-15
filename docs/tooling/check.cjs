// Run from the repository root with Playwright available on NODE_PATH.
const { chromium } = require("playwright");
const fs = require("node:fs"),
  path = require("node:path");
const { pathToFileURL, fileURLToPath } = require("node:url");
const assert = require("node:assert/strict");
async function check() {
  const dir = path.resolve(__dirname, "..");
  const capture = process.argv[2];
  if (capture) fs.mkdirSync(capture, { recursive: true });
  const browser = await chromium.launch({
    executablePath: process.env.DOCS_BROWSER || undefined,
    headless: true,
  });
  const results = [];
  const ids = new Map();
  try {
    for (const width of [1440, 390]) {
      const page = await browser.newPage({
        viewport: { width, height: 900 },
        offline: true,
      });
      const errors = [];
      page.on("pageerror", (e) => errors.push(String(e)));
      page.on("request", (req) => {
        if (/^https?:/.test(req.url())) errors.push(req.url());
      });
      for (const file of ["index.html", "index.ru.html", "product/index.html", "product/index.ru.html"]) {
        const slug = file.startsWith("product/") ? "product" : "home";
        const lang = file.endsWith(".ru.html") ? "ru" : "en";
        const uri = pathToFileURL(path.join(dir, file)).href;
        await page.goto(uri);
        assert.equal(await page.locator("html").getAttribute("lang"), lang);
        const other = lang === "ru" ? "index.html" : "index.ru.html";
        assert.equal(await page.locator("a[hreflang]").getAttribute("href"), other);
        const links = await page
          .locator("a[href],img[src],script[src],link[href]")
          .evaluateAll((els) => els.map((e) => e.href || e.src));
        for (const link of links) {
          if (!link.startsWith("file:")) continue;
          const u = new URL(link);
          assert(fs.existsSync(fileURLToPath(u)), link);
          if (u.hash && fileURLToPath(u).endsWith(".html")) {
            const target = fileURLToPath(u);
            if (!ids.has(target))
              ids.set(
                target,
                new Set(
                  [
                    ...fs
                      .readFileSync(target, "utf8")
                      .matchAll(/\bid=["']([^"']+)["']/g),
                  ].map((m) => m[1]),
                ),
              );
            assert(
              ids.get(target).has(decodeURIComponent(u.hash.slice(1))),
              link,
            );
          }
          if (u.hash && link.split("#")[0] === uri)
            assert(
              await page.evaluate(
                (id) => !!document.getElementById(id),
                decodeURIComponent(u.hash.slice(1)),
              ),
              link,
            );
        }
        const images = await page.locator("img[src]").evaluateAll((els) =>
          Promise.all(
            els.map(async (img) => {
              const im = new Image();
              im.src = img.src;
              await im.decode();
              return im.naturalWidth;
            }),
          ),
        );
        assert(images.every((x) => x > 0));
        assert(
          await page.evaluate(
            () => document.documentElement.scrollWidth <= innerWidth,
          ),
          "overflow " + slug,
        );
        if (capture)
          await page.screenshot({
            path: path.join(capture, [slug, lang, width].join("-") + ".png"),
          });
        if (slug === "product")
          assert((await page.locator("main").innerText()).includes("F8"));
        if (slug === "product") {
          await page.locator("[data-zoom]").first().click();
          assert(await page.locator("dialog").isVisible());
          await page.keyboard.press("Escape");
          assert(!(await page.locator("dialog").isVisible()));
        }
        assert.deepEqual(errors, []);
        results.push(
          [slug, lang, width, links.length, images.length].join(" · "),
        );
      }
      for (const suffix of ["", ".ru"]) {
        const lesson = "ui-layout-guide" + suffix + ".html";
        await page.goto(pathToFileURL(path.join(dir, "learning", lesson)).href);
        await page.selectOption("#copy-set", "long");
        await page.click("#layout-stacked");
        assert.equal(await page.locator("#layout-stacked").getAttribute("aria-pressed"), "true");
        for (const answer of ["near", "day", "stack"]) {
          await page.click(`[data-answer="${answer}"]`);
        }
        for (const text of await page.locator(".answer-feedback").allTextContents()) {
          assert(text.startsWith(suffix ? "Верно" : "Correct"), text);
        }
        assert.deepEqual(errors, []);
        results.push([lesson, width, "layout and quiz OK"].join(" · "));
      }
      await page.close();
    }
  } finally {
    await browser.close();
  }
  console.log(results.join("\n"));
}
check().catch((e) => {
  console.error(e);
  process.exitCode = 1;
});

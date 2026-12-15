const assert = require("node:assert/strict");
const fs = require("node:fs/promises");
const path = require("node:path");
const sharp = require("sharp");
const { slides } = require("./gallery.json");

async function verify(dir, lang) {
  const read = name => fs.readFile(path.join(dir, name));
  const html = (await read("nexus-draft.html")).toString();
  const order = (await read("gallery-order.txt")).toString().trim().split(/\r?\n/);
  const frames = [...html.matchAll(/<figure id="([\w-]+)"[^>]*><img [^>]*src="data:image\/jpeg;base64,([A-Za-z0-9+/=]+)"/g)];
  assert.ok(html.includes('<html lang="' + lang + '">'));
  assert.equal(frames.length, slides.length);
  assert.equal(order.length, slides.length);
  for (const [i, slide] of slides.entries()) {
    const [, id, data] = frames[i];
    assert.equal(id, slide.id);
    assert.deepEqual(order[i].split("\t"), [String(i + 1).padStart(2, "0"), slide.file, slide[lang].title.replaceAll("\n", " ")]);
    const file = await read(slide.file);
    assert.ok(file.equals(Buffer.from(data, "base64")), slide.file + " differs from preview");
    assert.ok(file.length <= 850000, slide.file);
    const image = sharp(file, { failOn: "warning" });
    const { format, width, height } = await image.metadata();
    assert.deepEqual([format, width, height], ["jpeg", 1920, 1080], slide.file);
    await image.raw().toBuffer();
  }
  console.log(lang, frames.length, "JPEGs match preview and upload order");
}

async function main() {
  const [root] = process.argv.slice(2);
  assert.ok(root, "Usage: node verify.cjs <bilingual-output>");
  for (const lang of ["ru", "en"]) await verify(path.join(root, lang), lang);
}

main().catch(error => { console.error(error); process.exitCode = 1; });

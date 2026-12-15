"use strict";
// Exercise the upstream installer's actual test and install callbacks with
// Windows paths. No Steam discovery, downloads, filesystem access or deployment.
const assert = require("node:assert/strict");
const fs = require("node:fs");
const nativePath = require("node:path");
const path = nativePath.win32;
const vm = require("node:vm");
const { createHash } = require("node:crypto");

const [sourcePath, ...files] = process.argv.slice(2);
const source = fs.readFileSync(sourcePath);
const pinned = fs.readFileSync(nativePath.join(__dirname, "vortex.sha256"), "ascii").trim();
assert.equal(createHash("sha256").update(source).digest("hex"), pinned,
  "Expected the reviewed 1.2.1 index.js from p1xel8ted/Game-Mods at 0ba8ba39");
const root = "C:\\Games\\Graveyard Keeper";
const game = "graveyardkeeper";

async function check(extraModTypesEnabled) {
  const installers = [], types = new Map();
  const api = { getState: () => ({ settings: { gameMode: { discovered: { [game]: { path: root } } } } }) };
  const host = {
    util: {
      getVortexPath: () => "C:\\Fixture",
      getSafe: (obj, keys) => keys.reduce((v, k) => v[k], obj),
    },
    log() {},
  };
  const imports = new Map([
    ["path", path], ["os", { platform: () => "win32" }],
    ["fs", { readFileSync: () => JSON.stringify({ extraModTypesEnabled }) }],
    ["vortex-api", host],
  ]);
  const context = {
    module: { exports: {} },
    require(name) {
      assert(imports.has(name), name);
      return imports.get(name);
    },
  };
  vm.runInNewContext(source.toString("utf8"), context, { timeout: 1000 });
  context.module.exports.default({
    api,
    requireExtension(name) { assert.equal(name, "modtype-bepinex"); },
    registerGame(def) { assert.equal(def.id, game); },
    registerModType(id, priority, supports, target) { if (supports(game)) types.set(id, target); },
    registerInstaller(id, priority, test, install) { installers.push({ id, test, install }); },
    registerAction() {}, once() {},
  });
  const matches = [];
  for (const i of installers) if ((await i.test(files, game)).supported) matches.push(i);
  assert.deepEqual(matches.map(i => i.id), ["bepinex-plugin-gyk-installer"]);
  const { instructions } = await matches[0].install(files, "C:\\Staging\\Keeper Assistant 0.5.0");
  const type = instructions.filter(i => i.type === "setmodtype");
  assert.equal(type.length, 1);
  assert.equal(type[0].value, "bepinex-plugin-gyk");
  const target = types.get(type[0].value)();
  assert.equal(target, path.join(root, "BepInEx", "plugins"));
  assert.equal(instructions.length, files.length + 1);
  for (const file of files) {
    const copies = instructions.filter(i => i.type === "copy" && i.source === file);
    assert.equal(copies.length, 1);
    assert.equal(copies[0].destination, path.join("KeeperAssistant", path.basename(file)));
  }
  console.log("PASS extension 1.2.1 · extra mod types", extraModTypesEnabled,
    "· BepInEx\\plugins\\KeeperAssistant\\KeeperAssistant.dll");
}

check(false).then(() => check(true)).catch(e => { console.error(e); process.exitCode = 1; });

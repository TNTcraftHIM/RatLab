// Rebuild with node eng/role-icons.cjs, or add --check to compare with the committed PNG.
// Pass --ref=<commit> to read the same guide/roles paths from a local commit.
// Asset generation only (sharp 0.35.5 / librsvg 2.63.2). Game and plugin builds use the PNG directly.
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const { execFileSync } = require("node:child_process");
const sharp = require("sharp");

const root = path.resolve(__dirname, "..");
const plugin = path.join(root, "src/RatLab.Advanced");
const source = "guide/roles";
const output = path.join(plugin, "RoleIcons.png");
const check = process.argv.includes("--check");
const ref = process.argv.find(arg => arg.startsWith("--ref="))?.slice(6);

function git(...args) {
  return execFileSync("git", args, { cwd: root, windowsHide: true });
}

async function main() {
  const code = fs.readFileSync(path.join(plugin, "RoleIcons.cs"), "utf8");
  const [, columns, tile] = code.match(/Columns = (\d+), Tile = (\d+)/).map(Number);
  const keys = [...new Set(Array.from(code.matchAll(/"((?:job|style)\.[a-z]+)"/g), match => match[1]))];
  const files = ref ? git("ls-tree", "--name-only", ref + ":" + source).toString().trim().split(/\r?\n/)
    : fs.readdirSync(path.join(root, source));
  assert.deepEqual(keys.map(key => key + ".svg").sort(), files.filter(file => file.endsWith(".svg")).sort(),
    "RoleIcons.Keys must match the role artwork exactly");

  const padding = 2;
  const size = tile - padding * 2;
  const layers = await Promise.all(keys.map(async (key, i) => {
    const file = source + "/" + key + ".svg";
    const svg = ref ? git("show", ref + ":" + file) : fs.readFileSync(path.join(root, file));
    const input = await sharp(svg, { density: 144 }).resize(size, size).png().toBuffer();
    return { input, left: i % columns * tile + padding, top: Math.floor(i / columns) * tile + padding };
  }));
  const width = columns * tile, height = Math.ceil(keys.length / columns) * tile;
  const png = await sharp({ create: { width, height, channels: 4, background: "#00000000" } })
    .composite(layers).png({ compressionLevel: 9 }).toBuffer();
  if (check) {
    assert.ok(png.equals(fs.readFileSync(output)), "Rebuild the atlas with node eng/role-icons.cjs");
  } else {
    fs.writeFileSync(output, png);
  }
  console.log(`RoleIcons.png: ${keys.length} icons, ${width} × ${height}, ${png.length} bytes`);
}

main().catch(error => {
  console.error(error);
  process.exitCode = 1;
});

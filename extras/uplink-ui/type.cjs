// Rebuild with node extras/uplink-ui/type.cjs <Inter font folder> <Barlow font folder>.
// Uses fontkit and sharp. The game reads the baked data and needs no installed fonts.
const fs = require("fs"), path = require("path"), fontkit = require("fontkit"), sharp = require("sharp");
const [, , interDir, barlowDir] = process.argv;
const core = path.resolve(__dirname, "../../project/SamSWAT.FireSupport");
const out = path.resolve(__dirname, "../../art-inputs/UplinkUI");
fs.mkdirSync(out, { recursive: true });
const faces = [
  fontkit.openSync(path.join(interDir, "Inter-400.woff2")),
  fontkit.openSync(path.join(interDir, "Inter-700.woff2")),
  fontkit.openSync(path.join(barlowDir, "BarlowCondensed-ExtraBold.ttf"))
];
const em = 84, width = 2048, pad = 7;
const chars = Array.from({length: 95}, (_, i) => String.fromCharCode(i + 32)).join("") +
  "₽£€¥↑↓…•—–°×−“”‘’";
const glyphs = [], pairs = [], paths = [];
let x = pad, y = pad, row = 0;

function pack(face, index) {
  const scale = em / face.unitsPerEm;
  for (const letter of chars) {
    const code = letter.charCodeAt(0);
    // The Latin Inter subset lacks the rouble sign. Use the same stem and
    // bowl as its P, with the currency bar below the bowl.
    const rub = letter === "₽" && !face.hasGlyphForCodePoint(code);
    if (!rub && !face.hasGlyphForCodePoint(code)) continue;
    const g = face.glyphForCodePoint(rub ? 80 : code);
    const advance = g.advanceWidth * scale;
    if (letter === " ") {
      glyphs.push([index, code, 0, 0, 0, 0, 0, 0, advance]);
      continue;
    }
    const box = g.bbox;
    const l = Math.floor((rub ? 0 : box.minX) * scale) - 2;
    const t = Math.ceil(box.maxY * scale) + 2;
    const w = Math.ceil(box.maxX * scale) + 2 - l;
    const h = t - Math.floor(box.minY * scale) + 2;
    if (x + w + pad > width) { x = pad; y += row + 2 * pad; row = 0; }
    const bar = rub ? '<rect x="0" y="275" width="1030" height="' + (index ? 176 : 117) + '"/>' : '';
    paths.push('<g transform="translate(' + (x-l) + ' ' + (y+t) + ') scale(' + scale + ' ' + -scale + ')"><path d="' + g.path.toSVG() + '"/>' + bar + '</g>');
    glyphs.push([index, code, x, y, w, h, l, t, advance]);
    row = Math.max(row, h);
    x += w + 2 * pad;
  }

  const latin = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-.:,";
  for (const a of latin) for (const b of latin) {
    const run = face.layout(a + b, {liga:false, clig:false});
    if (run.positions.length !== 2) continue;
    const k = (run.positions[0].xAdvance - run.glyphs[0].advanceWidth) * scale;
    if (Math.abs(k) > .01) pairs.push([index, a.charCodeAt(0), b.charCodeAt(0), k]);
  }
}
async function pixels(name, w, h, alpha) {
  const rgba = Buffer.alloc(w*h*4, 255);
  for (let i = 0; i < w*h; i++) rgba[4*i+3] = alpha[i];
  await sharp(rgba, {raw:{width:w, height:h, channels:4}}).png({compressionLevel:9})
    .toFile(path.join(out, name + ".png"));
}
function raster(w, h, shapes) {
  const xml = '<svg xmlns="http://www.w3.org/2000/svg" width="' + w + '" height="' + h +
    '"><rect width="100%" height="100%" fill="black"/><g fill="white">' + shapes + '</g></svg>';
  return sharp(Buffer.from(xml)).greyscale().raw().toBuffer();
}
async function brand() {
  // A single reusable lockup in the proportions approved on the 1024 x 576 canvas.
  const w = 416, h = 160, font = faces[1], factor = 34 * 4 / font.unitsPerEm;
  const mark = await sharp(path.join(core, "CopyToOutput/assets/content/ui/phone/icons/mask_512/terragroup_logo.png"))
    .resize(122,122).greyscale().raw().toBuffer();
  const run = font.layout("TSC");
  let cursor = 156, word = "";
  for (let i = 0; i < run.glyphs.length; i++) {
    word += '<path transform="translate(' + cursor + ' ' + (h/2 + font.capHeight*factor/2) +
      ') scale(' + factor + ' ' + -factor + ')" d="' + run.glyphs[i].path.toSVG() + '"/>';
    cursor += run.positions[i].xAdvance * factor - 5.44;
  }
  const image = await raster(w, h, word);
  // The emblem's visible diamond is 83% of the source square. Its ink height
  // now equals the cap height of the adjacent TSC, including the S overshoot.
  for (let r = 0; r < 122; r++) for (let c = 0; c < 122; c++)
    image[(r + 19)*w+c] = mark[r*122+c];
  await pixels('tsc', w, h, image);
}
async function main() {
  faces.forEach(pack);
  const height = 2 ** Math.ceil(Math.log2(y + row + pad));
  if (height > 2048) throw Error("Check font atlas size");
  await pixels("type", width, height, await raster(width, height, paths.join("")));
  const data = Buffer.alloc(16 + glyphs.length * 19 + pairs.length * 9);
  let o = 0;
  const u8 = n => o = data.writeUInt8(n,o), u16 = n => o = data.writeUInt16LE(n,o);
  const i16 = n => o = data.writeInt16LE(n,o), f32 = n => o = data.writeFloatLE(n,o);
  o = data.write("TSC1"); [width,height,em,glyphs.length,pairs.length,faces.length].forEach(u16);
  for (const [i,c,x,y,w,h,l,t,advance] of glyphs) {
    u8(i); [c,x,y,w,h].forEach(u16); i16(l); i16(t); f32(advance);
  }
  for (const [i,a,b,k] of pairs) {u8(i);u16(a);u16(b);f32(k);}
  if(o !== data.length) throw Error("Bad metric length");
  fs.writeFileSync(path.join(out,"type.bin"),data);
  await brand();
  fs.writeFileSync(path.join(out,'TypeNotices.txt'),[
    fs.readFileSync(path.join(interDir, 'OFL-inter.txt'),'utf8'),
    fs.readFileSync(path.join(barlowDir, 'Barlow-LICENSE.txt'),'utf8')
  ].join("\n\n"));
  console.log(width,height,glyphs.length,pairs.length);
}
main().catch(e=>{console.error(e);process.exitCode=1});

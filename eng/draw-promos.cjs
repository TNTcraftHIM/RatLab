// Rebuild the four standalone Rat Lab illustrations. The lettering comes
// unmodified from the two plain-A wordmarks. The flashlight carries the flask.
const fs = require("node:fs");
const path = require("node:path");
const dir = path.join(__dirname, "..", "release");
const ink = "#1d1208", navy = "#0e2a33", pink = "#ff8a78", cream = "#fff0cf";
const beam = "M1010 190H1150L1476 716Q1500 760 1452 760H708Q660 760 684 716Z";
const tail = "M92 -16C150 -4 184 -34 168 -72C156 -102 178 -126 206 -116";
const handle = "M1000 -40H1160V96L1196 200Q1200 222 1178 222H982Q960 222 964 200L1000 96Z";
const lens = '<rect x="956" y="190" width="248" height="34" rx="15"/>';
const hand = "translate(1120 742) scale(1.42)";

function mark(variant, x, y, width) {
  const art = fs.readFileSync(path.join(dir, `wordmark-${variant}.svg`), "utf8").trim();
  const box = art.match(/viewBox="([^"]+)"/)[1].split(/\s+/).map(Number);
  const height = width * box[3] / box[2];
  return art.replace("<svg ", `<svg x="${x}" y="${y}" width="${width}" height="${height}" `);
}

function checks(name, size, first, second) {
  return `<pattern id="${name}" patternUnits="userSpaceOnUse" width="${size * 2}" height="${size * 1.2}">
  <rect width="${size * 2}" height="${size * 1.2}" fill="${first}"/>
  <path fill="${second}" d="M0 0h${size}v${size * .6}H0ZM${size} ${size * .6}h${size}v${size * .6}h-${size}Z"/>
</pattern>`;
}

function helpers(faces) {
  return faces.map(([x, y, k]) => `<g transform="translate(${x} ${y}) scale(${k})" fill="${cream}">
  <circle r="9"/><circle cx="34" r="9"/><circle cx="17" cy="17" r="9" fill="${pink}"/>
</g>`).join("\n");
}

function kitchen(x, y, k) {
  return `<g stroke="#276171" stroke-width="13" opacity=".56" fill="none" stroke-linecap="round" transform="translate(${x} ${y}) scale(${k})">
  <path d="M-98 0H270M-30 5V128M131 5V125"/>
  <circle cx="-30" cy="187" r="60"/><circle cx="-30" cy="187" r="42" stroke-width="5"/>
  <path d="M131 125C74 123 78 253 131 253S188 123 131 125ZM131 125C111 126 111 251 131 253C151 251 151 126 131 125Z" stroke-width="7"/>
</g>`;
}

function counter(x, y, k) {
  return `<g fill="#164350" transform="translate(${x} ${y}) scale(${k})">
  <rect y="-11" width="322" height="22" rx="11"/>
  <rect x="26" y="0" width="18" height="117" rx="9"/><rect x="278" y="0" width="18" height="117" rx="9"/>
</g>`;
}

// The whole flashlight, mouse and cheese use the same local coordinates on all sheets.
function spotlight(x, y, scale, cap) {
  const grip = cap ? `<g>
  <rect x="1000" y="-71" width="160" height="46" fill="#63e3cf"/>
  <rect x="978" y="-129" width="204" height="88" rx="27" fill="#63e3cf" stroke="${ink}" stroke-width="20"/>
  <path d="M1025 -100v28m37 -28v28m37 -28v28m37 -28v28" stroke="#258d89" stroke-width="12" stroke-linecap="round"/>
</g>` : "";
  return `<g transform="translate(${x} ${y}) scale(${scale}) translate(-1080 0)">
  <g fill="${ink}" stroke="${ink}" stroke-width="22" stroke-linejoin="round">
    <path d="${beam}"/><path d="${handle}"/>${lens}
  </g>
  <g transform="${hand}"><path d="${tail}" fill="none" stroke="${ink}" stroke-width="32" stroke-linecap="round"/></g>
  <clipPath id="light"><path d="${beam}"/></clipPath>
  <path fill="url(#beam)" d="${beam}"/>
  <g clip-path="url(#light)">
    <rect x="670" y="690" width="820" height="80" fill="url(#warm)"/>
    <g fill="${cream}"><circle cx="1050" cy="300" r="12"/><circle cx="1108" cy="372" r="18"/><circle cx="1040" cy="430" r="9"/></g>
    <ellipse cx="1093" cy="741" rx="242" ry="10" fill="#f29d2d" opacity=".52"/>
  </g>
  <path fill="#63e3cf" d="${handle}"/>
${grip}
  <rect x="1054" y="36" width="52" height="54" rx="24" fill="${navy}"/>
  <g fill="${cream}">${lens}</g>
  <g transform="${hand}">
    <path d="${tail}" fill="none" stroke="${ink}" stroke-width="27" stroke-linecap="round"/>
    <path d="${tail}" fill="none" stroke="${pink}" stroke-width="16" stroke-linecap="round"/>
    <path d="M-122 -92L-150 -72M-112 -84L-132 -58" stroke="${navy}" stroke-width="6" stroke-linecap="round"/>
    <path fill="${navy}" d="M-150 -116C-128 -146 -92 -162 -56 -152C-14 -178 60 -168 94 -114C118 -76 122 -36 110 -14Q102 0 84 0H-56C-76 0 -78 -19 -61 -25C-77 -34 -88 -48 -92 -64C-118 -70 -140 -88 -150 -116Z"/>
    <circle cx="-36" cy="-150" r="40" fill="${navy}"/><circle cx="-36" cy="-150" r="23" fill="${pink}"/>
    <circle cx="-150" cy="-120" r="15" fill="${pink}"/>
    <circle cx="-86" cy="-118" r="16" fill="${cream}"/><circle cx="-91" cy="-123" r="7.5" fill="${navy}"/>
    <path d="M-146 -166l-10 -18m-7 31l-17 -9" stroke="${cream}" stroke-linecap="round" stroke-width="8"/>
    <g stroke-linejoin="round">
      <path d="M-182 -5L-98 -63L-62 -42V-5Z" fill="url(#cheese)" stroke="${ink}" stroke-width="8"/>
      <path d="M-174 -10L-98 -57L-74 -43Z" fill="#fcef66"/>
      <path d="M-178 -6L-67 -43" stroke="#cc751e" stroke-width="4" stroke-linecap="round"/>
      <g fill="#b65720"><circle cx="-113" cy="-36" r="6"/><circle cx="-92" cy="-22" r="7"/><circle cx="-128" cy="-13" r="4"/></g>
    </g>
    <path d="M-72 -57Q-85 -69 -97 -60M-65 -28Q-79 -21 -82 -29" stroke="${navy}" fill="none" stroke-width="11" stroke-linecap="round"/>
  </g>
</g>`;
}

function sheet(width, height, x, y, radius, floor, tile, parts) {
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${width} ${height}" width="${width}" height="${height}" role="img">
<title>Rat Lab</title>
<desc>A rat caught stealing cheese in a flask-shaped flashlight beam. Its friends watch from the shadows.</desc>
<defs>
<radialGradient id="wall" gradientUnits="userSpaceOnUse" cx="${x}" cy="${y}" r="${radius}">
  <stop offset="0" stop-color="#1d5160"/><stop offset="1" stop-color="#0e2a33"/>
</radialGradient>
<linearGradient id="beam" x1="0" y1="0" x2="0" y2="1">
  <stop offset=".1" stop-color="#fcef66"/><stop offset=".8" stop-color="#fbb04c"/>
</linearGradient>
<linearGradient id="cheese" x1="0" y1="0" x2="0" y2="1">
  <stop offset=".25" stop-color="#fcef66"/><stop offset="1" stop-color="#fbb04c"/>
</linearGradient>
${checks("cool",tile,"#163d49","#102f39")}
${checks("warm",80,"#ffe3a6","#ffd27c")}
</defs>
<rect width="100%" height="100%" fill="url(#wall)"/>
<rect y="${floor}" width="100%" height="${height - floor}" fill="url(#cool)"/>
${parts.join("\n")}
</svg>
`;
}

const work = {
  cover: sheet(1600, 900, 980, 420, 980, 730, 100, [
    kitchen(1400, 160, .92), counter(47, 666, 1),
    helpers([[152,704,1.1],[427,704,1],[555,796,1.3],[1518,676,1],[284,806,1.22]]),
    spotlight(1080, 0, 1, false), mark("stack",84,52,567)
  ]),
  banner: sheet(1920, 640, 1370, 290, 1420, 502, 85, [
    kitchen(1732, 92, .78), counter(32, 450, .8),
    helpers([[116,485,.91],[353,512,1.06],[666,491,.88],[466,560,1.11],[1838,533,1]]),
    spotlight(1480, 0, .72, false), mark("line",106,128,1034)
  ]),
  poster: sheet(1200, 1800, 589, 917, 1074, 1460, 120, [
    kitchen(928, 484, 1.25), counter(-68, 1192, .98),
    helpers([[65,1242,1.4],[1071,1312,1.28],[279,1622,1.7],[867,1571,1.4],[736,1724,1.55]]),
    spotlight(600, 591, 1.19, true), mark("line",81,105,1038)
  ]),
  social: sheet(1280, 640, 820, 300, 860, 515, 80, [
    kitchen(1104, 108, .68), counter(58, 492, .7),
    helpers([[146,518,.86],[364,512,.82],[296,558,.92],[476,552,.98],[1186,466,.8]]),
    spotlight(892, 0, .74, false), mark("stack",84,64,396)
  ])
};

for (const [key, svg] of Object.entries(work)) {
  const file = path.join(dir, key + ".svg");
  if (process.argv.includes("--check")) {
    if (fs.readFileSync(file, "utf8") !== svg) throw new Error(`Rebuild ${key}.svg with node eng/draw-promos.cjs`);
  } else {
    fs.writeFileSync(file, svg);
  }
}

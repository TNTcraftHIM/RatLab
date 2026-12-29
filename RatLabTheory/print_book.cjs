// 可选工具。也可在浏览器打开 HTML，按 A4 原尺寸打印到 PDF。导出整张试玩卡时只选最后一页。
// npm install --no-save playwright
// node print_book.cjs .artifacts/RatLabTheory.html --chrome
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const {pathToFileURL} = require('node:url');
const {parseArgs} = require('node:util');

function checkPdf(bytes, expected, name) {
  // 只检查 Chromium 刚生成的 Skia PDF。新版若改变对象格式，停止写入并提示核查。
  const pdf = bytes.toString('latin1');
  const pages = (pdf.match(/^<<\s*\/Type\s*\/Page\b/gm) || []).length;
  if (!pages || !/\/Outlines\s+\d+\s+0\s+R\b/.test(pdf))
    throw Error(name + ' 无法核对页数或书签，请检查 Chromium 的 PDF 格式。');
  if (pages !== expected)
    throw Error(name + ' 应有 ' + expected + ' 页，实际 ' + pages + ' 页。请检查中文字体与分页。');
}

async function main() {
  const {positionals, values} = parseArgs({allowPositionals:true, options:{
    chrome:{type:'boolean'}, 'card-only':{type:'boolean'}, help:{type:'boolean'}
  }});
  if (values.help || positionals.length !== 1) {
    console.log('node print_book.cjs 本地读本.html [--chrome] [--card-only]\n默认使用 Playwright Chromium。已有 Google Chrome 可加 --chrome。也可在浏览器打印并另存 PDF。');
    if (!values.help) process.exitCode = 1;
    return;
  }
  const input = positionals[0];
  if (/^(?:[a-z][\w+.-]*:\/\/|[\\/]{2})/i.test(input) || !/\.html$/i.test(input))
    throw Error('请指定 build.py 已生成的本地 HTML。');
  const source = path.resolve(input);
  const url = pathToFileURL(source).href;
  if (!fs.statSync(source).isFile()) throw Error('找不到读本文件。');

  const {chromium} = require('playwright');
  const browser = await chromium.launch({headless:true, channel:values.chrome ? 'chrome' : undefined,
    args:['--disable-background-networking']});
  try {
    const context = await browser.newContext({offline:true, serviceWorkers:'block', locale:'zh-CN'});
    await context.route('**/*', route => route.request().url() === url ? route.continue() : route.abort());
    const page = await context.newPage();
    await page.emulateMedia({media:'print'});
    await page.goto(url);
    const chapters = await page.evaluate(async () => {
      await document.fonts.ready;
      const list = [...document.querySelectorAll('#book > .chapter')];
      const links = [...document.querySelectorAll('#paper-index a')];
      if (!document.querySelector('#cover h1') || !list.at(-1)?.querySelector('.rl-card') ||
          list.length !== links.length || links.some((a,i) => a.hash !== '#' + list[i].id))
        throw Error('读本封面、目录、章节或试玩卡不完整。');
      return list.length;
    });
    async function save(name, expected) {
      const bytes = await page.pdf({printBackground:true, preferCSSPageSize:true, tagged:true, outline:true});
      checkPdf(bytes, expected, name);
      const target = path.join(path.dirname(source), name);
      fs.writeFileSync(target, bytes);
      console.log(target, expected + ' 页');
    }
    if (!values['card-only']) await save('RatLabTheory.pdf', chapters + 2);
    await page.addStyleTag({content:`@media print {
      .mast, #cover, #paper-index, #book > .chapter:not(:has(.rl-card)) {display:none!important}
      #book > .chapter:has(.rl-card) {break-before:auto}
    }`});
    await page.evaluate(() => { document.title = 'RatLabTheory · 试玩卡'; });
    await save('试玩卡.pdf', 1);
  } finally { await browser.close(); }
}

main().catch(error => { console.error(error.message); process.exitCode = 1; });

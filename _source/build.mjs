// Generate both static sites from one release manifest. Run: node _source/build.mjs
import {readFileSync, writeFileSync} from 'node:fs';
const root = new URL('../',import.meta.url);
const repo = 'https://github.com/Elauk-H/Luckstrap';
const home = 'https://luckstrap.elauk.top';
const tag = 'v1.2.0';
const releases = repo+'/releases';
const upstream = `${releases}/download/${tag}/`;
const builds = [
 ['Lite','Luckstrap-lite.exe',7687168,'9172ed586951025533791964f2ec8ddc748633387876868ec84aa9c1f9244147','体积最小。缺少 .NET 10 桌面运行时，首次启动会提示安装。','Smallest download. If you need the .NET 10 Desktop Runtime, Lite offers to install it.'],
 ['Full','Luckstrap-full.exe',188037508,'b9d8a485c058a043370b2be4768feded1aeb7fc333924f5920d62ce989511cf4','自带运行时，下载后直接运行一个 EXE。','One executable with the runtime included. No separate runtime install.'],
 ['Desktop ZIP','Luckstrap-Desktop-win-x64.zip',79810572,'65d2eb01caceb98544057a7d642bd3527a5923b85da773dfacd4d602ea12871e','自带运行时。完整解压到新文件夹，再打开里面的 Luckstrap.exe。','Includes the runtime. Extract everything into a new folder, then run Luckstrap.exe inside it.']
];
const icons = {
  download:'M12 3v12m-5-5 5 5 5-5M4 15v5h16v-5',next:'M5 12h14m-6-6 6 6-6 6',moon:'M20.8 14.6A9.2 9.2 0 0 1 9.4 3.2a9.2 9.2 0 1 0 11.4 11.4Z',sun:'M12 2v2m0 16v2M2 12h2m16 0h2M5 5l1.5 1.5m11 11L19 19M5 19l1.5-1.5m11-11L19 5M17 12a5 5 0 1 1-10 0 5 5 0 1 1 10 0Z',menu:'M3 7h18M3 17h18',close:'M5 5l14 14M5 19 19 5',window:'M3 4h18v16H3zM3 9h18m-13 0v11',expand:'M4 9V4h5m6 0h5v5M4 15v5h5m6 0h5v-5',lock:'M5 10h14v11H5zM8 10V7a4 4 0 0 1 8 0v3m-4 4v3',music:'M9 17V6l11-2v11M9 17a3 2.6 0 1 1-6 0 3 2.6 0 1 1 6 0m11-2a3 2.6 0 1 1-6 0 3 2.6 0 1 1 6 0',play:'M7 4l12 8-12 8z',down:'M5 9l7 7 7-7',box:'M3 7l9-5 9 5v10l-9 5-9-5ZM3 7l9 5 9-5m-9 5v10M7.5 4.5l9 5',windows:'M2 4l9-1v8H2zM13 2.8 22 1.7V11h-9zM2 13h9v8l-9-1zm11 0h9v9.3l-9-1.1z',arrow:'M6 18 18 6M7 6h11v11'
};
const icon = (name,cls='')=>`<svg class="ico ${cls}" viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="${icons[name]}"/></svg>`;
const mb = n=>(n/1e6).toFixed(2)+' MB';
function build(en, gallery){
 const t=(cn,english)=>en?english:cn;
 const path=(en?'en/':'')+(gallery?'screenshots/':'');
 const prefix='../'.repeat(+en + +gallery);
 const files=prefix+'assets/', imgs=files+'v12/';
 const cn=gallery?'screenshots/':'';
 const main=gallery?'../index.html':'';
 const language=prefix+(en?'':'en/')+cn+'index.html';
 const shots=gallery?'index.html':'screenshots/index.html';
 const title=gallery?t('界面截图','Screenshots')+' · Luckstrap':'Luckstrap — '+t('适用于 Windows 的 Roblox 启动器','A Roblox launcher for Windows');
 const desc=t('下载 Luckstrap。为 Roblox 设置画质和帧率，在游戏中打开独立的音乐、音量与计时小窗。','Download Luckstrap for Windows. Choose Roblox graphics settings and open music, volume and timer windows in game.');
 const current=[['14-home-light','启动器 · 浅色','Home · Light'],['01-home','启动器 · 深色','Home · Dark'],['05-appearance','外观工坊','Appearance Workshop'],['06-settings','全部设置','Settings'],['14-music-expanded-light','音乐搜索','Music search'],['13-local-music','本地曲库','Local library'],['07-tools','工具箱','Toolbox'],['11-music-expanded-dark','音乐 · 深色','Music · Dark'],['11-active-tools','单行工具条','Game toolbar'],['11-music-mini-pinned-dark','锁定的迷你播放器','Pinned mini player'],['11-game-volume-dark','游戏音量预览','Game volume preview'],['11-stopwatch','秒表','Stopwatch'],['16-pinned-clock','时钟','Clock'],['14-toolbar-time-light','工具条 · 浅色','Toolbar · Light']];
 const download=(i,hero=false)=>{
   const [key,name,size]=builds[i];
   const mirror=` data-mirror="${home}/dl/${tag}/${name}" data-bytes="${size}"`;
   const caption=hero?t('下载 Windows 版','Download for Windows'):t(i===2?'下载 ZIP':'下载 '+key,i===2?'Download ZIP':'Download '+key);
   return `<a class="ts-button ${hero?'primary':i===0?'primary small':'small'}" data-event="${['dl_lite','dl_full','gh_releases'][i]}" href="${upstream+name}"${mirror}>${icon(hero?'windows':'download',hero?'windows':'')}<span>${caption}</span></a>`;
 };
 const image=(id,label,w=992,h=688)=>`<a class="zoom" href="${imgs+id}.png" data-view><img loading="lazy" src="${imgs+id}.png" width="${w}" height="${h}" alt="${label}">${icon('expand','enlarge')}</a>`;
 const faqs=[
  [t('下载的安装包只有几 KB，怎么办？','Why is my installer only a few KB?'),t('不要运行。请回到下载区，点击对应版本旁的 GitHub 备用链接。Lite 应为 7.69 MB，Full 为 188.04 MB，桌面 ZIP 为 79.81 MB。可用 SHA-256 核对文件。','Do not run it. Use the GitHub link for the same build below. Lite is 7.69 MB, Full is 188.04 MB and the Desktop ZIP is 79.81 MB. Compare the SHA-256 before running it.')+` <a href="#download">${t('前往下载区','See downloads')}</a>`],
  [t('启动时提示缺少 .NET，怎么选？','What if .NET is missing?'),t('Lite 会提示安装 .NET 10 桌面运行时。也可以改用 Full 或完整解压 Desktop ZIP。不要把不同版本的 EXE 和 DLL 混在一起。','Let Lite install the .NET 10 Desktop Runtime, or use Full or the extracted Desktop ZIP. Do not mix executables and DLLs from different builds.')+` <a href="https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe" data-event="dl_runtime">${t('微软官方下载','Microsoft runtime')}</a>`],
  [t('游戏里看不到工具条？','Why can’t I see the toolbar?'),t('在「全部设置 → 集成」中启用游戏悬浮工具条，重新通过 Luckstrap 进入游戏。切到游戏后按 Shift + ~。独占全屏可能遮住浮窗，请改用窗口或无边框模式。','Enable Game toolbar in Settings → Integrations, then relaunch Roblox through Luckstrap. Press Shift + ~ with the game in front. If exclusive fullscreen hides it, try a windowed or borderless view.')],
  [t('旧版本可以直接升级吗？','How do I upgrade?'),t('建议先备份自定义方案。3.7.x 用户需要手动下载新版；桌面版请解压到新文件夹后启动，按提示修复原安装。','Back up custom profiles first. Users on 3.7.x need a manual download. For Desktop, extract into a new folder and start the launcher there to repair an existing install.')],
  [t('网易云搜索和本地播放有什么区别？','Can I play NetEase results in the local queue?'),t('搜索结果在网易云官方歌曲页打开，能否播放由平台决定。本地播放器只播放你选择的文件，关掉播放器后，本次曲库与队列会清空。','NetEase results open on the official site, where availability depends on the service. The local queue plays files you choose and is cleared when the player closes.')],
  [t('配置、账号和日志放在哪里？','Where are my settings and logs?'),t('配置和日志在 <code>%LOCALAPPDATA%\\Luckstrap</code>，与 Bloxstrap 分开。账号切换由启动器在本机处理。反馈问题前请先移除日志中的个人信息。','Settings and logs live in <code>%LOCALAPPDATA%\\Luckstrap</code>, separately from Bloxstrap. Account switching is local. Remove personal information before sharing logs.')+` <a href="${repo}/wiki/Accounts">${t('账号帮助','Account help')}</a> · <a href="${repo}/issues">${t('反馈问题','Report an issue')}</a>`],
  [t('这是 Roblox 官方软件吗？','Is this an official Roblox app?'),t('不是。Luckstrap 是基于 Bloxstrap 的社区项目。Roblox 可能忽略不支持的设置，使用模组前请确认平台规则。','No. Luckstrap is an independent community project based on Bloxstrap. Roblox may ignore unsupported options. Check platform rules before applying mods.')]
 ];
 const head=`<!doctype html>
<html lang="${en?'en':'zh-CN'}">
<head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="theme-color" content="#ffffff">
<title>${title}</title><meta name="description" content="${desc}">
<link rel="canonical" href="${home}/${path}"><link rel="alternate" hreflang="zh-CN" href="${home}/${cn}"><link rel="alternate" hreflang="en" href="${home}/en/${cn}">
<meta property="og:title" content="${title}"><meta property="og:description" content="${desc}"><meta property="og:type" content="website"><meta property="og:url" content="${home}/${path}"><meta property="og:image" content="${home}/assets/v12/01-home.png">
<link rel="icon" href="${files}logo.png"><link rel="stylesheet" href="${imgs}font.css"><link rel="stylesheet" href="${files}site.css?v=1201">
<script>try{const saved=localStorage.getItem('luckstrap-theme');document.documentElement.dataset.theme=['dark','light'].includes(saved)?saved:matchMedia('(prefers-color-scheme:dark)').matches?'dark':'light'}catch{}</script>
<script defer src="${files}site.js?v=1201"></script><script defer src="${files}download.js?v=1201"></script>
</head><body>
<a class="skip" href="#main">${t('跳到正文','Skip to content')}</a>
<header class="top"><div class="container topbar">
<a class="brand" rel="home" href="${main||'index.html'}"><img src="${files}logo.png" width="34" height="34" alt="">Luckstrap</a>
<button id="menu" class="iconbutton" aria-controls="navigation" aria-expanded="false" aria-label="${t('菜单','Menu')}">${icon('menu')}</button>
<nav id="navigation" aria-label="${t('主导航','Main')}"><a class="mobileget" href="${main}#download">${t('下载 Windows 版','Download for Windows')}</a><a href="${main}#features">${t('功能','Features')}</a><a href="${shots}" ${gallery?'aria-current="page"':''}>${t('截图','Screenshots')}</a><a href="${main}#changelog">${t('更新','Updates')}</a><a href="${main}#faq">${t('常见问题','FAQ')}</a><a href="${repo}">GitHub ${icon('arrow')}</a></nav>
<div class="top-actions"><a class="language" href="${language}" lang="${t('en','zh-CN')}">${t('EN','中文')}</a><button class="iconbutton" id="theme" aria-label="${t('切换明暗','Toggle theme')}">${icon('moon','moon')}${icon('sun','sun')}</button><a class="topget" href="${main}#download">${icon('download')}${t('下载','Download')}</a></div></div></header>
<main id="main" class="container">`;
 const end=`</main>
<footer><div class="container foot"><div><a class="brand" href="${main||'index.html'}"><img src="${files}logo.png" width="28" height="28" alt="">Luckstrap</a><p>${t('MIT 开源 · 非 Roblox 官方产品','MIT licensed · Not affiliated with Roblox')}<br>${t('基于 Bloxstrap，灵感来自','Based on Bloxstrap. Inspired by')} <a href="https://corestrap.app/">Corestrap</a></p></div><nav aria-label="${t('更多链接','Useful links')}"><a href="${repo}/wiki">Wiki</a><a href="${repo}/issues">${t('问题反馈','Issues')}</a><a href="${releases}">${t('全部版本','Releases')}</a><a href="${language}">${t('English','简体中文')}</a></nav></div></footer>
<dialog aria-labelledby="zoom-label"><div><button aria-label="${t('关闭大图','Close image')}" class="iconbutton">${icon('close')}</button><img alt=""><p id="zoom-label"></p></div></dialog><div id="download-status" role="status" aria-live="polite" hidden></div>
</body></html>\n`;
 const file=new URL(path+'index.html',root);
 if (gallery){
   // Keep all previous comparison images, including those linked from the Wiki.
   const source=readFileSync(file,'utf8');
   const old=[...source.matchAll(/<figure[^>]*><a [^>]*?href="([^"\n]*assets\/screens\/[^"\n]+)"[^>]*>.*?<figcaption><b>(.*?)<\/b>/g)].map(m=>[m[1],m[2]]);
   const historical=old.map(([url,label])=>`<figure><a data-view class="zoom" href="${url}"><img loading="lazy" src="${url}" alt="${label}"></a><figcaption><b>${label}</b></figcaption></figure>`).join('\n');
   if(!old.length) throw new Error('Missing legacy gallery');
   const cards=current.map(([id,cnName,enName])=>{
     const buffer=readFileSync(new URL('assets/v12/'+id+'.png',root));const w=buffer.readUInt32BE(16),h=buffer.readUInt32BE(20);
     return `<figure><div class="frame">${image(id,t(cnName,enName),w,h)}</div><figcaption>${t(cnName,enName)}</figcaption></figure>`;
   }).join('\n');
   writeFileSync(file,`${head}<div class="gallery-head"><a href="../index.html">${t('返回首页','Back to Home')}</a><h1>${t('界面截图','Screenshots')}</h1><p>${tag} · ${t('Windows 中文界面。点击图片可放大。','Windows build with Chinese UI. Select an image to enlarge it.')}</p></div>
<section class="gallery" aria-label="${t('正式版截图','Release screenshots')}">${cards}</section>
<details class="archive"><summary>${t('历史界面存档','Previous versions')} · 1.1 Beta / 3.7.x</summary><div class="gallery">${historical}</div></details>${end}`);
   return;
 }
 const choices=[['01-home','首页','Home','启动器深色首页','Home in dark mode'],['05-appearance','外观','Themes','外观工坊与玻璃材质','Appearance Workshop and glass effects'],['06-settings','设置','Settings','全部设置与分类搜索','Settings and search'],['07-tools','工具箱','Tools','启动与服务器工具','Launch and server tools']];
 const packages=builds.map(([key,name,size,hash,cnInfo,enInfo],i)=>`<article class="package">
 <div class="package-head"><h3>${key}</h3><span>${mb(size)}</span></div>
 <div class="package-body"><p>${t(cnInfo,enInfo)}</p><details class="checksum"><summary>${name} · SHA-256</summary><div><code>${hash}</code><button data-copy>${t('复制校验值','Copy hash')}</button></div></details></div>
 <div class="package-actions">${download(i)}<a class="sub" data-event="${['gh_lite','gh_full','gh_releases'][i]}" href="${upstream+name}">${t('GitHub 备用','GitHub backup')}</a></div>
</article>`).join('\n');
 const body=`
<section class="hero ts-exploded">
 <div class="hero-copy"><a href="#changelog" class="release">${tag} <span>·</span> ${t('查看新版功能','See what’s new')} ${icon('arrow')}</a>
 <h1 class="title">${t('给 Roblox<br>换个启动器','Your Roblox<br>launcher')}<span>.</span></h1>
 <p>${t('选好画质方案，启动游戏。按下 <kbd>Shift</kbd> + <kbd>~</kbd>，音乐、音量和计时工具就在手边。','Choose a graphics preset and launch your game. Press <kbd>Shift</kbd> + <kbd>~</kbd> for music, volume and timers.')}</p>
 <div class="actions">${download(0,true)}<a class="other" href="#download">${t('其他版本','All builds')} ${icon('down')}</a></div>
 <div class="fileinfo">Lite · x64 · ${mb(builds[0][2])} <span>/</span> <a href="${upstream+builds[0][1]}" data-event="gh_lite">${t('GitHub 备用','GitHub mirror')}</a></div></div>
 <div class="assembly"><div class="orbit" aria-hidden="true"></div>
  <a href="${imgs}14-home-light.png" data-view class="hero-home"> <img class="day" src="${imgs}14-home-light.png" width="992" height="688" alt="${t('Luckstrap 亮色主界面','Luckstrap in light mode')}" fetchpriority="high"></a>
  <a href="${imgs}01-home.png" data-view class="hero-home night"><img src="${imgs}01-home.png" width="992" height="688" alt="${t('Luckstrap 深色主界面','Luckstrap in dark mode')}"></a>
  <a data-view class="hero-bar" href="${imgs}11-active-tools.png"><img width="330" height="38" src="${imgs}11-active-tools.png" alt="${t('游戏悬浮工具条','In-game toolbar')}"></a>
  <a data-view class="hero-mini" href="${imgs}11-music-mini-pinned-dark.png"><img width="332" height="176" src="${imgs}11-music-mini-pinned-dark.png" alt="${t('迷你播放器','Mini player')}"></a>
 </div>
</section>
<section id="download" class="block downloads"><div class="section-title"><h2>${t('选择安装包','Choose your build')}</h2><span>${tag} &nbsp;·&nbsp; Windows 10 / 11 &nbsp;·&nbsp; x64</span></div>
 ${packages}
 <div class="download-foot"><p>${t('镜像不可用时自动改用 GitHub。下载结果只有几 KB？不要运行，请换用备用链接。','If the mirror is unavailable, the download switches to GitHub. If you get a file of only a few KB, do not run it. Use the backup link.')}</p><a href="${upstream}SHA256SUMS.txt">SHA256SUMS.txt ${icon('arrow')}</a></div>
</section>
<section id="features" class="block feature split"><div><h2>${t('常用工具，<br>留在游戏里。','Keep your tools<br>in the game.')}</h2><p>${t('按 <kbd>Shift</kbd> + <kbd>~</kbd> 打开工具条。拖动标题摆放小窗，点锁让它在收起工具条后继续显示。','Press <kbd>Shift</kbd> + <kbd>~</kbd> for the toolbar. Drag a window into place and lock it to keep it visible when you hide the bar.')}</p>
 <ul class="features"><li>${icon('lock')}${t('单独关闭的小窗不会自动弹回','Closed windows stay closed')}</li><li>${icon('window')}${t('预览与游戏分别记住位置','Separate preview and in-game layouts')}</li><li>${icon('music')}${t('游戏音量和音乐音量分开调节','Independent game and music volume')}</li></ul></div>
 <div class="demo tools"><img src="${imgs}11-active-tools.png" width="330" height="38" loading="lazy" alt="${t('单行工具条','Single-row toolbar')}"><div><img src="${imgs}11-stopwatch.png" width="230" height="148" loading="lazy" alt="${t('秒表','Stopwatch')}"><img src="${imgs}16-pinned-clock.png" width="216" height="128" loading="lazy" alt="${t('时钟','Clock')}"></div></div></section>
<section class="block split player"><div class="demo">${image('14-music-expanded-light',t('完整音乐播放器','Full music player'),640,460)}</div><div><h2>${t('听歌，不用切屏。','Music within reach.')}</h2><p>${t('在启动器顶部点「音乐」，导入自己的歌曲，双击就能播放。缩成迷你窗后，队列、进度和音量都保留。','Open Music in the launcher and double-click an imported track to play it. The mini player keeps your queue, playback position and volume.')}</p><p>${t('搜歌结果在网易云官方页面打开。播放器关闭后，本次本地曲库和队列会清空。','Search results open on NetEase’s official site. Closing the player clears the local library and queue.')}</p><a class="text-link" href="${shots}">${t('看播放器截图','See player screenshots')} ${icon('next')}</a></div></section>
<section class="block tour"><div class="section-title"><h2>${t('看看实际界面','Explore the interface')}</h2><a class="text-link" href="${shots}">${t('全部截图','All screenshots')} ${icon('next')}</a></div>
 <div class="tour-grid"><div class="tablist" role="group" aria-label="${t('切换截图','Choose screenshot')}">${choices.map(([name,cnName,enName,a,b],i)=>`<button data-shot="${imgs+name}.png" data-label="${t(a,b)}" aria-pressed="${!i}">${t(cnName,enName)}${icon('next')}</button>`).join('')}<p>${t('首页并排启动 Roblox 与 Studio。外观工坊可选亮色、深色、玻璃材质和强调色。','Launch Roblox or Studio from Home. Set the theme, glass material and accent in Appearance Workshop.')}</p></div><figure><a class="zoom" data-view href="${imgs}01-home.png"><img id="showcase" width="992" height="688" loading="lazy" src="${imgs}01-home.png" alt="${t('启动器深色首页','Home in dark mode')}">${icon('expand','enlarge')}</a><figcaption id="shot-caption" aria-live="polite">${t('启动器深色首页','Home in dark mode')}</figcaption></figure></div></section>
<section class="block notes" id="changelog"><div class="section-title"><h2>${t('最近更新','Recent updates')}</h2><a class="text-link" href="${releases}">${t('全部更新日志','All releases')} ${icon('arrow')}</a></div>
 <article><a href="${releases}/tag/${tag}">${tag}</a><div><h3>${t('独立浮窗、音乐播放器和自动昼夜','Floating tools, music and day/night mode')}</h3><p>${t('工具条和时钟合为一行。界面按本机时间 07:00 切换白底、19:00 切换黑底。还修复了随机播放回退错误和切出游戏后快捷键占用的问题。','The time now sits on the toolbar. Automatic appearance switches at 07:00 and 19:00 local time. Shuffle history and game shortcut handling have been fixed.')}</p></div></article>
 <article><a href="${releases}/tag/v1.1.1">v1.1.1</a><div><h3>${t('安装修复与设置改进','Installation and settings fixes')}</h3><p>${t('安装后自动刷新 Studio 状态，改善好友名称显示和进阶设置页的主题一致性。','Improved Studio detection, friend names and theme consistency in advanced settings.')}</p></div></article></section>
<section class="block split walkthrough"><div><h2>${t('旧版操作演示','Earlier walkthrough')}</h2><p>${t('68 秒了解启动器的基础操作。视频录制于 v3.7.1，当前界面请看上方实机截图。','A 68-second introduction filmed on v3.7.1. For the current interface, see the screenshots above.')}</p><a class="text-link" href="https://www.bilibili.com/video/BV1L92pztEQ5/" data-event="bili_open">${t('在 B 站观看','Watch on Bilibili')} ${icon('arrow')}</a></div><div class="video"><button class="video-poster" data-event="bili_play" aria-label="${t('播放旧版演示','Play the earlier demo')}"><img src="${files}bili-cover-v371.jpg" loading="lazy" alt="">${icon('play')}</button></div></section>
<section class="block questions" id="faq"><h2>${t('常见问题','FAQ')}</h2><div>${faqs.map(([question,answer])=>`<details><summary>${question}${icon('down')}</summary><p>${answer}</p></details>`).join('\n')}</div></section>
<section class="closing"><h2>${t('下载 Luckstrap','Get Luckstrap')}</h2><a class="ts-button primary" href="#download">${icon('download')}<span>${t('选择版本','Choose a build')}</span></a></section>`;
 writeFileSync(file,head+body+end);
}
for(const en of [false,true]) for(const gallery of [false,true])build(en,gallery);

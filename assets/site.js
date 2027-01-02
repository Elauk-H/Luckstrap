(() => {
  const $ = s => document.querySelector(s);
  const zh = document.documentElement.lang.startsWith('zh');
  const root = document.documentElement;
  const toggle = $('#theme');
  function applyTheme(mode) {
    root.dataset.theme = mode;
    const dark = mode === 'dark';
    const label = dark ? (zh?'使用浅色':'Use light theme') : (zh?'使用深色':'Use dark theme');
    toggle.title = label;
    toggle.setAttribute('aria-label',label);
    document.querySelector('meta[name="theme-color"]').content = dark ? '#111214' : '#ffffff';
  }
  applyTheme(root.dataset.theme || (matchMedia('(prefers-color-scheme:dark)').matches ? 'dark':'light'));
  toggle.addEventListener('click', () => {
    applyTheme(root.dataset.theme === 'dark' ? 'light' : 'dark');
    try { localStorage.setItem('luckstrap-theme', root.dataset.theme); } catch {}
  });
  const menu=$('#menu');
  const nav=$('#navigation');
  function closeMenu() {menu.setAttribute('aria-expanded','false');nav.classList.remove('open');}
  menu.onclick = () => menu.getAttribute('aria-expanded') === 'true' ? closeMenu() : (menu.setAttribute('aria-expanded','true'),nav.classList.add('open'));
  document.addEventListener('click', e => {if(!menu.contains(e.target)) closeMenu();});
  document.addEventListener('keydown', e => {if(e.key==='Escape' && nav.classList.contains('open')) {closeMenu();menu.focus();}});
  document.addEventListener('focusin', e => { if(!e.target.closest('.top'))closeMenu(); });
  const gallery = $('dialog');
  if(gallery && typeof gallery.showModal === 'function') {
    document.querySelectorAll('a[data-view]').forEach(a=>a.addEventListener('click', e=>{
      if(e.ctrlKey||e.shiftKey||e.metaKey||e.altKey) return;
      e.preventDefault();
      const thumb = a.querySelector('img');
      const img = gallery.querySelector('img');
      img.src = thumb ? thumb.currentSrc || thumb.src : a.href;
      img.alt = thumb?.alt || a.dataset.view;
      gallery.querySelector('p').textContent = img.alt;
      gallery.showModal();
    }));
    gallery.querySelector('button').onclick = () => gallery.close();
    gallery.onclick = e => { if(e.target===gallery) gallery.close(); };
  }
  const stage = $('#showcase');
  if(stage){
    const tabs = [...document.querySelectorAll('[data-shot]')];
    tabs.forEach((tab,i)=>{
      tab.onclick = () => {
        tabs.forEach(b => b.setAttribute('aria-pressed', String(b===tab)));
        stage.src = tab.dataset.shot;
        stage.alt = tab.dataset.label;
        stage.closest('a').href=stage.src;
        $('#shot-caption').textContent = tab.dataset.label;
      };
      tab.onkeydown = e => {
        if(!['ArrowLeft','ArrowRight'].includes(e.key)) return;
        e.preventDefault(); const next = tabs[(i+(e.key==='ArrowLeft'?-1:1)+tabs.length)%tabs.length]; next.focus(); next.click();
      };
    });
  }
  document.querySelectorAll('[data-copy]').forEach(b=>{
    const original = b.textContent;
    b.addEventListener('click',async()=>{
      const hash = b.parentElement.querySelector('code');
      try { await navigator.clipboard.writeText(hash.textContent); b.textContent = zh?'已复制':'Copied'; }
      catch { const range=document.createRange(); range.selectNodeContents(hash); const selection=getSelection(); selection.removeAllRanges(); selection.addRange(range); b.textContent=zh?'已选中，请复制':'Selected: copy manually'; }
      setTimeout(()=>{ b.textContent=original; },2500);
    });
  });
  const play=$('.video-poster');
  if (play) play.onclick=()=>{
    const frame=document.createElement('iframe');
    frame.src='https://player.bilibili.com/player.html?bvid=BV1L92pztEQ5&page=1&autoplay=1&danmaku=0';
    frame.title=play.getAttribute('aria-label');frame.allow='autoplay; fullscreen; encrypted-media';frame.allowFullscreen=true;
    play.replaceWith(frame);
  };
  // Keep the original site's event names, without sending referring URLs or query strings.
  if(location.origin==='https://luckstrap.elauk.top')document.addEventListener('click',e=>{
    const elt=e.target.closest('[data-event]'); if(!elt || !navigator.sendBeacon) return;
    navigator.sendBeacon('/_t',JSON.stringify({e:elt.dataset.event,p:location.pathname}));
  },true);
})();

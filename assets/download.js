// The permanent link is always the official release, even without JavaScript.
// Select the same-origin mirror only after checking the exact requested asset.
(function () {
  'use strict';
  const home = 'https://luckstrap.elauk.top';
  const upstream = 'https://github.com/Elauk-H/Luckstrap/releases/download/';
  function validProbe({status, type, range, length, head}, size, zip = false) {
    if (!Number.isSafeInteger(size) || size < 1048576 || !head || head.length < 4) return false;
    const mime = (type || '').split(';')[0].trim().toLowerCase();
    const formats = zip ? ['application/zip','application/x-zip-compressed'] : ['application/x-msdownload','application/x-msdos-program','application/vnd.microsoft.portable-executable'];
    if (mime !== 'application/octet-stream' && !formats.includes(mime)) return false;
    const signature = zip ? [80,75,3,4] : [77,90];
    if (!signature.every((byte,i)=>head[i]===byte)) return false;
    return (status === 206 && range === `bytes 0-3/${size}` && length === 4) ||
      (status === 200 && length === size && !range);
  }
  async function chooseSource({mirror, origin, fallback, size}, probe) {
    if (origin !== home || !fallback.startsWith(upstream)) return fallback;
    const file = fallback.slice(upstream.length);
    if (!/^v\d+\.\d+\.\d+\/Luckstrap-(?:(?:lite|full)\.exe|Desktop-win-x64\.zip)$/.test(file) || mirror !== home + '/dl/' + file) return fallback;
    try { return validProbe(await probe(mirror), size, file.endsWith('.zip')) ? mirror : fallback; }
    catch { return fallback; }
  }
  if (typeof document === 'undefined') {
    if (typeof module !== 'undefined') module.exports = {validProbe, chooseSource};
    return;
  }
  async function probe(url) {
    const abort = new AbortController();
    const timer = setTimeout(() => abort.abort(), 4500);
    try {
      const r = await fetch(url, {headers:{Range:'bytes=0-3'}, cache:'no-store', redirect:'error', credentials:'omit', signal:abort.signal});
      const info = {status:r.status, type:r.headers.get('Content-Type'), range:r.headers.get('Content-Range'), length:Number(r.headers.get('Content-Length')), head:[]};
      if (!r.ok || !r.body || /html/i.test(info.type)) return info;
      const reader = r.body.getReader();
      while (info.head.length < 4) {
        const {done, value} = await reader.read();
        if (done) break;
        info.head.push(...value.subarray(0, 4 - info.head.length));
      }
      return info;
    } finally { clearTimeout(timer); abort.abort(); }
  }
  const status = document.getElementById('download-status');
  const zh = document.documentElement.lang.startsWith('zh');
  let active = false, hide;
  function tell(message) {
    if (!status) return;
    clearTimeout(hide);
    status.textContent = message;
    status.hidden = false;
    hide = setTimeout(() => { status.hidden = true; }, 5200);
  }
  document.addEventListener('click', async event => {
    const link = event.target.closest('a[data-mirror]');
    if (!link || event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || location.origin !== home) return;
    event.preventDefault();
    if (active) return;
    active = true;
    link.setAttribute('aria-busy','true');
    tell(zh ? '正在检查下载地址…' : 'Checking the download…');
    const fallback = link.href;
    const mirror = link.dataset.mirror;
    const target = await chooseSource({origin:location.origin, fallback, mirror, size:Number(link.dataset.bytes)},probe);
    link.removeAttribute('aria-busy');
    active = false;
    if (target === fallback) {
      tell(zh ? '镜像未通过检查，改从 GitHub 下载同一个版本。' : 'Mirror unavailable. Using the same release on GitHub.');
      location.assign(fallback);
      return;
    }
    const a = document.createElement('a');
    a.href = target;
    a.download = target.split('/').pop();
    a.hidden = true;
    document.body.append(a);
    a.click();
    a.remove();
    tell(zh ? '已请求下载，请在浏览器下载列表查看进度。' : 'Download requested. Check your browser for progress.');
  });
})();

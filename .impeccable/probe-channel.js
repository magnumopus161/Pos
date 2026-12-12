(() => {
  const scripts = [...document.querySelectorAll('script')].map((s, i) => {
    const text = s.textContent || '';
    return {
      index: i,
      src: s.src || '(inline)',
      type: s.type || '',
      length: text.length,
      hasChannel: /\bchannel\b/.test(text),
      head: text.replace(/\s+/g, ' ').trim().slice(0, 160)
    };
  });
  const html = document.documentElement.outerHTML;
  const channelHits = [];
  const re = /\bchannel\b/g;
  let m;
  while ((m = re.exec(html)) !== null && channelHits.length < 8) {
    channelHits.push(html.slice(Math.max(0, m.index - 110), m.index + 110).replace(/\s+/g, ' '));
  }
  return {
    url: location.href,
    scriptCount: scripts.length,
    scripts,
    channelHits,
    hasBraveChannel: typeof window.channel,
    blazorStarted: (() => { try { return typeof window.Blazor === 'object'; } catch { return 'err'; } })()
  };
})()
